using System;
using System.Collections.Generic;

namespace ServerMode.Core
{
    public enum SettingId
    {
        LidClose = 1,
        SleepAfter = 2,
        HibernateAfter = 3,
        WifiPowerSaving = 4,
    }

    public enum ValueKind
    {
        LidAction,

        Timeout,

        WifiMode,
    }

    public sealed class PowerSettingDefinition
    {
        internal PowerSettingDefinition(
            SettingId id, string name, Guid subgroup, Guid setting, ValueKind kind, uint target, uint maxValue, bool requiresLid)
        {
            Id = id;
            Name = name;
            Subgroup = subgroup;
            Setting = setting;
            Kind = kind;
            Target = target;
            MaxValue = maxValue;
            RequiresLid = requiresLid;
        }

        public SettingId Id { get; }

        public string Name { get; }

        public Guid Subgroup { get; }

        public Guid Setting { get; }

        public ValueKind Kind { get; }

        public uint Target { get; }

        public uint MaxValue { get; }

        public bool RequiresLid { get; }

        public bool IsValidValue(uint value) => value <= MaxValue;

        public override string ToString() => Name;
    }

    public static class PowerSettingCatalog
    {
        private static readonly Guid ButtonsSubgroup = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347");
        private static readonly Guid SleepSubgroup = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        private static readonly Guid WirelessSubgroup = new Guid("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1");

        public static readonly PowerSettingDefinition LidClose = new PowerSettingDefinition(
            SettingId.LidClose, "Closing the lid", ButtonsSubgroup, new Guid("5ca83367-6e45-459f-a27b-476b1d01c936"),
            ValueKind.LidAction, target: 0, maxValue: 3, requiresLid: true);

        public static readonly PowerSettingDefinition SleepAfter = new PowerSettingDefinition(
            SettingId.SleepAfter, "Sleep after", SleepSubgroup, new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da"),
            ValueKind.Timeout, target: 0, maxValue: uint.MaxValue, requiresLid: false);

        public static readonly PowerSettingDefinition HibernateAfter = new PowerSettingDefinition(
            SettingId.HibernateAfter, "Hibernate after", SleepSubgroup, new Guid("9d7815a6-7ee4-497e-8888-515a05f02364"),
            ValueKind.Timeout, target: 0, maxValue: uint.MaxValue, requiresLid: false);

        public static readonly PowerSettingDefinition WifiPowerSaving = new PowerSettingDefinition(
            SettingId.WifiPowerSaving, "Wi-Fi power saving", WirelessSubgroup, new Guid("12bbebe6-58d6-4636-95bb-3217ef867c1a"),
            ValueKind.WifiMode, target: 0, maxValue: 3, requiresLid: false);

        public static IReadOnlyList<PowerSettingDefinition> All { get; } =
            new[] { LidClose, SleepAfter, HibernateAfter, WifiPowerSaving };

        public static bool TryGet(int id, out PowerSettingDefinition definition)
        {
            foreach (PowerSettingDefinition candidate in All)
            {
                if ((int)candidate.Id == id)
                {
                    definition = candidate;
                    return true;
                }
            }

            definition = null!;
            return false;
        }

        public static PowerSettingDefinition Get(SettingId id)
        {
            if (TryGet((int)id, out PowerSettingDefinition definition))
            {
                return definition;
            }

            throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown setting.");
        }
    }
}
