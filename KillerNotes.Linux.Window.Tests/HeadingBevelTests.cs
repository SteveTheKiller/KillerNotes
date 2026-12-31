using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using KillerFamily.Theming;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>Lettering is raised with the family bevel, as on Windows (Controls/Bevel.cs): its lower-right edges are a
    /// shade darker than its own color. Letters on a marker stroke stay flat, and the app's name is on one.</summary>
    public sealed class HeadingBevelTests
    {
        [Fact]
        public Task AnAccentedHeadingIsRaisedToo() => RealWindow.Run(_ =>
        {
            var heading = new TextBlock { Text = "Heading" };
            HeadingAccent.SetEnabled(heading, true);
            Assert.True(Bevel.GetEnabled(heading), "HeadingAccent raises the heading with the bevel, as on Windows");
            HeadingAccent.SetEnabled(heading, false);
            Assert.False(Bevel.GetEnabled(heading));
        });

        [Fact]
        public Task TheAppsNameLiesFlatOnItsStroke() => RealWindow.Run(async real =>
        {
            await Rest(real);
            // The lettering is the top of the wordmark's stack; the copies under it are its shadow and emboss.
            var name = real.Named<Control>("NotesTitleBar").GetVisualDescendants().OfType<TextBlock>().Last(t => t.IsEffectivelyVisible
                && t.Inlines?.OfType<Run>().Select(r => r.Text).SequenceEqual(["Killer", "Notes"]) == true);
            Assert.True(Bevel.GetEnabled(name), "the title wordmark carries the bevel, for a theme without strokes");
            Assert.Empty(name.GetVisualChildren());   // the rims are a child of the text
        });

        [Fact]
        public Task RaisedLetteringHasItsShadeOnTheLettersOnly() => RealWindow.Run(async real =>
        {
            var ink = Color.FromRgb(0, 200, 120);
            var shaded = Color.FromRgb((byte)(ink.R * 0.78), (byte)(ink.G * 0.78), (byte)(ink.B * 0.78));
            var heading = new TextBlock { Text = "Heading", FontSize = 30, Foreground = new SolidColorBrush(ink) };
            var card = new Border
            {
                Background = Brushes.Black, Padding = new Thickness(0, 0, 0, 12), ZIndex = 1000, Child = heading,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(40, 60, 0, 0),
            };
            var root = real.Named<Panel>("RootGrid");
            root.Children.Add(card);
            try
            {
                Bevel.SetEnabled(heading, true);
                await Rest(real);
                real.Shoot("bevel-heading");
                double scale = real.Window.RenderScaling;
                var at = heading.TranslatePoint(default, real.Window)!.Value;
                var letters = new Rect(at, heading.Bounds.Size) * scale;
                using var raised = real.Picture();
                Assert.True(Shaded(raised, letters) >= 20, "the heading's shaded edge shows");
                // Nothing of it under the letters, where a misplaced rim once drew a second copy.
                Assert.Equal(0, Shaded(raised, new Rect(letters.Left, letters.Bottom, letters.Width, 8 * scale)));

                Bevel.SetEnabled(heading, false);
                await Rest(real);
                Assert.Empty(heading.GetVisualChildren());
                using var plain = real.Picture();
                Assert.True(Shaded(plain, letters) < Shaded(raised, letters) / 2, "the shade is the bevel's");
            }
            finally { root.Children.Remove(card); real.Settle(); }

            int Shaded(WriteableBitmap picture, Rect where)
            {
                using var pixels = picture.Lock();
                bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
                var row = new byte[pixels.RowBytes];
                int found = 0;
                for (int y = (int)where.Top; y < (int)where.Bottom; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(pixels.Address + y * pixels.RowBytes, row, 0, row.Length);
                    for (int x = (int)where.Left; x < (int)where.Right; x++)
                    {
                        (int r, int g, int b) = (row[x * 4 + (bgra ? 2 : 0)], row[x * 4 + 1], row[x * 4 + (bgra ? 0 : 2)]);
                        if (Math.Abs(r - shaded.R) <= 6 && Math.Abs(g - shaded.G) <= 6 && Math.Abs(b - shaded.B) <= 6) found++;
                    }
                }
                return found;
            }
        });

        private static async Task Rest(RealWindow real) { for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(40); } }
    }
}
