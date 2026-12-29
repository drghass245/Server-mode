using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;

namespace ServerMode.Core
{
    [DataContract(Name = "savedValue", Namespace = "")]
    public sealed class SavedValue
    {
        public SavedValue(Guid scheme, SettingId setting, uint original, bool battery = false)
        {
            Battery = battery;
            Scheme = scheme;
            Setting = (int)setting;
            Original = original;
        }

        [DataMember(Name = "scheme", Order = 0)]
        public Guid Scheme { get; private set; }

        [DataMember(Name = "setting", Order = 1)]
        public int Setting { get; private set; }

        [DataMember(Name = "original", Order = 2)]
        public uint Original { get; private set; }

        [DataMember(Name = "battery", Order = 3, EmitDefaultValue = false)]
        public bool Battery { get; private set; }

        public SettingId SettingId => (SettingId)Setting;
    }

    [DataContract(Name = "state", Namespace = "")]
    public sealed class ServerModeState
    {
        public const int BaseVersion = 1;

        public const int CurrentVersion = 2;
        public const int MaxSavedValues = 400;

        // The serializer does not run constructors or initializers; Validate() rejects whatever it leaves unset.
        private ServerModeState()
        {
        }

        [DataMember(Name = "version", Order = 0)]
        public int Version { get; private set; }

        [DataMember(Name = "isOn", Order = 1)]
        public bool IsOn { get; set; }

        [DataMember(Name = "onSinceUtc", Order = 2, EmitDefaultValue = false)]
        public DateTime? OnSinceUtc { get; set; }

        [DataMember(Name = "originalActiveScheme", Order = 3, EmitDefaultValue = false)]
        public Guid? OriginalActiveScheme { get; set; }

        [DataMember(Name = "saved", Order = 4)]
        public List<SavedValue> Saved { get; private set; } = null!;

        [DataMember(Name = "workOnBattery", Order = 5, EmitDefaultValue = false)]
        public bool WorkOnBattery { get; set; }

        public bool IsPending(SavedValue value) => !IsOn || (value.Battery && !WorkOnBattery);

        public int PendingCount
        {
            get
            {
                int count = 0;
                foreach (SavedValue value in Saved)
                {
                    if (IsPending(value))
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public static ServerModeState CreateEmpty() =>
            new ServerModeState { Version = BaseVersion, Saved = new List<SavedValue>() };

        internal void UpdateVersion() =>
            Version = WorkOnBattery || Saved.Exists(value => value.Battery) ? CurrentVersion : BaseVersion;

        public SavedValue? Find(Guid scheme, SettingId setting, bool battery = false)
        {
            foreach (SavedValue value in Saved)
            {
                if (value.Scheme == scheme && value.Setting == (int)setting && value.Battery == battery)
                {
                    return value;
                }
            }

            return null;
        }

        public IList<string> Validate()
        {
            var problems = new List<string>();
            if (Version < BaseVersion || Version > CurrentVersion)
            {
                problems.Add($"Unsupported state version {Version}.");
                return problems;
            }

            if (Saved == null)
            {
                problems.Add("The list of saved values is missing.");
                return problems;
            }

            if (Saved.Count > MaxSavedValues)
            {
                problems.Add($"Too many saved values ({Saved.Count}).");
                return problems;
            }

            if (IsOn && OnSinceUtc == null)
            {
                problems.Add("Server Mode is marked on without a start time.");
            }

            if (WorkOnBattery && !IsOn)
            {
                problems.Add("Work on battery is marked on while Server Mode is off.");
            }

            if (OriginalActiveScheme == Guid.Empty)
            {
                problems.Add("The original power plan is empty.");
            }

            var seen = new HashSet<string>();
            foreach (SavedValue value in Saved)
            {
                if (value == null)
                {
                    problems.Add("A saved value is empty.");
                    continue;
                }

                if (value.Scheme == Guid.Empty)
                {
                    problems.Add("A saved value has no power plan.");
                }

                if (!PowerSettingCatalog.TryGet(value.Setting, out PowerSettingDefinition definition))
                {
                    problems.Add($"A saved value refers to unknown setting {value.Setting}.");
                    continue;
                }

                if (!definition.IsValidValue(value.Original))
                {
                    problems.Add($"The saved value of '{definition.Name}' is out of range ({value.Original}).");
                }

                if (!seen.Add(value.Scheme.ToString("N") + ":" + value.Setting + (value.Battery ? ":battery" : string.Empty)))
                {
                    problems.Add($"'{definition.Name}' is saved twice for the same power plan.");
                }
            }

            return problems;
        }

        internal void NormalizeAfterLoad()
        {
            if (OnSinceUtc.HasValue)
            {
                DateTime time = OnSinceUtc.Value;
                OnSinceUtc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);
            }
        }
    }

    public enum StateLoadStatus
    {
        Ok,
        Missing,
        Invalid,
    }

    public sealed class StateLoadResult
    {
        private StateLoadResult(StateLoadStatus status, ServerModeState? state, string? problem)
        {
            Status = status;
            State = state;
            Problem = problem;
        }

        public StateLoadStatus Status { get; }

        public ServerModeState? State { get; }

        public string? Problem { get; }

        public static StateLoadResult Ok(ServerModeState state) => new StateLoadResult(StateLoadStatus.Ok, state, null);

        public static StateLoadResult Missing() => new StateLoadResult(StateLoadStatus.Missing, null, null);

        public static StateLoadResult Invalid(string problem) => new StateLoadResult(StateLoadStatus.Invalid, null, problem);
    }

    public interface IStateStore
    {
        StateLoadResult Load();

        void Save(ServerModeState state);

        void Reset();
    }

    public sealed class FileStateStore : IStateStore
    {
        public const long MaxFileBytes = 256 * 1024;

        public FileStateStore(string path)
        {
            FilePath = path;
        }

        public string FilePath { get; }

        public string SetAsidePath => FilePath + ".invalid";

        public StateLoadResult Load()
        {
            if (!File.Exists(FilePath))
            {
                return StateLoadResult.Missing();
            }

            try
            {
                ServerModeState state = JsonFile.Deserialize<ServerModeState>(JsonFile.ReadLimited(FilePath, MaxFileBytes));
                IList<string> problems = state.Validate();
                if (problems.Count > 0)
                {
                    return StateLoadResult.Invalid(string.Join(" ", problems));
                }

                state.NormalizeAfterLoad();
                return StateLoadResult.Ok(state);
            }
            catch (InvalidDataException e)
            {
                return StateLoadResult.Invalid(e.Message);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return StateLoadResult.Invalid("The state file could not be read: " + e.Message);
            }
        }

        public void Save(ServerModeState state) => JsonFile.WriteAtomic(FilePath, JsonFile.Serialize(state));

        public void Reset()
        {
            if (File.Exists(FilePath))
            {
                if (File.Exists(SetAsidePath))
                {
                    File.Delete(SetAsidePath);
                }

                File.Move(FilePath, SetAsidePath);
            }
        }
    }
}
