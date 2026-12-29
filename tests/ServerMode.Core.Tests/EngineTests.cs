using System;
using System.IO;
using System.Linq;
using ServerMode.Core;
using Xunit;

namespace ServerMode.Core.Tests
{
    public class EngineTests
    {
        private static readonly Guid A = FakePowerPlan.Balanced;
        private static readonly Guid B = FakePowerPlan.HighPerformance;

        [Fact]
        public void TurnOn_SetsEveryTargetOnTheActivePlan()
        {
            using var f = new EngineFixture();
            OperationResult result = f.Engine.TurnOn();

            Assert.False(result.HasProblems);
            Assert.True(result.IsOnAfter);
            Assert.Equal(0u, f.Plan.Get(A, SettingId.LidClose));
            Assert.Equal(0u, f.Plan.Get(A, SettingId.SleepAfter));
            Assert.Equal(0u, f.Plan.Get(A, SettingId.HibernateAfter));
            Assert.Equal(0u, f.Plan.Get(A, SettingId.WifiPowerSaving));
            Assert.Equal(new[] { A }, f.Plan.Activations);
            Assert.Equal(3600u, f.Plan.Get(B, SettingId.SleepAfter));
            Assert.Equal(4, result.Changes.Count(c => c.Status == ChangeStatus.Applied));
        }

        [Fact]
        public void TurnOff_RestoresExactOriginalsAndLeavesNothingPending()
        {
            using var f = new EngineFixture();
            var before = f.Plan.Copy();
            f.Engine.TurnOn();
            OperationResult result = f.Engine.TurnOff();

            Assert.False(result.HasProblems);
            Assert.False(result.IsOnAfter);
            Assert.Equal(0, result.PendingAfter);
            Assert.Equal(before, f.Plan.Values);
            EngineSnapshot snapshot = f.Engine.GetSnapshot();
            Assert.Empty(snapshot.Pending);
            Assert.False(snapshot.IsOn);
        }

        [Fact]
        public void PcWithoutLid_LeavesLidSettingAlone()
        {
            using var f = new EngineFixture(hasLid: false);
            OperationResult on = f.Engine.TurnOn();

            Assert.Contains(on.Changes, c => c.Setting.Id == SettingId.LidClose && c.Status == ChangeStatus.NotApplicable);
            Assert.Equal(1u, f.Plan.Get(A, SettingId.LidClose));
            Assert.False(on.HasProblems);
        }

        [Fact]
        public void MissingWifiSetting_IsSkippedWithoutError()
        {
            using var f = new EngineFixture();
            f.Plan.MissingSettings.Add(SettingId.WifiPowerSaving);
            OperationResult on = f.Engine.TurnOn();

            Assert.False(on.HasProblems);
            Assert.Contains(on.Changes, c => c.Setting.Id == SettingId.WifiPowerSaving && c.Status == ChangeStatus.NotAvailable);
            Assert.False(f.Engine.TurnOff().HasProblems);
        }

        [Fact]
        public void OriginalsArePersistedBeforeAnyValueChanges()
        {
            using var f = new EngineFixture();
            f.Plan.FailWrite = (scheme, setting, value) =>
            {
                StateLoadResult onDisk = f.Store.Load();
                Assert.Equal(StateLoadStatus.Ok, onDisk.Status);
                Assert.True(onDisk.State!.IsOn);
                Assert.Equal(4, onDisk.State.Saved.Count);
                return null;
            };

            f.Engine.TurnOn();
            Assert.Equal(4, f.Plan.WriteCount);
        }

        [Fact]
        public void RestoreRefused_ModeStillTurnsOffAndItemIsPending()
        {
            using var f = new EngineFixture();
            f.Engine.TurnOn();
            f.Plan.FailWrite = (_, setting, _) => setting == SettingId.SleepAfter ? FakePowerPlan.AccessDenied() : null;
            OperationResult off = f.Engine.TurnOff();

            Assert.False(off.IsOnAfter);
            Assert.Equal(1, off.PendingAfter);
            Assert.Equal(1u, f.Plan.Get(A, SettingId.LidClose));
            PendingRestore pending = Assert.Single(f.Engine.GetSnapshot().Pending);
            Assert.Equal(SettingId.SleepAfter, pending.Setting.Id);
            Assert.Equal(1800u, pending.Original);
        }

