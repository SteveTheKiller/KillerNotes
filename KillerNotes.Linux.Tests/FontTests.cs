using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    public sealed class DrawingApp : Application
    {
        static DrawingApp()
        {
            if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);   // as the app does when it starts
        }

        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<DrawingApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>The fonts letters are really drawn in.</summary>
    [Collection("Headless")]
    public sealed class FontTests
    {
        [Theory]
        [InlineData("Notes", false, "Killer Sans UI")]
        [InlineData("\u0417\u0430\u043C\u0435\u0442\u043A\u0438", false, "Killer Sans UI")]   // Russian
        [InlineData("\u039F\u03BC\u03AC\u03B4\u03B1", false, "Killer Sans UI")]   // Greek
        [InlineData("Notes", true, "Killer Sans")]   // 98SE
        [InlineData("\u0417\u0430\u043C\u0435\u0442\u043A\u0438", true, "Killer Sans")]
        public async Task AGroupsNameIsDrawnInTheAppsOwnFonts(string name, bool flat, string font)
        {
            using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingApp));
            await session.Dispatch(() =>
            {
                using var text = new TextLayout(name, new Typeface(AppTheme.HeaderFont(flat)), 20, Brushes.Black);
                var fonts = text.TextLines.SelectMany(l => l.TextRuns).OfType<ShapedTextRun>().Select(r => r.GlyphRun.GlyphTypeface.FamilyName).Distinct();
                Assert.Equal(font, string.Join(", ", fonts));
            }, CancellationToken.None);
        }

        /// <summary>Not every Linux has Liberation Mono. In a font that isn't there, code came out in the app's own proportional one.</summary>
        [Theory]
        [InlineData("DejaVu Sans Mono", "DejaVu Sans Mono", "Noto Sans Mono")]
        [InlineData("Liberation Mono", "DejaVu Sans Mono", "Liberation Mono")]
        [InlineData("Ubuntu Sans Mono", "Ubuntu Sans", "Ubuntu Sans Mono")]
        public void CodeIsDrawnInAFixedWidthFontThatIsInstalled(string wanted, params string[] installed)
        {
            var faces = Startup.Fonts(installed).FontFamilyMappings!;
            Assert.Equal((wanted, wanted), (faces["Consolas"].Name, faces["Courier New"].Name));
        }

        /// <summary>The system also picks an installed font for letters the app's own lack, and a stand-in under its name would leave them blank.</summary>
        [Fact]
        public void AWindowsFontThatIsInstalledKeepsItsName()
        {
            var none = Startup.Fonts([]).FontFamilyMappings!;
            Assert.Contains("Segoe UI", none);
            Assert.Contains("Courier New", none);
            var some = Startup.Fonts(["segoe ui", "Courier New", "Segoe MDL2 Assets"]).FontFamilyMappings!;
            Assert.DoesNotContain("Segoe UI", some);
            Assert.DoesNotContain("Courier New", some);
            Assert.Contains("Consolas", some);
            Assert.Contains("Segoe MDL2 Assets", some);   // the app draws its icons itself, whatever is installed
        }
    }
}
