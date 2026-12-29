using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ServerMode.Core;
using ServerMode.Platform;
using ServerMode.Tray;
using ServerMode.Ui;

namespace ServerMode
{
    internal static class AppPaths
    {
        public static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Server Mode");

        public static string State => Path.Combine(Folder, "state.json");

        public static string Settings => Path.Combine(Folder, "settings.json");

        public static string Activity => Path.Combine(Folder, "activity.jsonl");
    }

    internal sealed class AppController : IAppActions, IDisposable
    {
        private const string KeepAwakeReason = "Server Mode keeps this PC awake so it stays reachable.";
        private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly ActivityLog activity = new ActivityLog(AppPaths.Activity);
        private readonly SettingsStore settingsStore = new SettingsStore(AppPaths.Settings);
        private readonly MachineLock machineLock = new MachineLock();
        private readonly string exePath = Process.GetCurrentProcess().MainModule!.FileName!;
        private readonly string version = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
        private readonly DispatcherTimer refreshTimer;
        private AppSettings settings = AppSettings.CreateDefault();
        private ServerModeEngine engine = null!;
        private PowerCapabilities capabilities = new PowerCapabilities(false, false, false);
        private PowerStatus power = new PowerStatus(PowerSource.Unknown, null);
        private KeepAwake? keepAwake;
        private string? keepAwakeProblem;
        private string? hotkeyProblem;
        private string? autostartProblem;
        private string? blockedProblem;
        private string? locationWarning;
        private SystemEvents? events;
        private TrayIcon? tray;
        private MainWindow? window;
        private MainViewModel? model;
        private bool busy;
        private bool quitting;
        private bool stoppingWorkOnBattery;

        private bool resumePostponed;

        public AppController()
        {
            refreshTimer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => OnTimer(), ui);
        }

        public bool IsOn => engine.IsOn;

        public void Start(bool showWindow)
        {
            activity.Load();
            locationWarning = CheckLocation(exePath);
            if (locationWarning != null)
            {
                activity.Add(ActivityKind.Warning, "Server Mode should be moved to its own folder", locationWarning);
            }

            settings = settingsStore.Load(out string? settingsProblem);
            if (settingsProblem != null)
            {
                activity.Add(ActivityKind.Warning, "Settings were reset", settingsProblem);
            }

            try
            {
                capabilities = PowerCapabilities.Read();
            }
            catch (Win32Exception e)
            {
                activity.Add(ActivityKind.Warning, "Could not read this PC's power capabilities", "Server Mode assumes the PC has no lid.", e.Message);
            }

            power = PowerStatus.Read();
            engine = new ServerModeEngine(new WindowsPowerPlan(), new FileStateStore(AppPaths.State), SystemClock.Instance, capabilities.LidPresent);
            if (engine.Load() == StateLoadStatus.Invalid)
            {
                activity.Add(ActivityKind.Error, "Saved state is damaged",
                    "Server Mode cannot tell what the original power settings were, so it changes nothing until you reset it. " +
                    "After resetting, check Windows power settings.", engine.StateProblem);
            }

            try
            {
                keepAwake = new KeepAwake(KeepAwakeReason);
            }
            catch (Win32Exception e)
            {
                keepAwakeProblem = "Windows refused the keep-awake request (" + e.Message + ").";
            }

            model = new MainViewModel(this);
            tray = new TrayIcon(ShowWindow, Toggle, Quit);
            events = new SystemEvents();
            events.PowerSourceChanged += (_, _) => OnPowerSourceChanged();
            events.ActivePlanChanged += (_, _) => Forget(RunAsync(() => engine.FollowActiveScheme(), notify: false));
            events.Resumed += (_, _) => Forget(RefreshAsync());
            events.ThemeChanged += (_, _) => App.ApplyTheme(WindowsTheme.Current());
            events.HotkeyPressed += (_, _) => ToggleWindow();
            hotkeyProblem = events.SetHotkey(settings.GetHotkey());

            if (engine.StateProblem == null)
            {
                if ((engine.IsOn || engine.PendingRestoreCount > 0) && !machineLock.TryAcquire())
                {
                    resumePostponed = true;
                    blockedProblem = "Another Windows user on this PC has Server Mode on. Yours waits until it is turned off there.";
                    activity.Add(ActivityKind.Warning, "Another Windows user has Server Mode on", blockedProblem);
                }
                else
                {
                    OperationResult resumed = engine.Resume();
                    Record(resumed);
                    if (!resumed.IsOnAfter && resumed.PendingAfter == 0)
                    {
                        machineLock.Release();
                    }
                }
            }

            UpdateKeepAwake(record: false);
            ApplyAutostart();
            CheckBatteryLevel();
            refreshTimer.Start();
            if (showWindow)
            {
                ShowWindow();
            }

            Forget(RefreshAsync());
        }

