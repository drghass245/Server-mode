using System;
using System.Collections.Generic;
using ServerMode.Core;
using ServerMode.Platform;

namespace ServerMode.Ui
{
    internal sealed class DisplayState
    {
        public DisplayState(
            EngineSnapshot snapshot, PowerStatus power, PowerCapabilities capabilities, bool keepAwakeHeld,
            IReadOnlyList<ActivityEntry> activity, AppSettings settings)
        {
            Snapshot = snapshot;
            Power = power;
            Capabilities = capabilities;
            KeepAwakeHeld = keepAwakeHeld;
            Activity = activity;
            Settings = settings;
        }

        public EngineSnapshot Snapshot { get; }

        public PowerStatus Power { get; }

        public PowerCapabilities Capabilities { get; }

        public bool KeepAwakeHeld { get; }

        public IReadOnlyList<ActivityEntry> Activity { get; }

        public AppSettings Settings { get; }

        public bool Busy { get; set; }

        public string? KeepAwakeProblem { get; set; }

        public string? HotkeyProblem { get; set; }

        public bool StartupAppsDisabled { get; set; }

        public string? AutostartProblem { get; set; }

        public string? BlockedProblem { get; set; }

        public string? LocationWarning { get; set; }

        public TimeSpan Uptime { get; set; }

        public string Version { get; set; } = string.Empty;
    }

    internal interface IAppActions
    {
        void Toggle();

        void SetWorkOnBattery(bool enabled);

        void RetryRestore();

        void Reapply();

        void ResetState();

        void SetStartWithWindows(bool enabled);

        void SetNotifications(bool enabled);

        void SetWindowCorner(WindowCorner corner);

        string? SetHotkey(HotkeyGesture? gesture);

        void OpenStartupAppsSettings();

        void CopyDiagnostics();

        void Quit();
    }
}
