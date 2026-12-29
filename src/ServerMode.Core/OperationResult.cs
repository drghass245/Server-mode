using System;
using System.Collections.Generic;

namespace ServerMode.Core
{
    public enum OperationKind
    {
        TurnOn,
        TurnOff,
        RetryRestore,
        FollowPlan,
        Reapply,
        Resume,
        StartWorkOnBattery,
        StopWorkOnBattery,
    }

    public enum ChangeStatus
    {
        Applied,

        AlreadySet,

        Restored,

        NotAvailable,

        NotApplicable,

        PlanDeleted,

        Failed,
    }

    public sealed class ChangeRecord
    {
        public ChangeRecord(
            PowerSettingDefinition setting, Guid scheme, string schemeName, ChangeStatus status,
            uint? from = null, uint? to = null, PowerPlanException? error = null, bool battery = false)
        {
            Battery = battery;
            Setting = setting;
            Scheme = scheme;
            SchemeName = schemeName;
            Status = status;
            From = from;
            To = to;
            Error = error;
        }

        public PowerSettingDefinition Setting { get; }

        public Guid Scheme { get; }

        public string SchemeName { get; }

        public ChangeStatus Status { get; }

        public uint? From { get; }

        public uint? To { get; }

        public PowerPlanException? Error { get; }

        public bool Battery { get; }

        public string Label => Battery ? Setting.Name + " (battery)" : Setting.Name;
    }

    public sealed class OperationResult
    {
        private readonly List<ChangeRecord> changes = new List<ChangeRecord>();
        private readonly List<string> problems = new List<string>();
        private readonly List<string> technical = new List<string>();

        public OperationResult(OperationKind kind)
        {
            Kind = kind;
        }

        public OperationKind Kind { get; }

        public IReadOnlyList<ChangeRecord> Changes => changes;

        public IReadOnlyList<string> Problems => problems;

        public IReadOnlyList<string> Technical => technical;

        public string? ReactivatedPlan { get; internal set; }

        public bool IsOnAfter { get; internal set; }

        public int PendingAfter { get; internal set; }

        public int FailedCount
        {
            get
            {
                int count = 0;
                foreach (ChangeRecord change in changes)
                {
                    if (change.Status == ChangeStatus.Failed)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public bool HasProblems => FailedCount > 0 || problems.Count > 0;

        public bool Any(ChangeStatus status)
        {
            foreach (ChangeRecord change in changes)
            {
                if (change.Status == status)
                {
                    return true;
                }
            }

            return false;
        }

        internal void Add(ChangeRecord change)
        {
            changes.Add(change);
            if (change.Error != null)
            {
                technical.Add($"{change.Label} [{change.Scheme}]: {change.Error.Message}");
            }
        }

        internal void AddProblem(string problem, Exception? cause = null)
        {
            problems.Add(problem);
            if (cause != null)
            {
                technical.Add(cause.GetType().Name + ": " + cause.Message);
            }
        }
    }
}
