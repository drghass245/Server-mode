using System;
using System.Globalization;

namespace ServerMode.Core
{
    public static class ValueFormatter
    {
        public static string Format(PowerSettingDefinition setting, uint value) => setting.Kind switch
        {
            ValueKind.LidAction => FormatLidAction(value),
            ValueKind.Timeout => FormatTimeout(value),
            ValueKind.WifiMode => FormatWifiMode(value),
            _ => Unknown(value),
        };

        public static string FormatLidAction(uint value) => value switch
        {
            0 => "Do nothing",
            1 => "Sleep",
            2 => "Hibernate",
            3 => "Shut down",
            _ => Unknown(value),
        };

        public static string FormatWifiMode(uint value) => value switch
        {
            0 => "Max performance",
            1 => "Low saving",
            2 => "Medium saving",
            3 => "Max saving",
            _ => Unknown(value),
        };

        public static string FormatTimeout(uint seconds)
        {
            if (seconds == 0)
            {
                return "Never";
            }

            if (seconds < 60)
            {
                return Number(seconds) + " sec";
            }

            if (seconds % 60 != 0)
            {
                return Number(seconds / 60) + " min " + Number(seconds % 60) + " sec";
            }

            uint minutes = seconds / 60;
            if (minutes < 60)
            {
                return Number(minutes) + " min";
            }

            uint hours = minutes / 60;
            uint restMinutes = minutes % 60;
            string hoursText = Number(hours) + (hours == 1 ? " hour" : " hours");
            return restMinutes == 0 ? hoursText : hoursText + " " + Number(restMinutes) + " min";
        }

        public static string FormatUptime(TimeSpan uptime)
        {
            string minutes = Number((uint)uptime.Minutes) + "m";
            if (uptime.TotalHours < 1)
            {
                return minutes;
            }

            string hours = Number((uint)uptime.Hours) + "h " + minutes;
            return uptime.TotalDays < 1 ? hours : Number((uint)uptime.Days) + "d " + hours;
        }

        private static string Unknown(uint value) => "Unknown (" + Number(value) + ")";

        private static string Number(uint value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
