using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using ServerMode.Core;
using ServerMode.Platform;

namespace ServerMode.Ui
{
    internal abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                Raise(name);
            }
        }

        protected void Raise([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    internal sealed class RelayCommand : ICommand
    {
        private readonly Action execute;

        public RelayCommand(Action execute)
        {
            this.execute = execute;
        }

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }

    internal enum NoticeKind
    {
        Info,
        Warning,
        Error,
    }

    internal sealed class NoticeViewModel
    {
        public NoticeViewModel(NoticeKind kind, string text, string? actionText = null, Action? action = null)
        {
            Kind = kind;
            Text = text;
            ActionText = actionText;
            Action = action == null ? null : new RelayCommand(action);
        }

        public NoticeKind Kind { get; }

        public string Glyph => Kind == NoticeKind.Info ? Glyphs.Info : Kind == NoticeKind.Warning ? Glyphs.Warning : Glyphs.Error;

        public string Text { get; }

        public string? ActionText { get; }

        public ICommand? Action { get; }

        public bool HasAction => Action != null;
    }

    internal sealed class ChangeRowViewModel
    {
        public ChangeRowViewModel(string glyph, string name, string from, string to, bool changesSomething, bool attention, string? note = null,
            bool fromIsCurrent = false)
        {
            FromIsCurrent = fromIsCurrent;
            Glyph = glyph;
            Name = name;
            From = from;
            To = to;
            ChangesSomething = changesSomething;
            Attention = attention;
            Note = note;
        }

        public string Glyph { get; }

        public string Name { get; }

        public string From { get; }

        public string To { get; }

        public bool ChangesSomething { get; }

        public bool Attention { get; }

        public bool FromIsCurrent { get; }

        public string? Note { get; }

        public bool HasNote => Note != null;
    }

    internal sealed class InfoRowViewModel
    {
        public InfoRowViewModel(string glyph, string name, string value)
        {
            Glyph = glyph;
            Name = name;
            Value = value;
        }

        public string Glyph { get; }

        public string Name { get; }

        public string Value { get; }
    }

    internal sealed class ActivityItemViewModel : Observable
    {
        private bool isExpanded;

        public ActivityItemViewModel(ActivityEntry entry)
        {
            Kind = entry.Kind;
            Title = entry.Title;
            Details = entry.Details;
            Time = MainViewModel.FormatTime(entry.TimeUtc);
            ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        }

        public ActivityKind Kind { get; }

        public string Glyph => Kind switch
        {
            ActivityKind.Success => Glyphs.Check,
            ActivityKind.Warning => Glyphs.Warning,
            ActivityKind.Error => Glyphs.Error,
            _ => Glyphs.Info,
        };

        public string Title { get; }

        public string? Details { get; }

        public bool HasDetails => !string.IsNullOrEmpty(Details);

        public string Time { get; }

        public bool IsExpanded
        {
            get => isExpanded;
            set => Set(ref isExpanded, value);
        }

        public ICommand ToggleCommand { get; }
    }

    internal static class Glyphs
    {
        public const string Info = "\uE946";
        public const string Warning = "\uE7BA";
        public const string Error = "\uEA39";
        public const string Check = "\uE73E";
        public const string Laptop = "\uE7F8";
        public const string Moon = "\uE708";
        public const string Power = "\uE7E8";
        public const string Wifi = "\uE701";
        public const string Plug = "\uE83E";
        public const string Battery = "\uE83F";
        public const string Plan = "\uE9F5";
        public const string Standby = "\uE7F4";
        public const string Clock = "\uE823";
        public const string Shield = "\uE83D";
        public const string Settings = "\uE713";
        public const string Back = "\uE72B";
    }

    internal sealed class MainViewModel : Observable
    {
        private const int MaxActivityShown = 100;
        private readonly IAppActions actions;
        private DisplayState? last;
        private bool isOn;
        private bool busy;
        private string statusTitle = string.Empty;
        private string statusLine = string.Empty;
        private bool statusAlert;
        private bool showBatterySwitch;
        private bool workOnBattery;
        private bool canWorkOnBattery;
        private string batteryLine = string.Empty;
        private string powerLine = string.Empty;
        private string powerGlyph = Glyphs.Plug;
        private string uptime = string.Empty;
        private string changesHeader = string.Empty;
        private string changesNote = string.Empty;
        private bool showSettings;
        private ActivityItemViewModel? lastActivity;
        private WindowCorner corner;
        private bool startWithWindows;
        private bool notifications;
        private string hotkeyText = string.Empty;
        private string? hotkeyProblem;
        private bool isCapturingHotkey;
        private string? startupWarning;
        private string version = string.Empty;

        public MainViewModel(IAppActions actions)
        {
            this.actions = actions;
            ToggleCommand = new RelayCommand(actions.Toggle);
            CopyDetailsCommand = new RelayCommand(actions.CopyDiagnostics);
            QuitCommand = new RelayCommand(actions.Quit);
            OpenSettingsCommand = new RelayCommand(() => ShowSettings = true);
            BackCommand = new RelayCommand(() =>
            {
                IsCapturingHotkey = false;
                ShowSettings = false;
            });
            ChangeHotkeyCommand = new RelayCommand(() =>
            {
                HotkeyProblem = null;
                IsCapturingHotkey = true;
            });
            ClearHotkeyCommand = new RelayCommand(() =>
            {
                IsCapturingHotkey = false;
                HotkeyProblem = actions.SetHotkey(null);
            });
            OpenStartupAppsCommand = new RelayCommand(actions.OpenStartupAppsSettings);
        }

        public bool IsOn
        {
            get => isOn;
            set => Raise();
        }

        public bool IsBusy
        {
            get => busy;
            private set => Set(ref busy, value);
        }

        public string StatusTitle
        {
            get => statusTitle;
            private set => Set(ref statusTitle, value);
        }

        public string StatusLine
        {
            get => statusLine;
            private set => Set(ref statusLine, value);
        }

        public bool StatusAlert
        {
            get => statusAlert;
            private set => Set(ref statusAlert, value);
        }

        public bool ShowBatterySwitch
        {
            get => showBatterySwitch;
            private set => Set(ref showBatterySwitch, value);
        }

        public bool WorkOnBattery
        {
            get => workOnBattery;
            set
            {
                if (value != workOnBattery)
                {
                    actions.SetWorkOnBattery(value);
                }
            }
        }

        public bool CanWorkOnBattery
        {
            get => canWorkOnBattery;
            private set => Set(ref canWorkOnBattery, value);
        }

        public string BatteryLine
        {
            get => batteryLine;
            private set => Set(ref batteryLine, value);
        }

        public string PowerLine
        {
            get => powerLine;
            private set => Set(ref powerLine, value);
        }

        public string PowerGlyph
        {
            get => powerGlyph;
            private set => Set(ref powerGlyph, value);
        }

        public string Uptime
        {
            get => uptime;
            private set => Set(ref uptime, value);
        }

        public ObservableCollection<NoticeViewModel> Notices { get; } = new ObservableCollection<NoticeViewModel>();

        public string ChangesHeader
        {
            get => changesHeader;
            private set => Set(ref changesHeader, value);
        }

        public ObservableCollection<ChangeRowViewModel> Changes { get; } = new ObservableCollection<ChangeRowViewModel>();

        public string ChangesNote
        {
            get => changesNote;
            private set => Set(ref changesNote, value);
        }

        public ObservableCollection<InfoRowViewModel> PcInfo { get; } = new ObservableCollection<InfoRowViewModel>();

        public ObservableCollection<ActivityItemViewModel> Activity { get; } = new ObservableCollection<ActivityItemViewModel>();

        public bool HasActivity => Activity.Count > 0;

        public ActivityItemViewModel? LastActivity
        {
            get => lastActivity;
            private set
            {
                Set(ref lastActivity, value);
                Raise(nameof(HasLastActivity));
            }
        }

        public bool HasLastActivity => lastActivity != null;

        public bool ShowSettings
        {
            get => showSettings;
            set => Set(ref showSettings, value);
        }

        public bool IsCornerLeft
        {
            get => corner == WindowCorner.BottomLeft;
            set
            {
                if (value)
                {
                    SetCorner(WindowCorner.BottomLeft);
                }
            }
        }

        public bool IsCornerRight
        {
            get => corner == WindowCorner.BottomRight;
            set
            {
                if (value)
                {
                    SetCorner(WindowCorner.BottomRight);
                }
            }
        }

        public bool StartWithWindows
        {
            get => startWithWindows;
            set
            {
                if (startWithWindows != value)
                {
                    startWithWindows = value;
                    actions.SetStartWithWindows(value);
                    Raise();
                }
            }
        }

        public string? StartupWarning
        {
            get => startupWarning;
            private set
            {
                Set(ref startupWarning, value);
                Raise(nameof(HasStartupWarning));
            }
        }

        public bool HasStartupWarning => startupWarning != null;

        public bool Notifications
        {
            get => notifications;
            set
            {
                if (notifications != value)
                {
                    notifications = value;
                    actions.SetNotifications(value);
                    Raise();
                }
            }
        }

        public string HotkeyText
        {
            get => hotkeyText;
            private set => Set(ref hotkeyText, value);
        }

        public string? HotkeyProblem
        {
            get => hotkeyProblem;
            set
            {
                Set(ref hotkeyProblem, value);
                Raise(nameof(HasHotkeyProblem));
            }
        }

        public bool HasHotkeyProblem => hotkeyProblem != null;

        public bool IsCapturingHotkey
        {
            get => isCapturingHotkey;
            set
            {
                Set(ref isCapturingHotkey, value);
                Raise(nameof(HotkeyDisplay));
            }
        }

        public string HotkeyDisplay => isCapturingHotkey ? "Press the new shortcut... (Esc to cancel)" : hotkeyText;

        public string Version
        {
            get => version;
            private set => Set(ref version, value);
        }

        public ICommand ToggleCommand { get; }

        public ICommand CopyDetailsCommand { get; }

        public ICommand QuitCommand { get; }

        public ICommand OpenSettingsCommand { get; }

        public ICommand BackCommand { get; }

        public ICommand ChangeHotkeyCommand { get; }

        public ICommand ClearHotkeyCommand { get; }

        public ICommand OpenStartupAppsCommand { get; }

        public static string FormatTime(DateTime utc)
        {
            DateTime local = utc.ToLocalTime();
            return local.Date == DateTime.Now.Date
                ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
                : local.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);
        }

        public void CaptureHotkey(HotkeyModifiers modifiers, uint virtualKey)
        {
            if (!HotkeyGesture.TryCreate(modifiers, virtualKey, out HotkeyGesture? gesture, out string? error))
            {
                HotkeyProblem = error;
                return;
            }

            IsCapturingHotkey = false;
            HotkeyProblem = actions.SetHotkey(gesture);
        }

        public void Update(DisplayState state)
        {
            last = state;
            EngineSnapshot snapshot = state.Snapshot;
            isOn = snapshot.IsOn;
            Raise(nameof(IsOn));
            IsBusy = state.Busy;
            bool onBattery = state.Power.Source == PowerSource.Battery;

            if (snapshot.IsOn)
            {
                StatusTitle = "Server Mode is on";
                string since = snapshot.OnSinceUtc.HasValue ? "Since " + FormatTime(snapshot.OnSinceUtc.Value) + " \u00B7 " : string.Empty;
                StatusLine = since + (state.BlockedProblem != null ? "waiting for another user" : !onBattery ? "lid can be closed" : snapshot.WorkOnBattery ? "working on battery" : "paused on battery");
            }
            else
            {
                StatusTitle = "Server Mode is off";
                StatusLine = "The PC sleeps and reacts to the lid as usual";
            }

            StatusAlert = snapshot.IsOn && snapshot.WorkOnBattery;
            BuildPowerSlot(state, onBattery);
            Uptime = "Up time " + ValueFormatter.FormatUptime(state.Uptime);
            BuildNotices(state);
            BuildChanges(state);
            BuildPcInfo(state);

            startWithWindows = state.Settings.StartWithWindows;
            Raise(nameof(StartWithWindows));
            notifications = state.Settings.Notifications;
            Raise(nameof(Notifications));
            HotkeyGesture? hotkey = state.Settings.GetHotkey();
            HotkeyText = hotkey?.ToString() ?? "Off";
            Raise(nameof(HotkeyDisplay));
            if (state.HotkeyProblem != null)
            {
                HotkeyProblem = state.HotkeyProblem;
            }

            StartupWarning = state.AutostartProblem
                ?? (state.StartupAppsDisabled
                    ? "Windows Startup apps has Server Mode turned off, so it will not start with Windows."
                    : null);
            Version = "Server Mode " + state.Version;
            corner = state.Settings.Corner;
            Raise(nameof(IsCornerLeft));
            Raise(nameof(IsCornerRight));
            RebuildActivity();
        }

        private void BuildPowerSlot(DisplayState state, bool onBattery)
        {
            EngineSnapshot snapshot = state.Snapshot;
            bool tooLow = BatteryGuard.IsTooLow(onBattery, state.Power.BatteryPercent);
            ShowBatterySwitch = snapshot.IsOn && (onBattery || snapshot.WorkOnBattery);
            workOnBattery = snapshot.WorkOnBattery;
            Raise(nameof(WorkOnBattery));
            CanWorkOnBattery = !state.Busy && (snapshot.WorkOnBattery || !tooLow);
            BatteryLine = tooLow ? $"Battery is at {BatteryGuard.MinimumPercent}% or less. Plug in first."
                : !snapshot.WorkOnBattery ? "Off: the PC may sleep without the charger."
                : onBattery ? $"The PC won't sleep. Stops at {BatteryGuard.MinimumPercent}%."
                : "Plugged in. Stays on if you unplug again.";
            PowerLine = DescribePower(state.Power);
            PowerGlyph = onBattery ? Glyphs.Battery : Glyphs.Plug;
        }

        private static string DescribePower(PowerStatus power)
        {
            string battery = power.BatteryPercent.HasValue
                ? ", battery " + power.BatteryPercent.Value.ToString(CultureInfo.InvariantCulture) + "%"
                : string.Empty;
            return power.Source switch
            {
                PowerSource.Ac => "Plugged in" + battery,
                PowerSource.Battery => "On battery" + battery,
                _ => "Power source unknown",
            };
        }

        private void BuildNotices(DisplayState state)
        {
            EngineSnapshot snapshot = state.Snapshot;
            Notices.Clear();
            if (snapshot.StateProblem != null)
            {
                Notices.Add(new NoticeViewModel(NoticeKind.Error,
                    "Server Mode's saved state is damaged, so it cannot know the original values. Reset it to start over; " +
                    "check your power settings afterwards. Details: " + snapshot.StateProblem,
                    "Reset", actions.ResetState));
            }

            if (state.LocationWarning != null)
            {
                Notices.Add(new NoticeViewModel(NoticeKind.Warning, state.LocationWarning));
            }

            if (state.BlockedProblem != null)
            {
                Notices.Add(new NoticeViewModel(NoticeKind.Warning, state.BlockedProblem));
            }

            if (snapshot.IsOn && state.KeepAwakeProblem != null)
            {
                Notices.Add(new NoticeViewModel(NoticeKind.Error, "Keep-awake is not working: " + state.KeepAwakeProblem));
            }

            if (snapshot.Pending.Count > 0)
            {
                string count = snapshot.Pending.Count == 1 ? "1 setting" : snapshot.Pending.Count + " settings";
                Notices.Add(new NoticeViewModel(NoticeKind.Warning,
                    $"{count} couldn't be restored yet ({PendingNames(snapshot)}). Server Mode retries at every start.",
                    "Try again", actions.RetryRestore));
            }

            if (snapshot.HasDrift)
            {
                Notices.Add(new NoticeViewModel(NoticeKind.Info,
                    "A setting was changed outside Server Mode. Turning off still restores your original value.",
                    "Re-apply", actions.Reapply));
            }

            if (snapshot.ReadProblem != null)
            {
                Notices.Add(new NoticeViewModel(NoticeKind.Error, snapshot.ReadProblem));
            }
        }

        private static string PendingNames(EngineSnapshot snapshot)
        {
            var names = new List<string>();
            foreach (PendingRestore pending in snapshot.Pending)
            {
                string name = pending.Setting.Name + (pending.Battery ? " (battery) " : " ") + ValueFormatter.Format(pending.Setting, pending.Original);
                if (!names.Contains(name))
                {
                    names.Add(name);
                }
            }

            return string.Join(", ", names);
        }

        private void BuildChanges(DisplayState state)
        {
            EngineSnapshot snapshot = state.Snapshot;
            Changes.Clear();
            ChangesHeader = snapshot.IsOn ? "Changed while on" : "Turning on changes";
            var skipped = new List<string>();
            foreach (SettingRow row in snapshot.Rows)
            {
                PowerSettingDefinition setting = row.Setting;
                string glyph = GlyphFor(setting.Id);
                if (row.Availability == SettingAvailability.NotApplicable)
                {
                    skipped.Add(setting.Name.ToLowerInvariant() + " (no lid)");
                    continue;
                }

                if (row.Availability == SettingAvailability.NotAvailable)
                {
                    skipped.Add(setting.Name + " (not on this PC)");
                    continue;
                }

                if (row.Availability == SettingAvailability.Unreadable || row.Current == null)
                {
                    Changes.Add(new ChangeRowViewModel(glyph, setting.Name, "Unknown", ValueFormatter.Format(setting, setting.Target), true, true,
                        "Windows did not allow reading this setting."));
                    continue;
                }

                string target = ValueFormatter.Format(setting, setting.Target);
                if (snapshot.IsOn)
                {
                    uint original = row.Original ?? row.Current.Value;
                    string now = ValueFormatter.Format(setting, row.Current.Value);
                    Changes.Add(row.Drifted
                        ? new ChangeRowViewModel(glyph, setting.Name, ValueFormatter.Format(setting, original), now, true, true,
                            "Changed outside Server Mode; Server Mode uses " + target + ".")
                        : new ChangeRowViewModel(glyph, setting.Name, ValueFormatter.Format(setting, original), now, original != row.Current.Value, false));
                }
                else
                {
                    Changes.Add(new ChangeRowViewModel(glyph, setting.Name, ValueFormatter.Format(setting, row.Current.Value), target,
                        row.Current.Value != setting.Target, false, fromIsCurrent: true));
                }
            }

            bool onBattery = state.Power.Source == PowerSource.Battery;
            if (snapshot.IsOn)
            {
                Changes.Add(new ChangeRowViewModel(Glyphs.Power, "Keep-awake", "Off",
                    state.KeepAwakeHeld ? "On" : onBattery ? "Paused on battery" : "Off", true, !state.KeepAwakeHeld));
            }
            else
            {
                Changes.Add(new ChangeRowViewModel(Glyphs.Power, "Keep-awake", "Off", "On while plugged in", true, false, fromIsCurrent: true));
            }

            string note = snapshot.WorkOnBattery
                ? "Battery settings are changed the same way for now."
                : "Plugged-in values only; battery settings stay as they are.";
            if (skipped.Count > 0)
            {
                note += " Skipped: " + string.Join(", ", skipped) + ".";
            }

            ChangesNote = note;
        }

        private void BuildPcInfo(DisplayState state)
        {
            PcInfo.Clear();
            PowerStatus power = state.Power;
            PcInfo.Add(new InfoRowViewModel(power.Source == PowerSource.Battery ? Glyphs.Battery : Glyphs.Plug, "Power", DescribePower(power)));
            PcInfo.Add(new InfoRowViewModel(Glyphs.Standby, "Standby",
                state.Capabilities.ModernStandby ? "Modern Standby" : "Classic sleep"));
            PcInfo.Add(new InfoRowViewModel(Glyphs.Plan, "Power plan", state.Snapshot.ActiveSchemeName ?? "Unknown"));
        }

        private void RebuildActivity()
        {
            Activity.Clear();
            if (last == null)
            {
                return;
            }

            for (int i = 0; i < last.Activity.Count && i < MaxActivityShown; i++)
            {
                Activity.Add(new ActivityItemViewModel(last.Activity[i]));
            }

            LastActivity = Activity.Count > 0 ? new ActivityItemViewModel(last.Activity[0]) : null;
            Raise(nameof(HasActivity));
        }

        private void SetCorner(WindowCorner value)
        {
            if (corner != value)
            {
                corner = value;
                actions.SetWindowCorner(value);
            }

            Raise(nameof(IsCornerLeft));
            Raise(nameof(IsCornerRight));
        }

        private static string GlyphFor(SettingId id) => id switch
        {
            SettingId.LidClose => Glyphs.Laptop,
            SettingId.SleepAfter => Glyphs.Moon,
            SettingId.HibernateAfter => Glyphs.Clock,
            SettingId.WifiPowerSaving => Glyphs.Wifi,
            _ => Glyphs.Info,
        };
    }
}