        [Fact]
        public void RetryRestore_FinishesPendingItems()
        {
            using var f = new EngineFixture();
            f.Engine.TurnOn();
            f.Plan.FailWrite = (_, setting, _) => setting == SettingId.SleepAfter ? FakePowerPlan.AccessDenied() : null;
            f.Engine.TurnOff();

            Assert.Equal(1, f.Engine.RetryRestore().PendingAfter);
            f.Plan.FailWrite = (_, _, _) => null;
            OperationResult retry = f.Engine.RetryRestore();

            Assert.Equal(0, retry.PendingAfter);
            Assert.False(retry.HasProblems);
            Assert.Equal(1800u, f.Plan.Get(A, SettingId.SleepAfter));
        }

        [Fact]
        public void PlanSwitchedWhileOn_IsFollowedAndBothAreRestored()
        {
            using var f = new EngineFixture();
            var before = f.Plan.Copy();
            f.Engine.TurnOn();

            f.Plan.Active = B;
            OperationResult follow = f.Engine.FollowActiveScheme();
            Assert.True(follow.Any(ChangeStatus.Applied));
            Assert.Equal(0u, f.Plan.Get(B, SettingId.SleepAfter));

            OperationResult off = f.Engine.TurnOff();
            Assert.False(off.HasProblems);
            Assert.Equal(before, f.Plan.Values);
            Assert.Equal(A, f.Plan.Active);
            Assert.Equal("Balanced", off.ReactivatedPlan);
        }

        [Fact]
        public void DeletedPlan_IsReportedAndNotLeftPending()
        {
            using var f = new EngineFixture();
            f.Engine.TurnOn();
            f.Plan.Active = B;
            f.Engine.FollowActiveScheme();
            f.Plan.Schemes.Remove(A);

            OperationResult off = f.Engine.TurnOff();

            Assert.False(off.HasProblems);
            Assert.Equal(0, off.PendingAfter);
            Assert.Contains(off.Changes, c => c.Status == ChangeStatus.PlanDeleted);
            Assert.Equal(3600u, f.Plan.Get(B, SettingId.SleepAfter));
            Assert.Equal(B, f.Plan.Active);
        }

        [Fact]
        public void RestartWhileOn_ResumesAndStillRestoresOriginals()
        {
            using var f = new EngineFixture();
            var before = f.Plan.Copy();
            f.Engine.TurnOn();
            f.Plan.Values[(A, SettingId.SleepAfter)] = 900;

            ServerModeEngine restarted = f.Restart();
            Assert.True(restarted.IsOn);
            OperationResult resume = restarted.Resume();
            Assert.True(resume.IsOnAfter);
            Assert.Equal(0u, f.Plan.Get(A, SettingId.SleepAfter));

            restarted.TurnOff();
            Assert.Equal(before, f.Plan.Values);
        }

        [Fact]
        public void CrashDuringRestore_NextStartFinishesIt()
        {
            using var f = new EngineFixture();
            var before = f.Plan.Copy();
            f.Engine.TurnOn();
            f.Plan.FailWrite = (_, _, _) => throw new InvalidOperationException("process killed");
            Assert.Throws<InvalidOperationException>(() => f.Engine.TurnOff());
            f.Plan.FailWrite = (_, _, _) => null;

            ServerModeEngine restarted = f.Restart();
            Assert.False(restarted.IsOn);
            restarted.Resume();
            Assert.Equal(before, f.Plan.Values);
        }

        [Fact]
        public void DamagedStateFile_BlocksChangesUntilReset()
        {
            using var f = new EngineFixture();
            File.WriteAllText(f.Store.FilePath, "{ not json");

            ServerModeEngine engine = f.Restart();
            Assert.NotNull(engine.StateProblem);
            OperationResult blocked = engine.TurnOn();
            Assert.True(blocked.HasProblems);
            Assert.Equal(0, f.Plan.WriteCount);

            engine.ResetState();
            Assert.Null(engine.StateProblem);
            Assert.True(File.Exists(f.Store.SetAsidePath));
            Assert.False(engine.TurnOn().HasProblems);
        }
    }
}
