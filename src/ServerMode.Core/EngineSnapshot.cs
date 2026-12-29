using System;
using System.Collections.Generic;

namespace ServerMode.Core
{
    public enum SettingAvailability
    {
        Available,

        NotAvailable,

        NotApplicable,

        Unreadable,
    }

    public sealed class SettingRow
    {
        public SettingRow(PowerSettingDefinition setting, SettingAvailability availability, uint? current, uint? original, bool drifted)
        {
            Setting = setting;
            Availability = availability;
            Current = current;
            Original = original;
            Drifted = drifted;
        }

        public PowerSettingDefinition Setting { get; }

        public SettingAvailability Availability { get; }

        public uint? Current { get; }

        public uint? Original { get; }

        public bool Drifted { get; }
    }

    public sealed class PendingRestore
    {
        public PendingRestore(PowerSettingDefinition setting, Guid scheme, string schemeName, uint original, bool battery = false)
        {
            Battery = battery;
            Setting = setting;
            Scheme = scheme;
            SchemeName = schemeName;
            Original = original;
        }

        public PowerSettingDefinition Setting { get; }

        public Guid Scheme { get; }

        public string SchemeName { get; }

        public uint Original { get; }

        public bool Battery { get; }
    }

    public sealed class EngineSnapshot
    {
        public EngineSnapshot(
            bool isOn, DateTime? onSinceUtc, Guid? activeScheme, string? activeSchemeName,
            IReadOnlyList<SettingRow> rows, IReadOnlyList<PendingRestore> pending, string? stateProblem, string? readProblem,
            bool workOnBattery = false, IReadOnlyList<SettingRow>? batteryRows = null)
        {
            WorkOnBattery = workOnBattery;
            BatteryRows = batteryRows ?? Array.Empty<SettingRow>();
            IsOn = isOn;
            OnSinceUtc = onSinceUtc;
            ActiveScheme = activeScheme;
            ActiveSchemeName = activeSchemeName;
            Rows = rows;
            Pending = pending;
            StateProblem = stateProblem;
            ReadProblem = readProblem;
        }

        public bool IsOn { get; }

        public DateTime? OnSinceUtc { get; }

        public Guid? ActiveScheme { get; }

        public string? ActiveSchemeName { get; }

        public IReadOnlyList<SettingRow> Rows { get; }

        public bool WorkOnBattery { get; }

        public IReadOnlyList<SettingRow> BatteryRows { get; }

        public IReadOnlyList<PendingRestore> Pending { get; }

        public string? StateProblem { get; }

        public string? ReadProblem { get; }

        public bool HasDrift => AnyDrifted(Rows) || AnyDrifted(BatteryRows);

        private static bool AnyDrifted(IReadOnlyList<SettingRow> rows)
        {
            foreach (SettingRow row in rows)
            {
                if (row.Drifted)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
