namespace ServerMode.Core
{
    public static class BatteryGuard
    {
        public const int MinimumPercent = 15;

        public static bool IsTooLow(bool onBattery, int? percent) => onBattery && percent <= MinimumPercent;
    }
}
