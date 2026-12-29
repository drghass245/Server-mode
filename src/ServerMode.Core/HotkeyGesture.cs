using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ServerMode.Core
{
    [Flags]
    public enum HotkeyModifiers
    {
        None = 0,
        Alt = 1,
        Control = 2,
        Shift = 4,
        Windows = 8,
    }

    public sealed class HotkeyGesture : IEquatable<HotkeyGesture>
    {
        public const string DefaultText = "Ctrl+Alt+Shift+S";

        private static readonly Dictionary<string, uint> KeysByName = BuildKeyTable();

        private HotkeyGesture(HotkeyModifiers modifiers, uint virtualKey, string keyName)
        {
            Modifiers = modifiers;
            VirtualKey = virtualKey;
            KeyName = keyName;
        }

        public static HotkeyGesture Default { get; } = Parse(DefaultText);

        public HotkeyModifiers Modifiers { get; }

        public uint VirtualKey { get; }

        public string KeyName { get; }

        public static HotkeyGesture Parse(string text)
        {
            if (!TryParse(text, out HotkeyGesture? gesture, out string? error))
            {
                throw new FormatException(error);
            }

            return gesture!;
        }

        public static bool TryParse(string? text, out HotkeyGesture? gesture, out string? error)
        {
            gesture = null;
            if (text == null || text.Trim().Length == 0)
            {
                error = "The shortcut is empty.";
                return false;
            }

            HotkeyModifiers modifiers = HotkeyModifiers.None;
            string? keyName = null;
            uint virtualKey = 0;
            foreach (string rawPart in text.Split('+'))
            {
                string part = rawPart.Trim();
                HotkeyModifiers modifier = ParseModifier(part);
                if (modifier != HotkeyModifiers.None)
                {
                    if ((modifiers & modifier) != 0)
                    {
                        error = $"'{part}' appears twice.";
                        return false;
                    }

                    if (keyName != null)
                    {
                        error = "Modifier keys must come before the main key.";
                        return false;
                    }

                    modifiers |= modifier;
                    continue;
                }

                if (keyName != null)
                {
                    error = "A shortcut has only one main key.";
                    return false;
                }

                if (!KeysByName.TryGetValue(part.ToUpperInvariant(), out virtualKey))
                {
                    error = part.Length == 0 ? "A key is missing." : $"'{part}' is not a supported key.";
                    return false;
                }

                keyName = CanonicalKeyName(part.ToUpperInvariant());
            }

            if (keyName == null)
            {
                error = "Add a main key, for example S.";
                return false;
            }

            return TryCreate(modifiers, virtualKey, out gesture, out error);
        }

        public static bool TryCreate(HotkeyModifiers modifiers, uint virtualKey, out HotkeyGesture? gesture, out string? error)
        {
            gesture = null;
            string? keyName = null;
            foreach (KeyValuePair<string, uint> pair in KeysByName)
            {
                if (pair.Value == virtualKey)
                {
                    keyName = CanonicalKeyName(pair.Key);
                    break;
                }
            }

            if (keyName == null)
            {
                error = "This key cannot be used in a shortcut. Use a letter, digit or function key.";
                return false;
            }

            bool isRareKey = virtualKey >= 0x7C && virtualKey <= 0x87; // F13-F24 are not on normal keyboards
            const HotkeyModifiers Strong = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Windows;
            if (!isRareKey && (modifiers & Strong) == 0)
            {
                error = "Add Ctrl, Alt or Win, so the shortcut does not block normal typing.";
                return false;
            }

            error = null;
            gesture = new HotkeyGesture(modifiers, virtualKey, keyName);
            return true;
        }

        public override string ToString()
        {
            var text = new StringBuilder();
            if ((Modifiers & HotkeyModifiers.Control) != 0)
            {
                text.Append("Ctrl+");
            }

            if ((Modifiers & HotkeyModifiers.Alt) != 0)
            {
                text.Append("Alt+");
            }

            if ((Modifiers & HotkeyModifiers.Shift) != 0)
            {
                text.Append("Shift+");
            }

            if ((Modifiers & HotkeyModifiers.Windows) != 0)
            {
                text.Append("Win+");
            }

            return text.Append(KeyName).ToString();
        }

        public bool Equals(HotkeyGesture? other) =>
            other != null && other.Modifiers == Modifiers && other.VirtualKey == VirtualKey;

        public override bool Equals(object? obj) => Equals(obj as HotkeyGesture);

        public override int GetHashCode() => ((int)Modifiers * 397) ^ (int)VirtualKey;

        private static HotkeyModifiers ParseModifier(string part)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    return HotkeyModifiers.Control;
                case "ALT":
                    return HotkeyModifiers.Alt;
                case "SHIFT":
                    return HotkeyModifiers.Shift;
                case "WIN":
                case "WINDOWS":
                    return HotkeyModifiers.Windows;
                default:
                    return HotkeyModifiers.None;
            }
        }

        private static string CanonicalKeyName(string upperName)
        {
            switch (upperName)
            {
                case "PAGEUP": return "PageUp";
                case "PAGEDOWN": return "PageDown";
                case "INSERT": return "Insert";
                case "DELETE": return "Delete";
                case "HOME": return "Home";
                case "END": return "End";
                case "PAUSE": return "Pause";
                case "SPACE": return "Space";
                default: return upperName;
            }
        }

        private static Dictionary<string, uint> BuildKeyTable()
        {
            var keys = new Dictionary<string, uint>(StringComparer.Ordinal);
            for (char letter = 'A'; letter <= 'Z'; letter++)
            {
                keys.Add(letter.ToString(), letter);
            }

            for (char digit = '0'; digit <= '9'; digit++)
            {
                keys.Add(digit.ToString(), digit);
            }

            for (uint number = 1; number <= 24; number++)
            {
                keys.Add("F" + number.ToString(CultureInfo.InvariantCulture), 0x6F + number);
            }

            keys.Add("SPACE", 0x20);
            keys.Add("PAGEUP", 0x21);
            keys.Add("PAGEDOWN", 0x22);
            keys.Add("END", 0x23);
            keys.Add("HOME", 0x24);
            keys.Add("INSERT", 0x2D);
            keys.Add("DELETE", 0x2E);
            keys.Add("PAUSE", 0x13);
            return keys;
        }
    }
}
