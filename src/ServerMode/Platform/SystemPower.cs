using System;
using System.ComponentModel;

namespace ServerMode.Platform
{
    internal sealed class PowerCapabilities
    {
        // Byte offsets in SYSTEM_POWER_CAPABILITIES (winnt.h): 15 BOOLEANs, then ProcessorMin/MaxThrottle,
        // FastSystemS4, Hiberboot, WakeAlarmPresent, AoAc, ... SystemBatteriesPresent.
        private const int Size = 76;
        private const int LidPresentOffset = 2;
        private const int AoAcOffset = 20;
        private const int BatteriesPresentOffset = 30;

        internal PowerCapabilities(bool lidPresent, bool modernStandby, bool batteriesPresent)
        {
            LidPresent = lidPresent;
            ModernStandby = modernStandby;
            BatteriesPresent = batteriesPresent;
        }

        public bool LidPresent { get; }

        public bool ModernStandby { get; }

        public bool BatteriesPresent { get; }

        public static PowerCapabilities Read()
        {
            var buffer = new byte[Size];
            if (!NativeMethods.GetPwrCapabilities(buffer))
            {
                throw new Win32Exception();
            }

            return new PowerCapabilities(
                buffer[LidPresentOffset] != 0, buffer[AoAcOffset] != 0, buffer[BatteriesPresentOffset] != 0);
        }
    }

    internal enum PowerSource
    {
        Unknown,
        Ac,
        Battery,
    }

    internal sealed class PowerStatus
    {
        internal PowerStatus(PowerSource source, int? batteryPercent)
        {
            Source = source;
            BatteryPercent = batteryPercent;
        }

        public PowerSource Source { get; }

        public int? BatteryPercent { get; }

        public static PowerStatus Read()
        {
            if (!NativeMethods.GetSystemPowerStatus(out NativeMethods.SystemPowerStatus status))
            {
                return new PowerStatus(PowerSource.Unknown, null);
            }

            PowerSource source = status.ACLineStatus switch
            {
                0 => PowerSource.Battery,
                1 => PowerSource.Ac,
                _ => PowerSource.Unknown,
            };
            bool noBattery = (status.BatteryFlag & 128) != 0 || status.BatteryFlag == 255;
            int? percent = noBattery || status.BatteryLifePercent > 100 ? (int?)null : status.BatteryLifePercent;
            return new PowerStatus(source, percent);
        }
    }

    internal sealed class KeepAwake : IDisposable
    {
        private static readonly IntPtr InvalidHandle = new IntPtr(-1);
        private readonly object sync = new object();
        private IntPtr handle;
        private bool isSet;

        public KeepAwake(string reason)
        {
            var context = new NativeMethods.ReasonContext
            {
                Version = NativeMethods.PowerRequestContextVersion,
                Flags = NativeMethods.PowerRequestContextSimpleString,
                SimpleReasonString = reason,
            };
            handle = NativeMethods.PowerCreateRequest(ref context);
            if (handle == IntPtr.Zero || handle == InvalidHandle)
            {
                handle = IntPtr.Zero;
                throw new Win32Exception();
            }
        }

        public bool IsSet
        {
            get
            {
                lock (sync)
                {
                    return isSet;
                }
            }
        }

        public void Set(bool keepAwake)
        {
            lock (sync)
            {
                if (handle == IntPtr.Zero)
                {
                    throw new ObjectDisposedException(nameof(KeepAwake));
                }

                if (keepAwake == isSet)
                {
                    return;
                }

                bool ok = keepAwake
                    ? NativeMethods.PowerSetRequest(handle, NativeMethods.PowerRequestType.SystemRequired)
                    : NativeMethods.PowerClearRequest(handle, NativeMethods.PowerRequestType.SystemRequired);
                if (!ok)
                {
                    throw new Win32Exception();
                }

                isSet = keepAwake;
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (handle == IntPtr.Zero)
                {
                    return;
                }

                if (isSet)
                {
                    NativeMethods.PowerClearRequest(handle, NativeMethods.PowerRequestType.SystemRequired);
                    isSet = false;
                }

                NativeMethods.CloseHandle(handle);
                handle = IntPtr.Zero;
            }
        }
    }
}
