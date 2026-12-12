using System;
using System.Text.RegularExpressions;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    public static class AppInfoTests
    {
        [Test]
        public static void VersionUsesTwoDecimalFormat()
        {
            Assert.False(string.IsNullOrWhiteSpace(AppInfo.Version), "version");
            Assert.True(
                Regex.IsMatch(AppInfo.Version, @"^\d+\.\d{2}$"),
                "version format, was <" + AppInfo.Version + ">");
        }
    }
}
