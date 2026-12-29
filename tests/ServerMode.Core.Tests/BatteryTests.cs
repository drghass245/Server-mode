using System;
using System.IO;
using System.Linq;
using ServerMode.Core;
using Xunit;

namespace ServerMode.Core.Tests
{
    public class BatteryTests
    {
        private static readonly Guid A = FakePowerPlan.Balanced;
        private static readonly Guid B = FakePowerPlan.HighPerformance;

        [Fact]
        public void ServerModeAlone_NeverTouchesBatteryValues()
        {
            using var f = new EngineFixture();
            var before = f.Plan.CopyBattery();
            f.Engine.TurnOn();
            Assert.Equal(before, f.Plan.BatteryValues);
            f.Engine.TurnOff();
            Assert.Equal(before, f.Plan.BatteryValues);
        }

        [Fact]
        public void Stop_RestoresBatteryValuesAndKeepsServerModeOn()
        {
            using var f = new EngineFixture();
            var before = f.Plan.CopyBattery();
            f.Engine.TurnOn();
            f.Engine.StartWorkOnBattery();
            OperationResult result = f.Engine.StopWorkOnBattery();

            Assert.False(result.HasProblems);
            Assert.True(result.IsOnAfter);
            Assert.Equal(0, result.PendingAfter);
            Assert.False(f.Engine.WorkOnBattery);
            Assert.Equal(before, f.Plan.BatteryValues);
            Assert.Equal(0u, f.Plan.Get(A, SettingId.SleepAfter));
            Assert.Empty(f.Engine.GetSnapshot().BatteryRows);
        }

        [Fact]
        public void TurnOff_RestoresBothSidesAndEndsWorkOnBattery()
        {
            using var f = new EngineFixture();
            var ac = f.Plan.Copy();
            var dc = f.Plan.CopyBattery();
            for (int i = 0; i < 20; i++)
            {
                f.Engine.TurnOn();
                Assert.False(f.Engine.WorkOnBattery);
                f.Engine.StartWorkOnBattery();
                Assert.False(f.Engine.TurnOff().HasProblems);
                Assert.Equal(ac, f.Plan.Values);
                Assert.Equal(dc, f.Plan.BatteryValues);
            }
        }

        [Fact]
        public void Restart_ResumesWorkOnBatteryAndStillRestores()
        {
            using var f = new EngineFixture();
            var dc = f.Plan.CopyBattery();
            f.Engine.TurnOn();
            f.Engine.StartWorkOnBattery();
            f.Restart();
            Assert.True(f.Engine.WorkOnBattery);
            Assert.False(f.Engine.Resume().HasProblems);
            f.Engine.TurnOff();
            Assert.Equal(dc, f.Plan.BatteryValues);
        }

        [Fact]
        public void TurnOn_WhenStateCannotBeSaved_ChangesNothingAndStaysOff()
        {
            using var f = new EngineFixture();
            var before = f.Plan.Copy();
            var store = new FailingStore { Fail = true };
            var engine = new ServerModeEngine(f.Plan, store, f.Clock, hasLid: true);
            engine.Load();

            OperationResult result = engine.TurnOn();
            Assert.True(result.HasProblems);
            Assert.False(result.IsOnAfter);
            Assert.Equal(before, f.Plan.Values);

            store.Fail = false;
            Assert.False(engine.TurnOn().HasProblems);
            engine.TurnOff();
            Assert.Equal(before, f.Plan.Values);
        }

        [Theory]
        [InlineData(true, 16, false)]
        [InlineData(true, 15, true)]
        [InlineData(true, 0, true)]
        [InlineData(false, 5, false)]
        [InlineData(true, null, false)]
        public void Guard_StopsOnlyOnLowBattery(bool onBattery, int? percent, bool tooLow) =>
            Assert.Equal(tooLow, BatteryGuard.IsTooLow(onBattery, percent));

        private sealed class FailingStore : IStateStore
        {
            public bool Fail { get; set; }

            public StateLoadResult Load() => StateLoadResult.Missing();

            public void Save(ServerModeState state)
            {
                if (Fail)
                {
                    throw new IOException("disk full");
                }
            }

            public void Reset()
            {
            }
        }
    }
}
