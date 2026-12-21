using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Code in the Markdown preview sits on the code tint (CardBorderBrush), as on Windows, and takes the new
    /// theme's tint when the theme changes while the preview is open.</summary>
    public sealed class PreviewCodeTintTests
    {
        [Fact]
        public Task CodeInThePreviewTakesTheThemesTint() => RealWindow.Run(real =>
        {
            var previous = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(Theme.Dark);
                real.WriteNote("```");
                real.Press(Key.Enter);
                real.Type("x = 1");
                real.Press(Key.Enter);
                real.Type("```");
                real.Settle();
                var mode = typeof(MainWindow).GetNestedType("PreviewMode", BindingFlags.NonPublic)!;
                typeof(MainWindow).GetMethod("SetPreviewMode", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [System.Enum.Parse(mode, "Split"), false]);
                string text = (string)typeof(MainWindow).GetMethod("EditorPlainText", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null)!;
                typeof(MainWindow).GetMethod("RenderPreview", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [text, false]);
                real.Settle();
                var dark = Tint(real);
                Assert.Equal(dark, CodeBackground(real));
                real.Shoot("preview-code-dark");
                AssertBand(real, dark);

                ThemeManager.Apply(Theme.Light);
                real.Settle();
                real.Shoot("preview-code-light");
                Assert.NotEqual(dark, Tint(real));
                Assert.Equal(Tint(real), CodeBackground(real));
                AssertBand(real, Tint(real));
            }
            finally { ThemeManager.Apply(previous); real.Settle(); }
        });

        /// <summary>The code block is drawn on the tint across the preview, as a band of rows, not as the whole pane.</summary>
        private static void AssertBand(RealWindow real, Color tint)
        {
            var viewer = (NoteView)typeof(MainWindow).GetField("_previewViewer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            var at = viewer.TranslatePoint(new Avalonia.Point(), real.Window)!.Value;
            double scale = real.Window.RenderScaling;
            int left = (int)(at.X * scale), top = (int)(at.Y * scale), wide = (int)(viewer.Bounds.Width * scale), tall = (int)(viewer.Bounds.Height * scale);
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            int band = 0;
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            for (int y = top; y < top + tall; y++)
            {
                int tinted = 0;
                for (int x = left; x < left + wide; x++)
                {
                    unsafe
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        (int red, int blue) = bgra ? (p[2], p[0]) : (p[0], p[2]);
                        if (System.Math.Abs(blue - tint.B) <= 2 && System.Math.Abs(p[1] - tint.G) <= 2 && System.Math.Abs(red - tint.R) <= 2) tinted++;
                    }
                }
                if (tinted > wide * 0.6) band++;
            }
            Assert.InRange(band, 8, tall / 2);
        }

        private static Color Tint(RealWindow real) =>
            real.Window.TryFindResource("CardBorderBrush", out var brush) ? ((ISolidColorBrush)brush!).Color : throw new Xunit.Sdk.XunitException("no CardBorderBrush");

        private static Color CodeBackground(RealWindow real)
        {
            var viewer = (NoteView)typeof(MainWindow).GetField("_previewViewer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            var code = viewer.Engine.Note.Descendants().First(n => n["FontFamily"]?.Contains("Consolas") == true && n["Background"] != null);
            return Color.Parse(code["Background"]!);
        }
    }
}
