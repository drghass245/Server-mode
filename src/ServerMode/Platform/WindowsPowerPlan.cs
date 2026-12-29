using System;
using System.Runtime.InteropServices;
using System.Text;
using ServerMode.Core;

namespace ServerMode.Platform
{
    internal sealed class WindowsPowerPlan : IPowerPlan
    {
        public Guid GetActiveScheme()
        {
            uint error = NativeMethods.PowerGetActiveScheme(IntPtr.Zero, out IntPtr pointer);
            Check(error, "PowerGetActiveScheme");
            try
            {
                return Marshal.PtrToStructure<Guid>(pointer);
            }
            finally
            {
                NativeMethods.LocalFree(pointer);
            }
        }

        public void SetActiveScheme(Guid scheme) =>
            Check(NativeMethods.PowerSetActiveScheme(IntPtr.Zero, ref scheme), "PowerSetActiveScheme");

        public bool SchemeExists(Guid scheme)
        {
            uint size = 0;
            uint error = NativeMethods.PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, null, ref size);
            if (error == NativeMethods.ErrorSuccess || error == NativeMethods.ErrorMoreData)
            {
                return true;
            }

            if (IsNotFound(error))
            {
                return false;
            }

            throw Fail(error, "PowerReadFriendlyName");
        }

        public string GetSchemeName(Guid scheme)
        {
            uint size = 0;
            uint error = NativeMethods.PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, null, ref size);
            if (error != NativeMethods.ErrorSuccess && error != NativeMethods.ErrorMoreData)
            {
                throw Fail(error, "PowerReadFriendlyName");
            }

            if (size == 0 || size > 64 * 1024)
            {
                return string.Empty;
            }

            var buffer = new byte[size];
            Check(NativeMethods.PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, buffer, ref size), "PowerReadFriendlyName");
            return Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(size, (uint)buffer.Length)).TrimEnd('\0').Trim();
        }

        public uint? ReadAcValue(Guid scheme, PowerSettingDefinition setting)
        {
            Guid subgroup = setting.Subgroup;
            Guid id = setting.Setting;
            uint error = NativeMethods.PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref id, out uint value);
            if (error == NativeMethods.ErrorSuccess)
            {
                return value;
            }

            if (IsNotFound(error) && SchemeExists(scheme))
            {
                return null;
            }

            throw Fail(error, "PowerReadACValueIndex");
        }

        public void WriteAcValue(Guid scheme, PowerSettingDefinition setting, uint value)
        {
            Guid subgroup = setting.Subgroup;
            Guid id = setting.Setting;
            Check(NativeMethods.PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref id, value), "PowerWriteACValueIndex");
        }

        public uint? ReadDcValue(Guid scheme, PowerSettingDefinition setting)
        {
            Guid subgroup = setting.Subgroup;
            Guid id = setting.Setting;
            uint error = NativeMethods.PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref id, out uint value);
            if (error == NativeMethods.ErrorSuccess)
            {
                return value;
            }

            if (IsNotFound(error) && SchemeExists(scheme))
            {
                return null;
            }

            throw Fail(error, "PowerReadDCValueIndex");
        }

        public void WriteDcValue(Guid scheme, PowerSettingDefinition setting, uint value)
        {
            Guid subgroup = setting.Subgroup;
            Guid id = setting.Setting;
            Check(NativeMethods.PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref id, value), "PowerWriteDCValueIndex");
        }

        internal static bool IsNotFound(uint error) =>
            error == NativeMethods.ErrorFileNotFound || error == NativeMethods.ErrorPathNotFound || error == NativeMethods.ErrorNotFound;

        internal static void Check(uint error, string operation)
        {
            if (error != NativeMethods.ErrorSuccess)
            {
                throw Fail(error, operation);
            }
        }

        private static PowerPlanException Fail(uint error, string operation)
        {
            PowerErrorKind kind = error == NativeMethods.ErrorAccessDenied ? PowerErrorKind.AccessDenied
                : IsNotFound(error) ? PowerErrorKind.NotFound
                : PowerErrorKind.Other;
            return new PowerPlanException(operation, kind, unchecked((int)error));
        }
    }
}
