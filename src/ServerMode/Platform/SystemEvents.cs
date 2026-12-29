using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using ServerMode.Core;

namespace ServerMode.Platform
{
    internal sealed class SystemEvents : IDisposable
    {
        private const int HotkeyId = 0x5301;
        private readonly HwndSource source;
        private readonly IntPtr[] notifications = new IntPtr[2];
        private bool hotkeyRegistered;

        public SystemEvents()
        {
            var parameters = new HwndSourceParameters("ServerMode.Events")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0, // never shown; a top-level window also receives broadcast messages
            };
            source = new HwndSource(parameters);
            source.AddHook(WndProc);
            notifications[0] = Register(NativeMethods.GuidAcDcPowerSource);
            notifications[1] = Register(NativeMethods.GuidActivePowerScheme);
        }

        public event EventHandler? PowerSourceChanged;

        public event EventHandler? ActivePlanChanged;

        public event EventHandler? Resumed;

        public event EventHandler? ThemeChanged;

        public event EventHandler? HotkeyPressed;

        public string? SetHotkey(HotkeyGesture? gesture)
        {
            if (hotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(source.Handle, HotkeyId);
                hotkeyRegistered = false;
            }

            if (gesture == null)
            {
                return null;
            }

            if (NativeMethods.RegisterHotKey(source.Handle, HotkeyId, (uint)gesture.Modifiers | NativeMethods.ModNoRepeat, gesture.VirtualKey))
            {
                hotkeyRegistered = true;
                return null;
            }

            int error = Marshal.GetLastWin32Error();
            return error == NativeMethods.ErrorHotkeyAlreadyRegistered
                ? $"{gesture} is already used by another app. Choose another shortcut."
                : $"Windows did not accept {gesture} as a shortcut (error {error}).";
        }

        public void Dispose()
        {
            SetHotkey(null);
            foreach (IntPtr handle in notifications)
            {
                if (handle != IntPtr.Zero)
                {
                    NativeMethods.UnregisterPowerSettingNotification(handle);
                }
            }

            source.RemoveHook(WndProc);
            source.Dispose();
        }

        private IntPtr Register(Guid setting)
        {
            IntPtr handle = NativeMethods.RegisterPowerSettingNotification(source.Handle, ref setting, NativeMethods.DeviceNotifyWindowHandle);
            if (handle == IntPtr.Zero)
            {
                throw new Win32Exception();
            }

            return handle;
        }

        private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (message)
            {
                case NativeMethods.WmPowerBroadcast:
                    int eventType = wParam.ToInt32();
                    if (eventType == NativeMethods.PbtPowerSettingChange && lParam != IntPtr.Zero)
                    {
                        Guid setting = Marshal.PtrToStructure<NativeMethods.PowerBroadcastSetting>(lParam).PowerSetting;
                        if (setting == NativeMethods.GuidAcDcPowerSource)
                        {
                            PowerSourceChanged?.Invoke(this, EventArgs.Empty);
                        }
                        else if (setting == NativeMethods.GuidActivePowerScheme)
                        {
                            ActivePlanChanged?.Invoke(this, EventArgs.Empty);
                        }
                    }
                    else if (eventType == NativeMethods.PbtApmResumeAutomatic)
                    {
                        Resumed?.Invoke(this, EventArgs.Empty);
                    }

                    handled = true;
                    return new IntPtr(1);

                case NativeMethods.WmHotkey:
                    if (wParam.ToInt32() == HotkeyId)
                    {
                        HotkeyPressed?.Invoke(this, EventArgs.Empty);
                        handled = true;
                    }

                    break;

                case NativeMethods.WmSettingChange:
                    if (lParam != IntPtr.Zero && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
                    {
                        ThemeChanged?.Invoke(this, EventArgs.Empty);
                    }

                    break;
            }

            return IntPtr.Zero;
        }
    }
}
