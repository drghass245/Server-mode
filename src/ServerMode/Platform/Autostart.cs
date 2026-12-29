using System;
using Microsoft.Win32;

namespace ServerMode.Platform
{
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ValueName = "ServerMode";

        public static string CommandFor(string exePath) => "\"" + exePath + "\" --background";

        public static void Set(bool enabled, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true)
                ?? throw new InvalidOperationException("The Run key could not be opened."))
            {
                if (enabled)
                {
                    string command = CommandFor(exePath);
                    if (!string.Equals(key.GetValue(ValueName) as string, command, StringComparison.Ordinal))
                    {
                        key.SetValue(ValueName, command, RegistryValueKind.String);
                    }
                }
                else if (key.GetValue(ValueName) != null)
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                }
            }
        }

        public static bool IsRegistered(string exePath)
        {
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return string.Equals(key?.GetValue(ValueName) as string, CommandFor(exePath), StringComparison.Ordinal);
            }
        }

        public static bool IsDisabledInStartupApps()
        {
            using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(ApprovedKey))
            {
                // The first byte is even when enabled and odd when disabled.
                return key?.GetValue(ValueName) is byte[] data && data.Length > 0 && (data[0] & 1) == 1;
            }
        }
    }
}
