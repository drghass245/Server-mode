using System;
using System.Runtime.InteropServices;

namespace ServerMode.Platform
{
    internal static partial class NativeMethods
    {
        public const int WmPowerBroadcast = 0x0218;
        public const int WmHotkey = 0x0312;
        public const int WmSettingChange = 0x001A;
        public const int PbtApmResumeAutomatic = 0x0012;
        public const int PbtPowerSettingChange = 0x8013;
        public const uint ModNoRepeat = 0x4000;
        public const int DeviceNotifyWindowHandle = 0;
        public const int ErrorHotkeyAlreadyRegistered = 1409;

        public static readonly Guid GuidAcDcPowerSource = new Guid("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548");
        public static readonly Guid GuidActivePowerScheme = new Guid("31f9f286-5084-42fe-b720-2b0264993763");

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr window, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid powerSettingGuid, int flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterPowerSettingNotification(IntPtr handle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        public struct PowerBroadcastSetting
        {
            public Guid PowerSetting;
            public uint DataLength;
        }
    }
}