        public void ShowWindow()
        {
            if (window == null)
            {
                window = new MainWindow();
                window.SetModel(model!);
                window.IsVisibleChanged += (_, _) =>
                {
                    if (window.IsVisible)
                    {
                        Forget(RefreshAsync());
                    }
                };
            }

            window.Corner = settings.Corner;
            window.ShowAndActivate();
        }

        public void ToggleWindow()
        {
            if (window != null && window.IsVisible && window.IsActive)
            {
                window.Hide();
                return;
            }

            ShowWindow();
        }

        public void Execute(InstanceCommand command)
        {
            switch (command)
            {
                case InstanceCommand.Show:
                    ShowWindow();
                    break;
                case InstanceCommand.Toggle:
                    Forget(ToggleAsync(fromHotkey: true));
                    break;
                case InstanceCommand.On:
                    if (!engine.IsOn)
                    {
                        Forget(ToggleAsync(fromHotkey: true));
                    }

                    break;
                case InstanceCommand.Off:
                    if (engine.IsOn)
                    {
                        Forget(ToggleAsync(fromHotkey: true));
                    }

                    break;
            }
        }

        public void OnThemeChanged() => window?.ApplyTitleBar();

        public void Toggle() => Forget(ToggleAsync(fromHotkey: false));

        public void SetWorkOnBattery(bool enabled) => Forget(SetWorkOnBatteryAsync(enabled));

        public void RetryRestore() => Forget(RunAsync(() => engine.RetryRestore(), notify: false));

        public void Reapply() => Forget(RunAsync(() => engine.Reapply(), notify: false));

        public void ResetState()
        {
            if (!ConfirmDialog.Ask(window, "Reset saved state?",
                "Server Mode forgets the damaged file (a copy stays next to it for diagnostics) and starts over. " +
                "Original values in that file cannot be restored automatically; check Windows power settings afterwards.",
                "Reset"))
            {
                return;
            }

            try
            {
                engine.ResetState();
                activity.Add(ActivityKind.Info, "Saved state reset", "The damaged file was kept as state.json.invalid.");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                activity.Add(ActivityKind.Error, "Saved state could not be reset", e.Message);
            }

            Forget(RefreshAsync());
        }

        public void SetStartWithWindows(bool enabled)
        {
            settings.StartWithWindows = enabled;
            SaveSettings();
            ApplyAutostart();
            Forget(RefreshAsync());
        }

        public void SetNotifications(bool enabled)
        {
            settings.Notifications = enabled;
            SaveSettings();
        }

        public void SetWindowCorner(WindowCorner corner)
        {
            settings.Corner = corner;
            SaveSettings();
            if (window != null)
            {
                window.Corner = corner;
                window.PlaceInCorner();
            }
        }

        public string? SetHotkey(HotkeyGesture? gesture)
        {
            string? problem = events!.SetHotkey(gesture);
            if (problem != null)
            {
                events.SetHotkey(settings.GetHotkey());
                return problem;
            }

            settings.Hotkey = gesture?.ToString() ?? string.Empty;
            SaveSettings();
            hotkeyProblem = null;
            Forget(RefreshAsync());
            return null;
        }

