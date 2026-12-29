using System;
using System.Collections.Generic;
using System.IO;
using ServerMode.Core;

namespace ServerMode.Core.Tests
{
    internal sealed class FakePowerPlan : IPowerPlan
    {
        public static readonly Guid Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        public static readonly Guid HighPerformance = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

        public readonly Dictionary<Guid, string> Schemes = new Dictionary<Guid, string>();
        public readonly Dictionary<(Guid, SettingId), uint> Values = new Dictionary<(Guid, SettingId), uint>();
        public readonly Dictionary<(Guid, SettingId), uint> BatteryValues = new Dictionary<(Guid, SettingId), uint>();
        public readonly HashSet<SettingId> MissingSettings = new HashSet<SettingId>();
        public readonly List<Guid> Activations = new List<Guid>();

        public Guid Active { get; set; }

        public Func<Guid, SettingId, uint, PowerPlanException?> FailWrite { get; set; } = (_, _, _) => null;

        public Func<Guid, SettingId, uint, PowerPlanException?> FailBatteryWrite { get; set; } = (_, _, _) => null;

        public Func<Guid, SettingId, PowerPlanException?> FailRead { get; set; } = (_, _) => null;

        public PowerPlanException? FailActivate { get; set; }

        public int WriteCount { get; private set; }

        public static FakePowerPlan CreateLaptop()
        {
            var plan = new FakePowerPlan();
            plan.AddScheme(Balanced, "Balanced", lid: 1, sleep: 1800, hibernate: 10800, wifi: 2);
            plan.AddScheme(HighPerformance, "High performance", lid: 1, sleep: 3600, hibernate: 0, wifi: 0);
            plan.Active = Balanced;
            return plan;
        }

        public static PowerPlanException AccessDenied(string operation = "PowerWriteACValueIndex") =>
            new PowerPlanException(operation, PowerErrorKind.AccessDenied, 5);

        public void AddScheme(Guid scheme, string name, uint lid, uint sleep, uint hibernate, uint wifi)
        {
            Schemes[scheme] = name;
            Values[(scheme, SettingId.LidClose)] = lid;
            Values[(scheme, SettingId.SleepAfter)] = sleep;
            Values[(scheme, SettingId.HibernateAfter)] = hibernate;
            Values[(scheme, SettingId.WifiPowerSaving)] = wifi;

            BatteryValues[(scheme, SettingId.LidClose)] = 2;
            BatteryValues[(scheme, SettingId.SleepAfter)] = sleep / 6 + 1;
            BatteryValues[(scheme, SettingId.HibernateAfter)] = hibernate + 77;
            BatteryValues[(scheme, SettingId.WifiPowerSaving)] = 3;
        }

        public uint Get(Guid scheme, SettingId setting) => Values[(scheme, setting)];

        public Dictionary<(Guid, SettingId), uint> Copy() => new Dictionary<(Guid, SettingId), uint>(Values);

        public uint GetBattery(Guid scheme, SettingId setting) => BatteryValues[(scheme, setting)];

        public Dictionary<(Guid, SettingId), uint> CopyBattery() => new Dictionary<(Guid, SettingId), uint>(BatteryValues);

        public Guid GetActiveScheme() => Active;

        public void SetActiveScheme(Guid scheme)
        {
            if (FailActivate != null)
            {
                throw FailActivate;
            }

            RequireScheme(scheme, "PowerSetActiveScheme");
            Active = scheme;
            Activations.Add(scheme);
        }

        public Func<Guid, PowerPlanException?> FailExists { get; set; } = _ => null;

        public bool SchemeExists(Guid scheme) => FailExists(scheme) is PowerPlanException e ? throw e : Schemes.ContainsKey(scheme);

        public string GetSchemeName(Guid scheme)
        {
            RequireScheme(scheme, "PowerReadFriendlyName");
            return Schemes[scheme];
        }

        public uint? ReadAcValue(Guid scheme, PowerSettingDefinition setting) => Read(Values, scheme, setting);

        public uint? ReadDcValue(Guid scheme, PowerSettingDefinition setting) => Read(BatteryValues, scheme, setting);

        public void WriteAcValue(Guid scheme, PowerSettingDefinition setting, uint value) =>
            Write(Values, FailWrite, scheme, setting, value);

        public void WriteDcValue(Guid scheme, PowerSettingDefinition setting, uint value) =>
            Write(BatteryValues, FailBatteryWrite, scheme, setting, value);

        private uint? Read(Dictionary<(Guid, SettingId), uint> values, Guid scheme, PowerSettingDefinition setting)
        {
            RequireScheme(scheme, "PowerReadACValueIndex");
            PowerPlanException? failure = FailRead(scheme, setting.Id);
            if (failure != null)
            {
                throw failure;
            }

            if (MissingSettings.Contains(setting.Id))
            {
                return null;
            }

            return values[(scheme, setting.Id)];
        }

        private void Write(
            Dictionary<(Guid, SettingId), uint> values, Func<Guid, SettingId, uint, PowerPlanException?> fail,
            Guid scheme, PowerSettingDefinition setting, uint value)
        {
            RequireScheme(scheme, "PowerWriteACValueIndex");
            PowerPlanException? failure = fail(scheme, setting.Id, value);
            if (failure != null)
            {
                throw failure;
            }

            if (MissingSettings.Contains(setting.Id))
            {
                throw new PowerPlanException("PowerWriteACValueIndex", PowerErrorKind.NotFound, 2);
            }

            values[(scheme, setting.Id)] = value;
            WriteCount++;
        }

        private void RequireScheme(Guid scheme, string operation)
        {
            if (!Schemes.ContainsKey(scheme))
            {
                throw new PowerPlanException(operation, PowerErrorKind.NotFound, 2);
            }
        }
    }

    internal sealed class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; } = new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);
    }

    internal sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "servermode-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string File(string name) => System.IO.Path.Combine(Path, name);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    internal sealed class EngineFixture : IDisposable
    {
        private readonly TempFolder folder = new TempFolder();

        public EngineFixture(bool hasLid = true)
        {
            Plan = FakePowerPlan.CreateLaptop();
            Store = new FileStateStore(folder.File("state.json"));
            Clock = new FakeClock();
            HasLid = hasLid;
            Engine = NewEngine();
        }

        public FakePowerPlan Plan { get; }

        public FileStateStore Store { get; }

        public FakeClock Clock { get; }

        public bool HasLid { get; }

        public ServerModeEngine Engine { get; private set; }

        public ServerModeEngine Restart()
        {
            Engine = NewEngine();
            return Engine;
        }

        public void Dispose() => folder.Dispose();

        private ServerModeEngine NewEngine()
        {
            var engine = new ServerModeEngine(Plan, Store, Clock, HasLid);
            engine.Load();
            return engine;
        }
    }
}
