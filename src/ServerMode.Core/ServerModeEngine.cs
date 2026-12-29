using System;
using System.Collections.Generic;
using System.IO;

namespace ServerMode.Core
{
    public sealed class ServerModeEngine
    {
        private readonly object sync = new object();
        private readonly IPowerPlan plan;
        private readonly IStateStore store;
        private readonly IClock clock;
        private readonly bool hasLid;
        private ServerModeState state = ServerModeState.CreateEmpty();
        private string? stateProblem;

        public ServerModeEngine(IPowerPlan plan, IStateStore store, IClock clock, bool hasLid)
        {
            this.plan = plan;
            this.store = store;
            this.clock = clock;
            this.hasLid = hasLid;
        }

        public string? StateProblem
        {
            get
            {
                lock (sync)
                {
                    return stateProblem;
                }
            }
        }

        public bool IsOn
        {
            get
            {
                lock (sync)
                {
                    return state.IsOn;
                }
            }
        }

        public int PendingRestoreCount
        {
            get
            {
                lock (sync)
                {
                    return state.PendingCount;
                }
            }
        }

        public bool WorkOnBattery
        {
            get
            {
                lock (sync)
                {
                    return state.WorkOnBattery;
                }
            }
        }

        public StateLoadStatus Load()
        {
            lock (sync)
            {
                StateLoadResult result = store.Load();
                state = result.State ?? ServerModeState.CreateEmpty();
                stateProblem = result.Status == StateLoadStatus.Invalid ? result.Problem : null;
                return result.Status;
            }
        }

        public void ResetState()
        {
            lock (sync)
            {
                store.Reset();
                state = ServerModeState.CreateEmpty();
                stateProblem = null;
            }
        }

        public OperationResult TurnOn() => Run(OperationKind.TurnOn, result =>
        {
            Guid active = plan.GetActiveScheme();
            if (!state.IsOn)
            {
                state.IsOn = true;
                state.OnSinceUtc = clock.UtcNow;
                state.OriginalActiveScheme = active;
                try
                {
                    Persist();
                }
                catch
                {
                    state.IsOn = false;
                    state.OnSinceUtc = null;
                    state.OriginalActiveScheme = null;
                    throw;
                }
            }

            ApplyTargets(active, result);
        });

        public OperationResult TurnOff() => Run(OperationKind.TurnOff, result =>
        {
            if (state.IsOn)
            {
                // Persist "off" first: if the process dies while restoring, the next start finishes the restore.
                state.IsOn = false;
                state.WorkOnBattery = false;
                state.OnSinceUtc = null;
                Persist();
            }

            RestoreAll(result);
        });

        public OperationResult StartWorkOnBattery() => Run(OperationKind.StartWorkOnBattery, result =>
        {
            if (state.IsOn)
            {
                if (!state.WorkOnBattery)
                {
                    state.WorkOnBattery = true;
                    try
                    {
                        Persist();
                    }
                    catch
                    {
                        state.WorkOnBattery = false;
                        throw;
                    }
                }

                ApplyTargets(plan.GetActiveScheme(), result);
            }
        });

        public OperationResult StopWorkOnBattery() => Run(OperationKind.StopWorkOnBattery, result =>
        {
            if (state.WorkOnBattery)
            {
                state.WorkOnBattery = false;
                Persist();
            }

            RestorePending(result);
        });

        public OperationResult RetryRestore() => Run(OperationKind.RetryRestore, result =>
        {
            RestorePending(result);
        });

        public OperationResult FollowActiveScheme() => Run(OperationKind.FollowPlan, result =>
        {
            if (state.IsOn)
            {
                ApplyTargets(plan.GetActiveScheme(), result);
            }
        });

        public OperationResult Reapply() => Run(OperationKind.Reapply, result =>
        {
            if (state.IsOn)
            {
                ApplyTargets(plan.GetActiveScheme(), result);
            }
        });

        public OperationResult Resume() => Run(OperationKind.Resume, result =>
        {
            if (state.IsOn)
            {
                ApplyTargets(plan.GetActiveScheme(), result);
            }

            if (state.PendingCount > 0)
            {
                RestorePending(result);
            }
        });

