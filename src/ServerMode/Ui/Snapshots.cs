using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ServerMode.Core;
using ServerMode.Platform;

namespace ServerMode.Ui
{
    internal static class Snapshots
    {
        private static readonly Guid Plan = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");

        public static int Render(string folder)
        {
            Directory.CreateDirectory(folder);
            var scenarios = new Dictionary<string, DisplayState>
            {
                ["off"] = Off(),
                ["on"] = On(drift: false, battery: false),
                ["on-battery"] = On(drift: false, battery: true),
                ["on-battery-work"] = On(drift: false, battery: true, workOnBattery: true),
                ["on-plugged-work"] = On(drift: false, battery: false, workOnBattery: true),
                ["on-battery-low"] = On(drift: false, battery: true, percent: 12),
                ["on-drift"] = On(drift: true, battery: false),
                ["off-pending"] = OffPending(),
                ["damaged"] = Damaged(),
                ["settings"] = On(drift: false, battery: false),
            };

            foreach (AppTheme theme in new[] { AppTheme.Light, AppTheme.Dark })
            {
                App.ApplyTheme(theme);
                foreach (KeyValuePair<string, DisplayState> scenario in scenarios)
                {
                    foreach (double scale in new[] { 1.0, 1.5 })
                    {
                        string name = $"{scenario.Key}-{theme.ToString().ToLowerInvariant()}-{scale * 100:0}.png";
                        RenderOne(scenario.Value, scale, Path.Combine(folder, name), expandFirst: scenario.Key == "settings",
                            settingsPage: scenario.Key == "settings");
                    }
                }
            }

            return 0;
        }

        private static void RenderOne(DisplayState state, double scale, string path, bool expandFirst, bool settingsPage)
        {
            var model = new MainViewModel(new NoActions());
            model.Update(state);
            model.ShowSettings = settingsPage;
            if (expandFirst && model.Activity.Count > 0)
            {
                model.Activity[0].IsExpanded = true;
            }

            var view = new MainView { DataContext = model, Width = 384 };
            view.Measure(new Size(384, double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();

            int width = (int)Math.Ceiling(view.ActualWidth * scale);
            int height = (int)Math.Ceiling(view.ActualHeight * scale);
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream file = File.Create(path))
            {
                encoder.Save(file);
            }
        }

        private static DisplayState Off() => State(isOn: false, current: new uint[] { 1, 1800, 10800, 2 }, originals: null,
            Activity(
                (ActivityKind.Success, "Server Mode turned off, all settings restored", "Power plan: Balanced\nSleep after: Never → 30 min"),
                (ActivityKind.Success, "Server Mode turned on", "Power plan: Balanced\nSleep after: 30 min → Never")));

        private static DisplayState On(bool drift, bool battery, bool workOnBattery = false, int percent = 87)
        {
            DisplayState state = State(isOn: true, current: new uint[] { 0, drift ? 600u : 0, 0, 0 }, originals: new uint[] { 1, 1800, 10800, 2 },
                Activity(
                    (ActivityKind.Success, "Server Mode turned on", "Power plan: Balanced\nClosing the lid: Sleep → Do nothing\nSleep after: 30 min → Never"),
                    (ActivityKind.Info, "Plugged in: keep-awake resumed", null),
                    (ActivityKind.Success, "Server Mode turned off, all settings restored", null),
                    (ActivityKind.Success, "Server Mode turned on", null),
                    (ActivityKind.Info, "Server Mode resumed after the app started", null),
                    (ActivityKind.Info, "Details copied to the clipboard", null)),
                battery: battery, keepAwake: !battery || workOnBattery, workOnBattery: workOnBattery, percent: percent);
            return state;
        }

        private static DisplayState OffPending() => State(isOn: false, current: new uint[] { 1, 0, 10800, 2 }, originals: null,
            Activity((ActivityKind.Warning, "Server Mode is off, but 1 setting wasn't restored",
                "Power plan: Balanced\nSleep after: not restored to 30 min. Windows denied access; a group policy or administrator may manage this setting.\nUse Try again, or restart the PC and Server Mode retries automatically.")),
            pending: true);

        private static DisplayState Damaged()
        {
            DisplayState state = State(isOn: false, current: new uint[] { 1, 1800, 10800, 2 }, originals: null,
                Activity((ActivityKind.Error, "Saved state is damaged", "Server Mode cannot tell what the original power settings were.")),
                stateProblem: "The file is not valid JSON for this version.");
            return state;
        }

        private static DisplayState State(
            bool isOn, uint[] current, uint[]? originals, IReadOnlyList<ActivityEntry> activity,
            bool battery = false, bool keepAwake = false, bool pending = false, string? stateProblem = null,
            bool workOnBattery = false, int percent = 87)
        {
            var rows = new List<SettingRow>();
            for (int i = 0; i < PowerSettingCatalog.All.Count; i++)
            {
                PowerSettingDefinition setting = PowerSettingCatalog.All[i];
                bool drifted = isOn && current[i] != setting.Target;
                rows.Add(new SettingRow(setting, SettingAvailability.Available, current[i], originals?[i], drifted));
            }

            var pendingList = new List<PendingRestore>();
            if (pending)
            {
                pendingList.Add(new PendingRestore(PowerSettingCatalog.SleepAfter, Plan, "Balanced", 1800));
            }

            var snapshot = new EngineSnapshot(isOn, isOn ? DateTime.UtcNow.AddHours(-2) : (DateTime?)null, Plan, "Balanced",
                rows, pendingList, stateProblem, null, workOnBattery);
            return new DisplayState(snapshot, new PowerStatus(battery ? PowerSource.Battery : PowerSource.Ac, percent),
                new PowerCapabilities(true, true, true), keepAwake, activity, AppSettings.CreateDefault())
            {
                Version = "2.1.2",
                Uptime = new TimeSpan(1, 0, 30, 14),
            };
        }

        private static IReadOnlyList<ActivityEntry> Activity(params (ActivityKind Kind, string Title, string? Details)[] items)
        {
            var list = new List<ActivityEntry>();
            DateTime time = DateTime.UtcNow.AddMinutes(-3);
            foreach ((ActivityKind kind, string title, string? details) in items)
            {
                list.Add(new ActivityEntry(time, kind, title, details));
                time = time.AddMinutes(-47);
            }

            return list;
        }

        private sealed class NoActions : IAppActions
        {
            public void Toggle()
            {
            }

            public void SetWorkOnBattery(bool enabled)
            {
            }

            public void RetryRestore()
            {
            }

            public void Reapply()
            {
            }

            public void ResetState()
            {
            }

            public void SetStartWithWindows(bool enabled)
            {
            }

            public void SetNotifications(bool enabled)
            {
            }

            public void SetWindowCorner(WindowCorner corner)
            {
            }

            public string? SetHotkey(HotkeyGesture? gesture) => null;

            public void OpenStartupAppsSettings()
            {
            }

            public void CopyDiagnostics()
            {
            }

            public void Quit()
            {
            }
        }
    }
}
