using System.IO;
using System.Runtime.Serialization;

namespace ServerMode.Core
{
    public enum WindowCorner
    {
        BottomLeft = 0,
        BottomRight = 1,
    }

    [DataContract(Name = "settings", Namespace = "")]
    public sealed class AppSettings
    {
        public const int CurrentVersion = 1;

        private AppSettings()
        {
        }

        [DataMember(Name = "version", Order = 0)]
        public int Version { get; private set; }

        [DataMember(Name = "startWithWindows", Order = 1)]
        public bool StartWithWindows { get; set; }

        [DataMember(Name = "hotkey", Order = 2)]
        public string Hotkey { get; set; } = string.Empty;

        [DataMember(Name = "notifications", Order = 3)]
        public bool Notifications { get; set; }

        [DataMember(Name = "windowCorner", Order = 4)]
        public WindowCorner Corner { get; set; }

        public static AppSettings CreateDefault() => new AppSettings
        {
            Version = CurrentVersion,
            StartWithWindows = true,
            Hotkey = HotkeyGesture.DefaultText,
            Notifications = true,
        };

        public HotkeyGesture? GetHotkey() =>
            HotkeyGesture.TryParse(Hotkey, out HotkeyGesture? gesture, out _) ? gesture : null;
    }

    public sealed class SettingsStore
    {
        private const long MaxFileBytes = 64 * 1024;

        public SettingsStore(string path)
        {
            FilePath = path;
        }

        public string FilePath { get; }

        public AppSettings Load(out string? problem)
        {
            problem = null;
            if (!File.Exists(FilePath))
            {
                return AppSettings.CreateDefault();
            }

            AppSettings settings;
            try
            {
                settings = JsonFile.Deserialize<AppSettings>(JsonFile.ReadLimited(FilePath, MaxFileBytes));
            }
            catch (InvalidDataException e)
            {
                problem = "Settings were reset to defaults because the settings file is damaged. " + e.Message;
                return AppSettings.CreateDefault();
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
                problem = "Settings could not be read, defaults are used. " + e.Message;
                return AppSettings.CreateDefault();
            }

            if (settings.Version != AppSettings.CurrentVersion)
            {
                problem = "Settings were reset to defaults because they are from another version.";
                return AppSettings.CreateDefault();
            }

            settings.Hotkey = settings.Hotkey ?? string.Empty;
            if (settings.Corner != WindowCorner.BottomLeft && settings.Corner != WindowCorner.BottomRight)
            {
                settings.Corner = WindowCorner.BottomLeft;
            }

            if (settings.Hotkey.Length > 0 && settings.GetHotkey() == null)
            {
                problem = $"The saved shortcut '{Truncate(settings.Hotkey)}' is not valid; the default is used.";
                settings.Hotkey = HotkeyGesture.DefaultText;
            }

            return settings;
        }

        public void Save(AppSettings settings) => JsonFile.WriteAtomic(FilePath, JsonFile.Serialize(settings));

        private static string Truncate(string text) => text.Length <= 40 ? text : text.Substring(0, 40) + "...";
    }
}