        public EngineSnapshot GetSnapshot()
        {
            lock (sync)
            {
                var pending = new List<PendingRestore>();
                foreach (SavedValue saved in state.Saved)
                {
                    if (state.IsPending(saved))
                    {
                        pending.Add(new PendingRestore(
                            PowerSettingCatalog.Get(saved.SettingId), saved.Scheme, SafeName(saved.Scheme), saved.Original, saved.Battery));
                    }
                }

                var rows = new List<SettingRow>();
                var batteryRows = new List<SettingRow>();
                Guid? active = null;
                string? activeName = null;
                string? readProblem = null;
                try
                {
                    Guid scheme = plan.GetActiveScheme();
                    active = scheme;
                    activeName = SafeName(scheme);
                    foreach (PowerSettingDefinition definition in PowerSettingCatalog.All)
                    {
                        rows.Add(ReadRow(scheme, definition, battery: false));
                        if (state.WorkOnBattery)
                        {
                            batteryRows.Add(ReadRow(scheme, definition, battery: true));
                        }
                    }
                }
                catch (PowerPlanException e)
                {
                    readProblem = "The current power settings could not be read. " + e.Explanation;
                }

                return new EngineSnapshot(
                    state.IsOn, state.OnSinceUtc, active, activeName, rows, pending, stateProblem, readProblem,
                    state.WorkOnBattery, batteryRows);
            }
        }

        private SettingRow ReadRow(Guid scheme, PowerSettingDefinition definition, bool battery)
        {
            if (definition.RequiresLid && !hasLid)
            {
                return new SettingRow(definition, SettingAvailability.NotApplicable, null, null, false);
            }

            uint? current;
            try
            {
                current = Read(scheme, definition, battery);
            }
            catch (PowerPlanException)
            {
                return new SettingRow(definition, SettingAvailability.Unreadable, null, null, false);
            }

            if (current == null)
            {
                return new SettingRow(definition, SettingAvailability.NotAvailable, null, null, false);
            }

            SavedValue? saved = state.Find(scheme, definition.Id, battery);
            bool drifted = state.IsOn && saved != null && current.Value != definition.Target;
            return new SettingRow(definition, SettingAvailability.Available, current, saved?.Original, drifted);
        }

        private OperationResult Run(OperationKind kind, Action<OperationResult> body)
        {
            lock (sync)
            {
                var result = new OperationResult(kind);
                if (stateProblem != null)
                {
                    result.AddProblem("Server Mode's saved state is damaged, so nothing was changed. Reset it first.");
                }
                else
                {
                    try
                    {
                        body(result);
                    }
                    catch (PowerPlanException e)
                    {
                        result.AddProblem("Windows power settings could not be accessed. " + e.Explanation, e);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        result.AddProblem("Server Mode could not save its state, so it stopped before changing more.", e);
                    }
                }

                result.IsOnAfter = state.IsOn;
                result.PendingAfter = state.PendingCount;
                return result;
            }
        }

        private void ApplyTargets(Guid scheme, OperationResult result)
        {
            string name = SafeName(scheme);
            var toWrite = new List<ChangeRecord>();
            bool newOriginals = PrepareTargets(scheme, name, battery: false, toWrite, result);
            if (state.WorkOnBattery)
            {
                newOriginals |= PrepareTargets(scheme, name, battery: true, toWrite, result);
            }

            if (newOriginals)
            {
                Persist(); // originals are on disk before anything changes
            }

            bool changed = false;
            foreach (ChangeRecord planned in toWrite)
            {
                PowerSettingDefinition definition = planned.Setting;
                try
                {
                    Write(scheme, definition, planned.Battery, definition.Target);
                    result.Add(planned);
                    changed = true;
                }
                catch (PowerPlanException e)
                {
                    result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.Failed, planned.From, definition.Target, e, planned.Battery));
                }
            }

