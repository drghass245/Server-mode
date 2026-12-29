using System;
using System.IO;
using System.Linq;
using System.Text;
using ServerMode.Core;
using Xunit;

namespace ServerMode.Core.Tests
{
    public class StoreTests
    {
        private static readonly Guid A = FakePowerPlan.Balanced;

        [Fact]
        public void SavedState_RoundTrips()
        {
            using var folder = new TempFolder();
            var store = new FileStateStore(folder.File("state.json"));
            ServerModeState state = ServerModeState.CreateEmpty();
            state.IsOn = true;
            state.OnSinceUtc = new DateTime(2026, 12, 14, 9, 30, 0, DateTimeKind.Utc);
            state.OriginalActiveScheme = A;
            state.Saved.Add(new SavedValue(A, SettingId.SleepAfter, 1800));
            store.Save(state);

            StateLoadResult loaded = store.Load();

            Assert.Equal(StateLoadStatus.Ok, loaded.Status);
            Assert.True(loaded.State!.IsOn);
            Assert.Equal(state.OnSinceUtc, loaded.State.OnSinceUtc);
            Assert.Equal(DateTimeKind.Utc, loaded.State.OnSinceUtc!.Value.Kind);
            Assert.Equal(A, loaded.State.OriginalActiveScheme);
            SavedValue saved = Assert.Single(loaded.State.Saved);
            Assert.Equal(SettingId.SleepAfter, saved.SettingId);
            Assert.Equal(1800u, saved.Original);
            Assert.False(File.Exists(folder.File("state.json.tmp")));
        }

        [Theory]
        [InlineData("")]
        [InlineData("{ not json")]
        [InlineData("[1,2,3]")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[{\"scheme\":\"381b4222-f694-41f0-9685-ff5bb260df2e\",\"setting\":2,\"orig")]
        [InlineData("{\"version\":3,\"isOn\":false,\"saved\":[]}")]
        [InlineData("{\"version\":2,\"isOn\":false,\"saved\":[],\"workOnBattery\":true}")]
        [InlineData("{\"isOn\":false,\"saved\":[]}")]
        [InlineData("{\"version\":1,\"isOn\":false}")]
        [InlineData("{\"version\":1,\"isOn\":true,\"saved\":[]}")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[{\"scheme\":\"381b4222-f694-41f0-9685-ff5bb260df2e\",\"setting\":99,\"original\":0}]}")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[{\"scheme\":\"381b4222-f694-41f0-9685-ff5bb260df2e\",\"setting\":1,\"original\":7}]}")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[{\"scheme\":\"00000000-0000-0000-0000-000000000000\",\"setting\":2,\"original\":0}]}")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[{\"scheme\":\"381b4222-f694-41f0-9685-ff5bb260df2e\",\"setting\":2,\"original\":-1}]}")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[{\"scheme\":\"not-a-guid\",\"setting\":2,\"original\":0}]}")]
        [InlineData("{\"version\":1,\"isOn\":false,\"saved\":[null]}")]
        public void DamagedOrTamperedFile_IsInvalidNotACrash(string content)
        {
            using var folder = new TempFolder();
            File.WriteAllText(folder.File("state.json"), content);

            StateLoadResult result = new FileStateStore(folder.File("state.json")).Load();

            Assert.Equal(StateLoadStatus.Invalid, result.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Problem));
            Assert.Null(result.State);
        }

        [Fact]
        public void Settings_RoundTrip()
        {
            using var folder = new TempFolder();
            var store = new SettingsStore(folder.File("settings.json"));
            AppSettings settings = AppSettings.CreateDefault();
            settings.StartWithWindows = false;
            settings.Notifications = false;
            settings.Hotkey = "Ctrl+Win+F9";
            settings.Corner = WindowCorner.BottomRight;
            store.Save(settings);

            AppSettings loaded = store.Load(out string? problem);

            Assert.Null(problem);
            Assert.False(loaded.StartWithWindows);
            Assert.False(loaded.Notifications);
            Assert.Equal("Ctrl+Win+F9", loaded.GetHotkey()!.ToString());
            Assert.Equal(WindowCorner.BottomRight, loaded.Corner);
        }

        [Theory]
        [InlineData("{ broken")]
        [InlineData("{\"version\":7,\"startWithWindows\":false,\"hotkey\":\"\",\"notifications\":false}")]
        public void Settings_DamagedFileFallsBackToDefaults(string content)
        {
            using var folder = new TempFolder();
            File.WriteAllText(folder.File("settings.json"), content);

            AppSettings settings = new SettingsStore(folder.File("settings.json")).Load(out string? problem);

            Assert.NotNull(problem);
            Assert.True(settings.StartWithWindows);
        }
    }
}