        public void OpenStartupAppsSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true });
            }
            catch (Win32Exception e)
            {
                activity.Add(ActivityKind.Warning, "Could not open Startup apps", "Open Settings > Apps > Startup.", e.Message);
            }
        }

        public void CopyDiagnostics()
        {
            try
            {
                Clipboard.SetText(BuildDiagnostics());
                activity.Add(ActivityKind.Info, "Details copied to the clipboard");
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException || e is InvalidOperationException)
            {
                activity.Add(ActivityKind.Warning, "Could not copy to the clipboard", "Another app may be using it. Try again.", e.Message);
            }

            Forget(RefreshAsync());
        }

        public void Quit() => Forget(QuitAsync());

        public async Task QuitAsync()
        {
            if (quitting)
            {
                return;
            }

            if (engine.IsOn && !resumePostponed)
            {
                if (!ConfirmDialog.Ask(window, "Turn off Server Mode and quit?",
                    "Server Mode will restore your power settings, and this PC will sleep and react to the lid as before.",
                    "Turn off and quit"))
                {
                    return;
                }

                quitting = true;
                OperationResult result = await RunAsync(() => engine.TurnOff(), notify: false);
                if ((result.PendingAfter > 0 || result.Problems.Count > 0) && !ConfirmDialog.Ask(window, "Not everything was restored",
                    "Some power settings could not be put back. Cancel to see which and try again. " +
                    "If you quit now, Server Mode tries again when you next sign in.",
                    "Quit anyway"))
                {
                    quitting = false;
                    ShowWindow();
                    return;
                }
            }

            quitting = true;
            Application.Current.Shutdown();
        }

        public void OnSessionEnding()
        {
            quitting = true;
            if (engine.IsOn)
            {
                activity.Add(ActivityKind.Info, "Windows is signing out or shutting down",
                    "Server Mode stays on and continues after you sign in again.");
            }
        }

        public void Dispose()
        {
            refreshTimer.Stop();
            events?.Dispose();
            tray?.Dispose();
            keepAwake?.Dispose();
            machineLock.Dispose();
            if (window != null)
            {
                window.AllowClose = true;
                window.Close();
            }
        }

        private async Task ToggleAsync(bool fromHotkey)
        {
            if (engine.IsOn)
            {
                await RunAsync(() => engine.TurnOff(), notify: fromHotkey);
                return;
            }

            if (!machineLock.TryAcquire())
            {
                blockedProblem = "Another Windows user on this PC has Server Mode on. Turn it off there first.";
                activity.Add(ActivityKind.Warning, "Server Mode was not turned on", blockedProblem);
                Notify("Server Mode was not turned on", blockedProblem, warning: true, force: fromHotkey);
                await RefreshAsync();
                return;
            }

            blockedProblem = null;
            await RunAsync(() => engine.TurnOn(), notify: fromHotkey);
        }

        private async Task SetWorkOnBatteryAsync(bool enabled)
        {
            await Dispatcher.Yield(); // let the switch finish its click before a dialog opens
            if (enabled && !ConfirmDialog.Ask(window, "Keep working without the charger?",
                "This PC will not sleep on battery, even with the lid closed. The battery drains faster and the PC can get hot, " +
                "so do not put it in a bag.\n\n" +
                $"It stops by itself at {BatteryGuard.MinimumPercent}% battery, or when you turn Server Mode off.",
                "Keep working"))
            {
                await RefreshAsync();
                return;
            }

            await RunAsync(() => enabled ? engine.StartWorkOnBattery() : engine.StopWorkOnBattery(), notify: false, evenIfPostponed: !enabled);
            CheckBatteryLevel();
        }

        private void OnTimer()
        {
            power = PowerStatus.Read();
            if (resumePostponed)
            {
                Forget(RunAsync(() => engine.Resume(), notify: false));
            }

            CheckBatteryLevel();
            Forget(RefreshAsync());
        }

        private bool TryEndPostponement()
        {
            if (!resumePostponed || !machineLock.TryAcquire())
            {
                return false;
            }

            resumePostponed = false;
            blockedProblem = null;
            return true;
        }

        private void CheckBatteryLevel()
        {
            if (stoppingWorkOnBattery || !engine.WorkOnBattery ||
                !BatteryGuard.IsTooLow(power.Source == PowerSource.Battery, power.BatteryPercent))
            {
                return;
            }

            stoppingWorkOnBattery = true;
            Forget(StopOnLowBatteryAsync());
        }

        private async Task StopOnLowBatteryAsync()
        {
            try
            {
                string text = $"The battery is at {power.BatteryPercent}%. This PC can sleep now; Server Mode continues when you plug in.";
                activity.Add(ActivityKind.Warning, "Battery low: work on battery stopped", text);
                Notify("Battery low: work on battery stopped", text, warning: true, force: true);
                await RunAsync(() => engine.StopWorkOnBattery(), notify: false, evenIfPostponed: true);
            }
            finally
            {
                stoppingWorkOnBattery = false;
            }
        }

        private async Task<OperationResult> RunAsync(Func<OperationResult> operation, bool notify, bool evenIfPostponed = false)
        {
            bool resumeFirst = TryEndPostponement();
            if (resumePostponed && !evenIfPostponed)
            {
                await RefreshAsync();
                return new OperationResult(OperationKind.Resume) { IsOnAfter = engine.IsOn, PendingAfter = engine.PendingRestoreCount };
            }

            OperationResult result;
            await gate.WaitAsync();
            SetBusy(true);
            try
            {
                result = await Task.Run(() =>
                {
                    if (resumeFirst)
                    {
                        engine.Resume();
                    }

                    return operation();
                });
                Record(result, notify);
                if (result.IsOnAfter || result.PendingAfter > 0)
                {
                    machineLock.TryAcquire();
                }
                else
                {
                    machineLock.Release();
                }

                UpdateKeepAwake(record: false);
                ApplyAutostart();
            }
            finally
            {
                SetBusy(false);
                gate.Release();
            }

            await RefreshAsync();
            return result;
        }

        private void Forget(Task task)
        {
            task.ContinueWith(
                t => ui.BeginInvoke(new Action(() => ReportUnexpected(t.Exception!.GetBaseException()))),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        internal void ReportUnexpected(Exception exception)
        {
            activity.Add(ActivityKind.Error, "Unexpected error",
                "Server Mode kept running. If something looks wrong, quit and start it again: settings are resumed or restored automatically.",
                exception.ToString());
        }

        private void Record(OperationResult result, bool notify = false)
        {
            ActivityEntry? entry = ActivityDescriber.Describe(result, DateTime.UtcNow);
            if (entry == null)
            {
                return;
            }

            activity.Add(entry);
            bool important = entry.Kind == ActivityKind.Warning || entry.Kind == ActivityKind.Error;
            if (notify || (important && window?.IsVisible != true))
            {
                Notify(entry.Title, FirstLines(entry.Details), important, force: notify);
            }
        }

        private void OnPowerSourceChanged()
        {
            PowerSource before = power.Source;
            power = PowerStatus.Read();
            UpdateKeepAwake(record: true);
            if (power.Source == PowerSource.Battery && before != PowerSource.Battery && engine.WorkOnBattery)
            {
                const string Text = "Work on battery is on, so this PC will not sleep. Do not put it in a bag.";
                activity.Add(ActivityKind.Warning, "Unplugged: still working on battery", Text);
                Notify("Unplugged: still working on battery", Text, warning: true, force: true);
            }

            CheckBatteryLevel();
            Forget(RefreshAsync());
        }

        private void UpdateKeepAwake(bool record)
        {
            if (keepAwake == null)
            {
                return;
            }

            bool wanted = engine.IsOn && !resumePostponed && (power.Source != PowerSource.Battery || engine.WorkOnBattery);
            if (wanted == keepAwake.IsSet)
            {
                return;
            }

            try
            {
                keepAwake.Set(wanted);
                keepAwakeProblem = null;
            }
            catch (Win32Exception e)
            {
                keepAwakeProblem = "Windows refused the keep-awake request (" + e.Message + ").";
                activity.Add(ActivityKind.Error, "Keep-awake failed", keepAwakeProblem);
                return;
            }

            if (record && engine.IsOn)
            {
                if (wanted)
                {
                    activity.Add(ActivityKind.Info, "Plugged in: keep-awake resumed");
                }
                else
                {
                    activity.Add(ActivityKind.Warning, "On battery: keep-awake paused",
                        "The PC can sleep on battery as usual. Server Mode continues when you plug in.");
                    Notify("On battery: Server Mode paused", "Plug in to keep this PC awake.", warning: true, force: false);
                }
            }
        }

        private void ApplyAutostart()
        {
            try
            {
                Autostart.Set(settings.StartWithWindows || engine.IsOn || engine.PendingRestoreCount > 0, exePath);
                autostartProblem = null;
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException || e is System.Security.SecurityException || e is InvalidOperationException)
            {
                autostartProblem = "Start with Windows could not be set: " + e.Message;
            }
        }

        private async Task RefreshAsync()
        {
            if (model == null)
            {
                return;
            }

            EngineSnapshot snapshot = await Task.Run(() => engine.GetSnapshot());
            var state = new DisplayState(snapshot, power, capabilities, keepAwake?.IsSet == true, activity.GetRecent(200), settings)
            {
                Busy = busy,
                KeepAwakeProblem = keepAwakeProblem,
                HotkeyProblem = hotkeyProblem,
                AutostartProblem = autostartProblem,
                StartupAppsDisabled = (settings.StartWithWindows || snapshot.IsOn) && SafeStartupDisabled(),
                BlockedProblem = snapshot.IsOn && !resumePostponed ? null : blockedProblem,
                LocationWarning = locationWarning,
                Uptime = TimeSpan.FromMilliseconds(NativeMethods.GetTickCount64()),
                Version = version,
            };
            model.Update(state);
            UpdateTray(snapshot);
            window?.SetIcon(snapshot.WorkOnBattery);
        }

        private void UpdateTray(EngineSnapshot snapshot)
        {
            if (tray == null)
            {
                return;
            }

            bool needsAttention = snapshot.StateProblem != null || snapshot.Pending.Count > 0 || keepAwakeProblem != null;
            if (snapshot.WorkOnBattery)
            {
                tray.Update(TrayState.WorkOnBattery, isOn: true, power.Source == PowerSource.Battery
                    ? "Server Mode: on, working on battery"
                    : "Server Mode: on, will keep working on battery");
            }
            else if (snapshot.IsOn)
            {
                bool paused = power.Source == PowerSource.Battery;
                tray.Update(paused || resumePostponed || needsAttention || snapshot.HasDrift ? TrayState.Attention : TrayState.On, isOn: true,
                    resumePostponed ? "Server Mode: waiting for another Windows user"
                    : paused ? "Server Mode: on, paused on battery" : "Server Mode: on");
            }
            else
            {
                tray.Update(needsAttention ? TrayState.Attention : TrayState.Off, isOn: false,
                    needsAttention ? "Server Mode: off, needs attention" : "Server Mode: off");
            }
        }

        private void SetBusy(bool value)
        {
            busy = value;
            if (model != null && value)
            {
                Forget(RefreshAsync());
            }
        }

        private void Notify(string title, string text, bool warning, bool force)
        {
            if (tray != null && (settings.Notifications || (force && warning)))
            {
                tray.Notify(title, text.Length > 0 ? text : title, warning);
            }
        }

        private void SaveSettings()
        {
            try
            {
                settingsStore.Save(settings);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                activity.Add(ActivityKind.Warning, "Settings could not be saved", "They apply until Server Mode quits.", e.Message);
            }
        }

        private static string? CheckLocation(string exe)
        {
            try
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(exe))!.TrimEnd('\\');
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string[] risky =
                {
                    Path.Combine(profile, "Downloads"),
                    Path.GetTempPath().TrimEnd('\\'),
                };
                foreach (string place in risky)
                {
                    if (place.Length > 0 && string.Equals(folder, place.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        return $"It runs from {folder}, where other files can be dropped next to it. Move ServerMode.exe to a folder of its own, for example %LOCALAPPDATA%\\Programs\\ServerMode, and start it from there.";
                    }
                }

                if (Directory.GetFiles(folder, "*.dll").Length > 0)
                {
                    return $"There are DLL files next to ServerMode.exe in {folder}. Server Mode needs none; move the exe to a folder of its own.";
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }

            return null;
        }

        private static bool SafeStartupDisabled()
        {
            try
            {
                return Autostart.IsDisabledInStartupApps();
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException || e is IOException)
            {
                return false;
            }
        }

        private static string FirstLines(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string[] lines = text!.Split('\n');
            return string.Join("\n", lines, 0, Math.Min(3, lines.Length));
        }

        private string BuildDiagnostics()
        {
            EngineSnapshot snapshot = engine.GetSnapshot();
            var report = new StringBuilder();
            report.AppendLine("Server Mode " + version + " diagnostics, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            report.AppendLine("Windows: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " x64" : string.Empty));
            report.AppendLine("Administrator: " + new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator));
            report.AppendLine($"Lid: {capabilities.LidPresent}, Modern Standby: {capabilities.ModernStandby}, batteries: {capabilities.BatteriesPresent}");
            report.AppendLine($"Power: {power.Source}, battery: {power.BatteryPercent?.ToString(CultureInfo.InvariantCulture) ?? "none"}");
            report.AppendLine($"Server Mode on: {snapshot.IsOn}, since (UTC): {snapshot.OnSinceUtc?.ToString("o", CultureInfo.InvariantCulture) ?? "-"}");
            report.AppendLine($"Work on battery: {snapshot.WorkOnBattery}");
            report.AppendLine($"Keep-awake held: {keepAwake?.IsSet == true}{(keepAwakeProblem != null ? ", problem: " + keepAwakeProblem : string.Empty)}");
            report.AppendLine($"Active plan: {snapshot.ActiveSchemeName} {snapshot.ActiveScheme}");
            foreach (SettingRow row in snapshot.Rows)
            {
                report.AppendLine($"  {row.Setting.Name}: {row.Availability}, current {row.Current?.ToString(CultureInfo.InvariantCulture) ?? "-"}, original {row.Original?.ToString(CultureInfo.InvariantCulture) ?? "-"}{(row.Drifted ? ", changed outside" : string.Empty)}");
            }

            foreach (SettingRow row in snapshot.BatteryRows)
            {
                report.AppendLine($"  {row.Setting.Name} (battery): {row.Availability}, current {row.Current?.ToString(CultureInfo.InvariantCulture) ?? "-"}, original {row.Original?.ToString(CultureInfo.InvariantCulture) ?? "-"}{(row.Drifted ? ", changed outside" : string.Empty)}");
            }

            foreach (PendingRestore pending in snapshot.Pending)
            {
                report.AppendLine($"Pending: {pending.Setting.Name}{(pending.Battery ? " (battery)" : string.Empty)} = {pending.Original} in {pending.SchemeName} {pending.Scheme}");
            }

            if (snapshot.StateProblem != null)
            {
                report.AppendLine("State problem: " + snapshot.StateProblem);
            }

            report.AppendLine($"Start with Windows: {settings.StartWithWindows}, registered: {SafeIsRegistered()}, disabled in Startup apps: {SafeStartupDisabled()}");
            report.AppendLine($"Shortcut: {(settings.Hotkey.Length > 0 ? settings.Hotkey : "off")}{(hotkeyProblem != null ? ", problem: " + hotkeyProblem : string.Empty)}");
            report.AppendLine($"Data folder: {AppPaths.Folder}{(activity.LastFileError != null ? ", activity file error: " + activity.LastFileError : string.Empty)}");
            report.AppendLine();
            report.AppendLine("Recent activity (newest first):");
            foreach (ActivityEntry entry in activity.GetRecent(50))
            {
                report.AppendLine($"[{entry.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}] {entry.Kind}: {entry.Title}");
                if (entry.Details != null)
                {
                    report.AppendLine("    " + entry.Details.Replace("\n", "\n    "));
                }

                if (entry.Technical != null)
                {
                    report.AppendLine("    technical: " + entry.Technical.Replace("\n", "\n    "));
                }
            }

            // People paste this into public bug reports: leave the Windows user name out.
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string text = report.ToString();
            if (profile.Length > 0)
            {
                text = Regex.Replace(text, Regex.Escape(profile), "%USERPROFILE%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }

            return Regex.Replace(text, @"([a-z]:\\Users\\)[^\\\r\n]+", "$1<user>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private bool SafeIsRegistered()
        {
            try
            {
                return Autostart.IsRegistered(exePath);
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException || e is IOException)
            {
                return false;
            }
        }
    }
}
