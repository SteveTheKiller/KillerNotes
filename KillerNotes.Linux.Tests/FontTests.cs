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
        [InlineData("Notes", false, "Lacquer")]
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
    }
}
