using System;
using System.Globalization;
using System.IO;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    // Hindi and Indonesian join the family's languages (KillerUI 27970f5). Both read left to right;
    // what they need is a strings file, a menu row, a flag and a first-run match.
    public sealed class HindiIndonesianTests
    {
        [Theory]
        [InlineData("hi-IN", "HiIN", "hi")]
        [InlineData("id-ID", "IdID", "id")]
        public void EachLanguageHasItsFileCultureMenuRowAndWindowsMatch(string code, string name, string windows)
        {
            var locale = (Locale)Enum.Parse(typeof(Locale), name);
            Assert.Equal(code, LocaleManager.FileFor(locale));
            Assert.Equal(code, LocaleManager.CultureFor(locale).Name);
            Assert.Equal(locale, LocaleManager.LocaleForCulture(new CultureInfo(windows)));
            Assert.True(File.Exists(Path.Combine(Root(), "Strings", code + ".xaml")), $"Strings/{code}.xaml is missing.");
            Assert.Contains($"Services.Locale.{name},", File.ReadAllText(Path.Combine(Root(), "Shell", "Localization.cs")));
            Assert.Contains($"case Locale.{name}:", File.ReadAllText(Path.Combine(Root(), "Controls", "LanguageFlags.cs")));
        }

        [Fact]
        public void TheAppShipsTwentyEightLanguages()
            => Assert.Equal(28, Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml").Length);

        private static string Root()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "KillerNotes.csproj"))) return directory.FullName;
            throw new InvalidOperationException("Cannot locate application sources.");
        }
    }
}
