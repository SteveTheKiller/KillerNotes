using System.Threading.Tasks;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>
    /// 98SE shows a selection as Windows 98 did, and as the Windows port does (Shell/EditorSelectionText.cs): a solid
    /// block of TextSelectionBrush with the letters in TextSelectionTextBrush. Every other theme keeps the see-through
    /// accent wash over the text in its own colors.
    /// </summary>
    public sealed class SelectionColorTests
    {
        [Fact]
        public Task NinetyEightSelectsInASolidBlockWithWhiteLetters() => RealWindow.Run(real =>
        {
            var previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.SE98);
                real.WriteNote("Selected words in a row");
                real.Press(Key.A, RawInputModifiers.Control);
                real.Shoot("selection-98se");
                var band = Brush(real, "TextSelectionBrush");
                var (block, letters, dark) = Count(real, band);
                Assert.True(block > 0.5, $"the selection is a solid block of TextSelectionBrush ({block:P0} of it)");
                Assert.True(letters > 20, $"the selected letters are drawn in TextSelectionTextBrush ({letters} pixels)");
                Assert.True(dark == 0, $"no letter is left in the text color under the block ({dark} pixels)");
            }
            finally { ThemeManager.Apply(previous); real.Settle(); }
        });

        [Fact]
        public Task OtherThemesKeepTheWashAndTheirLetters() => RealWindow.Run(real =>
        {
            var previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.Light);
                real.WriteNote("Selected words in a row");
                real.Press(Key.A, RawInputModifiers.Control);
                real.Shoot("selection-light");
                var (block, _, dark) = Count(real, Brush(real, "TextSelectionBrush"));
                Assert.True(block < 0.1, $"no solid block ({block:P0})");
                Assert.True(dark > 20, $"the letters keep their own dark color ({dark} pixels)");
            }
            finally { ThemeManager.Apply(previous); real.Settle(); }
        });

        private static Color Brush(RealWindow real, string key) =>
            KillerFamily.Compat.WpfExtensions.TryFindResource(Application.Current!, key) is ISolidColorBrush solid ? solid.Color : throw new Xunit.Sdk.XunitException("no " + key);

        /// <summary>Over the first line's selection: the share of pixels in the band color, the white ones, and the dark ones.</summary>
        private static (double Block, int Letters, int Dark) Count(RealWindow real, Color band)
        {
            var surface = real.Surface;
            var start = surface.CaretRect(new NotePosition(0, 0));
            var end = surface.CaretRect(new NotePosition(0, "Selected words in a row".Length));
            var at = surface.TranslatePoint(new Point(start.X + 2, start.Y + 1), real.Window)!.Value;
            double scale = real.Window.RenderScaling;
            int left = (int)(at.X * scale), top = (int)(at.Y * scale);
            int wide = (int)((end.X - start.X - 4) * scale), tall = (int)((start.Height - 2) * scale);
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            int inBand = 0, white = 0, dark = 0;
            for (int y = top; y < top + tall; y++)
                for (int x = left; x < left + wide; x++)
                    unsafe
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        (int red, int green, int blue) = bgra ? (p[2], p[1], p[0]) : (p[0], p[1], p[2]);
                        if (System.Math.Abs(red - band.R) <= 3 && System.Math.Abs(green - band.G) <= 3 && System.Math.Abs(blue - band.B) <= 3) inBand++;
                        if (red > 230 && green > 230 && blue > 230) white++;
                        if (red < 40 && green < 40 && blue < 40) dark++;
                    }
            return ((double)inBand / (wide * tall), white, dark);
        }
    }
}
