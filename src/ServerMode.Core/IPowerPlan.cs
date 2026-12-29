using System;

namespace ServerMode.Core
{
    public interface IPowerPlan
    {
        Guid GetActiveScheme();

        void SetActiveScheme(Guid scheme);

        bool SchemeExists(Guid scheme);

        string GetSchemeName(Guid scheme);

        uint? ReadAcValue(Guid scheme, PowerSettingDefinition setting);

        void WriteAcValue(Guid scheme, PowerSettingDefinition setting, uint value);

        uint? ReadDcValue(Guid scheme, PowerSettingDefinition setting);

        void WriteDcValue(Guid scheme, PowerSettingDefinition setting, uint value);
    }

    public enum PowerErrorKind
    {
        Other,

        AccessDenied,

        NotFound,
    }

    public sealed class PowerPlanException : Exception
    {
        public PowerPlanException(string operation, PowerErrorKind kind, int nativeError)
            : base($"{operation} failed with Windows error {nativeError}.")
        {
            Operation = operation;
            Kind = kind;
            NativeError = nativeError;
        }

        public string Operation { get; }

        public PowerErrorKind Kind { get; }

        public int NativeError { get; }

        public string Explanation => Kind switch
        {
            PowerErrorKind.AccessDenied => "Windows denied access; a group policy or administrator may manage this setting.",
            PowerErrorKind.NotFound => "Windows no longer has this setting or power plan.",
            _ => $"Windows reported error {NativeError}.",
        };
    }

    public interface IClock
    {
        DateTime UtcNow { get; }
    }

    public sealed class SystemClock : IClock
    {
        public static readonly SystemClock Instance = new SystemClock();

        private SystemClock()
        {
        }

        public DateTime UtcNow => DateTime.UtcNow;
    }
}
