using System;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace ServerMode.Platform
{
    internal enum AppTheme
    {
        Light,
        Dark,
        HighContrast,
    }

    internal static class WindowsTheme
    {
        private const int DwmUseImmersiveDarkMode = 20;
        private const int DwmUseImmersiveDarkModeBefore20H1 = 19;

        public static AppTheme Current()
        {
            if (SystemParameters.HighContrast)
            {
                return AppTheme.HighContrast;
            }

            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                return key?.GetValue("AppsUseLightTheme") is int light && light == 0 ? AppTheme.Dark : AppTheme.Light;
            }
        }

        public static void ApplyTitleBar(Window window, bool dark)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            int value = dark ? 1 : 0;
            if (NativeMethods.DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
            {
                NativeMethods.DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeBefore20H1, ref value, sizeof(int));
            }
        }
    }
}
