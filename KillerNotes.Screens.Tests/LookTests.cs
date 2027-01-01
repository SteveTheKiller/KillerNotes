using System.Globalization;
using Avalonia.Media;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Themes, texts and settings, as the app reads them.</summary>
    public sealed class LookTests
    {
        // Every brush the screens ask for.
        private static readonly string[] Needed =
        [
            "BackgroundBrush", "PaneBrush", "SurfaceBrush", "TextFieldBrush", "TextBrush", "MutedTextBrush", "DimTextBrush", "PrimaryBrush", "OnPrimaryBrush",
            "AccentLogo", "RowSelectedBrush", "RowHoverBrush", "SelectionFg", "MenuBackgroundBrush", "MenuBorderBrush", "MenuTextBrush", "CardBorderBrush",
            "InputBorderBrush", "PaneBorderBrush", "WarnBrush", "SelectionAccent",
        ];

        public static TheoryData<string, string> Looks()
        {
            var all = new TheoryData<string, string>();
            foreach (string theme in Palette.Themes)
                foreach (string accent in Palette.HasAccents(theme) ? Palette.Accents : ["Green"]) all.Add(theme, accent);
            return all;
        }

        [Theory]
        [MemberData(nameof(Looks))]
        public void EveryThemeHasWhatTheScreensAskForAndCanBeRead(string theme, string accent)
        {
            var palette = new Palette(theme, accent);
            Assert.Equal(theme, palette.Theme);
            foreach (string name in Needed) Assert.NotNull(palette[name]);
            Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("PaneBrush")) >= 4.5, "text on the note");
            Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("BackgroundBrush")) >= 4.5, "text on the panel");
            Assert.True(Palette.Contrast(palette.Color("OnPrimaryBrush"), palette.FillColor) >= 3, "text on a button");
        }

        [Theory]
        [MemberData(nameof(Looks))]
        public void ATitleOfAnyColorCanBeReadOnTheOpenNote(string theme, string accent)
        {
            var palette = new Palette(theme, accent);
            Color[] grounds = palette["SelectionBg"] is IGradientBrush ramp ? [.. ramp.GradientStops.Select(s => s.Color)] : [palette.Color("SelectionBg")];
            foreach (string color in new[] { "#FFFFFF", "#111111", "#2DB5A0", "#E8483F", "#F0C060", "#D7263D" })
            {
                var title = palette.Readable(Color.Parse(color), "SelectionBg");
                double best = Math.Max(grounds.Min(g => Palette.Contrast(Colors.White, g)), grounds.Min(g => Palette.Contrast(Colors.Black, g)));
                Assert.True(grounds.Min(g => Palette.Contrast(title, g)) >= Math.Min(4.5, best) - 0.01, $"{color} became {title}");
            }
        }

        [Fact]
        public void AColorThatCanBeReadStaysAsItIs() =>
            Assert.Equal(Colors.White, new Palette("TrashPolka", "Red").Readable(Colors.White, "SelectionBg"));

        [Fact]
        public void AnAccentChangesTheThemeItBelongsTo()
        {
            Assert.Equal(Color.Parse("#00ff66"), new Palette("Black", "Green").Color("PrimaryBrush"));
            Assert.Equal(Color.Parse("#BD37FF"), new Palette("Black", "Purple").Color("PrimaryBrush"));
            Assert.Equal(Color.Parse("#f8c99e"), new Palette("Bruised", "Red").Color("PrimaryBrush"));
            Assert.Equal("Black", new Palette("Nonsense", "Green").Theme);
        }

        [Fact]
        public void EveryLanguageFileIsOfferedAndOnlyThose()
        {
            string[] files = [.. typeof(Words).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("Strings/")).Select(n => n[8..^5]).Order()];
            Assert.Equal(files, Words.Languages.Select(l => l.File).Order());
            foreach (var (_, file) in Words.Languages) Assert.NotEqual(file, Words.NameOf(file));
        }

        public static TheoryData<string> Translations() => [.. Words.Languages.Select(l => l.File).Where(f => f != "en-US")];

        private static Dictionary<string, string> PhoneTexts(string language, string folder = "PhoneStrings")
        {
            using var file = typeof(Words).Assembly.GetManifestResourceStream($"{folder}/{language}.xaml");
            Assert.True(file != null, $"{folder}/{language}.xaml is missing");
            return System.Xml.Linq.XDocument.Load(file).Root!.Elements()
                .ToDictionary(e => e.Attribute(System.Xml.Linq.XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))!.Value, e => e.Value);
        }

        [Theory]
        [MemberData(nameof(Translations))]
        public void EveryLanguageHasThePhonesOwnTexts(string language)
        {
            const char shortDash = (char)0x2013, longDash = (char)0x2014;
            var (english, texts) = (PhoneTexts("en-US"), PhoneTexts(language));
            // A language can have a shorter word of its own for one of the desktop's texts, where that doesn't fit a phone.
            var desktop = PhoneTexts("en-US", "Strings");
            foreach (string shorter in texts.Keys.Except(english.Keys)) english[shorter] = desktop[shorter];
            Assert.Equal(english.Keys.Order(), texts.Keys.Order());
            foreach (var (key, text) in texts)
            {
                Assert.False(string.IsNullOrWhiteSpace(text), key);
                Assert.DoesNotContain(shortDash, text);
                Assert.DoesNotContain(longDash, text);
                Assert.True(english[key].Contains("{0}") == text.Contains("{0}"), key + ": " + text);
                Assert.Equal(english[key].Count(c => c == '{'), text.Count(c => c == '{'));
                if (english[key].Contains(' ')) Assert.NotEqual(english[key], text);
            }
        }

        [Fact]
        public void TextsComeInTheLanguageWithoutTheDesktopsShortcuts()
        {
            var english = new Words("EnUS");
            Assert.Equal("Bold", english.Name("TT_Bold"));
            Assert.Equal("Delete \"Plan\"?", english.Of("Dlg_DeleteNoteHead", "Plan"));
            Assert.Equal("Fett", new Words("De").Name("TT_Bold"));
            Assert.Equal("太字", new Words("JaJP").Name("TT_Bold"));
            Assert.True(new Words("Ar").IsRightToLeft);
            Assert.False(english.IsRightToLeft);
        }

        /// <summary>Avalonia puts the last sign of a line on the wrong side of a name that's filled in, so a mark that nobody sees stands before it.</summary>
        [Fact]
        public void TheLastSignOfALineStaysAtItsEnd()
        {
            const string mark = "\u200F";
            var hebrew = new Words("HeIL");
            Assert.EndsWith("{0}" + mark + "?", hebrew["Sync_RemoveHead"], StringComparison.Ordinal);
            Assert.Contains("{0}" + mark + ".\n", hebrew["Sync_CantRead"], StringComparison.Ordinal);   // each line ends on its own
            Assert.DoesNotContain(mark, hebrew["Sync_UpToDate"], StringComparison.Ordinal);   // after a Hebrew letter it's right anyway
            Assert.DoesNotContain(mark, new Words("EnUS")["Sync_RemoveHead"], StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("de-AT", "De")]
        [InlineData("zh-Hant-HK", "ZhTW")]
        [InlineData("zh-Hans-CN", "ZhCN")]
        [InlineData("pt-PT", "PtBR")]
        [InlineData("nn-NO", "NbNO")]
        [InlineData("fi-FI", "EnUS")]
        public void TheAppStartsInThePhonesLanguage(string culture, string language) =>
            Assert.Equal(language, Words.For(CultureInfo.GetCultureInfo(culture)));

        [Fact]
        public void SettingsAreThereAgainNextTimeAndADamagedFileIsNoDisaster()
        {
            string folder = Directory.CreateTempSubdirectory("kn-settings-").FullName;
            try
            {
                string file = Path.Combine(folder, "settings.json");
                var settings = new Settings(file) { ["Theme"] = "Decay" };
                settings.Set("FullScreen", true);
                settings.Set("LockMinutes", 5);
                settings["Theme"] = "Delirium";
                var again = new Settings(file);
                Assert.Equal(("Delirium", true, 5), (again["Theme"], again.Is("FullScreen"), again.Number("LockMinutes", 1)));
                again["Theme"] = null;
                Assert.Null(new Settings(file)["Theme"]);
                File.WriteAllText(file, "{ nonsense");
                Assert.Null(new Settings(file)["FullScreen"]);
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