            // Values written to the active plan take effect only after it is set active again. Skipping this
            // when nothing changed also stops the plan-changed notification from looping back here.
            if (changed && scheme == plan.GetActiveScheme())
            {
                Activate(scheme, result);
            }
        }

        private bool PrepareTargets(Guid scheme, string name, bool battery, List<ChangeRecord> toWrite, OperationResult result)
        {
            bool newOriginals = false;
            foreach (PowerSettingDefinition definition in PowerSettingCatalog.All)
            {
                if (definition.RequiresLid && !hasLid)
                {
                    result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.NotApplicable, battery: battery));
                    continue;
                }

                uint? current;
                try
                {
                    current = Read(scheme, definition, battery);
                }
                catch (PowerPlanException e)
                {
                    result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.Failed, to: definition.Target, error: e, battery: battery));
                    continue;
                }

                if (current == null)
                {
                    result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.NotAvailable, battery: battery));
                    continue;
                }

                if (state.Find(scheme, definition.Id, battery) == null)
                {
                    if (!definition.IsValidValue(current.Value))
                    {
                        // The saved state only accepts known values, so this one could not be restored later.
                        result.AddProblem($"{definition.Name}{(battery ? " (battery)" : string.Empty)}: left alone, its current value ({current.Value}) is unknown.");
                        continue;
                    }

                    state.Saved.Add(new SavedValue(scheme, definition.Id, current.Value, battery));
                    newOriginals = true;
                }

                if (current.Value == definition.Target)
                {
                    result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.AlreadySet, current, definition.Target, battery: battery));
                }
                else
                {
                    toWrite.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.Applied, current, definition.Target, battery: battery));
                }
            }

            return newOriginals;
        }

        private void RestorePending(OperationResult result)
        {
            if (!state.IsOn)
            {
                RestoreAll(result);
                return;
            }

            Guid active = plan.GetActiveScheme();
            bool activeChanged = RestoreValues(active, result);
            Persist();
            if (activeChanged)
            {
                Activate(active, result);
            }
        }

        private void RestoreAll(OperationResult result)
        {
            Guid active = plan.GetActiveScheme();
            bool activeChanged = RestoreValues(active, result);

            Guid? original = state.OriginalActiveScheme;
            state.OriginalActiveScheme = null;
            Persist();

            if (original.HasValue && original.Value != active && MayExist(original.Value) && Activate(original.Value, result))
            {
                result.ReactivatedPlan = SafeName(original.Value);
            }
            else if (activeChanged)
            {
                Activate(active, result);
            }
        }

        private bool RestoreValues(Guid active, OperationResult result)
        {
            bool activeChanged = false;
            foreach (Guid scheme in DistinctSchemes())
            {
                List<SavedValue> items = state.Saved.FindAll(saved => saved.Scheme == scheme && state.IsPending(saved));
                if (items.Count == 0)
                {
                    continue;
                }

                bool exists;
                try
                {
                    exists = plan.SchemeExists(scheme);
                }
                catch (PowerPlanException e)
                {
                    foreach (SavedValue saved in items)
                    {
                        result.Add(new ChangeRecord(PowerSettingCatalog.Get(saved.SettingId), scheme, scheme.ToString(),
                            ChangeStatus.Failed, to: saved.Original, error: e, battery: saved.Battery));
                    }

                    continue;
                }

                if (!exists)
                {
                    foreach (SavedValue saved in items)
                    {
                        result.Add(new ChangeRecord(
                            PowerSettingCatalog.Get(saved.SettingId), scheme, scheme.ToString(), ChangeStatus.PlanDeleted,
                            to: saved.Original, battery: saved.Battery));
                        state.Saved.Remove(saved);
                    }

                    continue;
                }

                string name = SafeName(scheme);
                foreach (SavedValue saved in items)
                {
                    PowerSettingDefinition definition = PowerSettingCatalog.Get(saved.SettingId);
                    uint? before = TryRead(scheme, definition, saved.Battery);
                    try
                    {
                        Write(scheme, definition, saved.Battery, saved.Original);
                        state.Saved.Remove(saved);
                        result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.Restored, before, saved.Original, battery: saved.Battery));
                        activeChanged |= scheme == active;
                    }
                    catch (PowerPlanException e) when (e.Kind == PowerErrorKind.NotFound)
                    {
                        state.Saved.Remove(saved);
                        result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.NotAvailable, before, saved.Original, e, saved.Battery));
                    }
                    catch (PowerPlanException e)
                    {
                        result.Add(new ChangeRecord(definition, scheme, name, ChangeStatus.Failed, before, saved.Original, e, saved.Battery));
                    }
                }
            }

            return activeChanged;
        }

        private bool MayExist(Guid scheme)
        {
            try
            {
                return plan.SchemeExists(scheme);
            }
            catch (PowerPlanException)
            {
                return true;
            }
        }

        private List<Guid> DistinctSchemes()
        {
            var schemes = new List<Guid>();
            foreach (SavedValue saved in state.Saved)
            {
                if (!schemes.Contains(saved.Scheme))
                {
                    schemes.Add(saved.Scheme);
                }
            }

            return schemes;
        }

        private bool Activate(Guid scheme, OperationResult result)
        {
            try
            {
                plan.SetActiveScheme(scheme);
                return true;
            }
            catch (PowerPlanException e)
            {
                result.AddProblem("Windows did not switch to or refresh the power plan. " + e.Explanation, e);
                return false;
            }
        }

        private uint? TryRead(Guid scheme, PowerSettingDefinition definition, bool battery)
        {
            try
            {
                return Read(scheme, definition, battery);
            }
            catch (PowerPlanException)
            {
                return null;
            }
        }

        private uint? Read(Guid scheme, PowerSettingDefinition definition, bool battery) =>
            battery ? plan.ReadDcValue(scheme, definition) : plan.ReadAcValue(scheme, definition);

        private void Write(Guid scheme, PowerSettingDefinition definition, bool battery, uint value)
        {
            if (battery)
            {
                plan.WriteDcValue(scheme, definition, value);
            }
            else
            {
                plan.WriteAcValue(scheme, definition, value);
            }
        }

        private string SafeName(Guid scheme)
        {
            try
            {
                string name = plan.GetSchemeName(scheme);
                return name.Length > 0 ? name : scheme.ToString();
            }
            catch (PowerPlanException)
            {
                return scheme.ToString();
            }
        }

        private void Persist()
        {
            state.UpdateVersion();
            store.Save(state);
        }
    }
}
