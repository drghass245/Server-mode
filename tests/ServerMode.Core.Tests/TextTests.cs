using System;
using System.IO;
using System.Linq;
using ServerMode.Core;
using Xunit;

namespace ServerMode.Core.Tests
{
    public class CatalogAndFormatterTests
    {
        [Theory]
        [InlineData(0u, "Never")]
        [InlineData(45u, "45 sec")]
        [InlineData(60u, "1 min")]
        [InlineData(90u, "1 min 30 sec")]
        [InlineData(1800u, "30 min")]
        [InlineData(3600u, "1 hour")]
        [InlineData(5400u, "1 hour 30 min")]
        [InlineData(10800u, "3 hours")]
        public void Timeouts_ReadLikeWindows(uint seconds, string expected) =>
            Assert.Equal(expected, ValueFormatter.Format(PowerSettingCatalog.SleepAfter, seconds));
    }

    public class HotkeyTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Ctrl+Alt")]
        [InlineData("Ctrl+Ctrl+S")]
        [InlineData("Ctrl+S+D")]
        [InlineData("S+Ctrl")]
        [InlineData("Ctrl+Banana")]
        [InlineData("Ctrl++")]
        [InlineData("S")]
        [InlineData("Shift+S")]
        [InlineData("F5")]
        public void Parse_RejectsUnusableShortcuts(string? text)
        {
            Assert.False(HotkeyGesture.TryParse(text, out HotkeyGesture? gesture, out string? error));
            Assert.Null(gesture);
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
    }

    public class ActivityTests
    {
    }
}
