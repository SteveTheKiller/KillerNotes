using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The title wordmark is raised with the family bevel, as on Windows (Controls/Bevel.cs): its lower-right
    /// edges are a shade darker than its own color, its upper-left edges a shade lighter.</summary>
    public sealed class HeadingBevelTests
    {
        [Fact]
        public Task AnAccentedHeadingIsRaisedToo() => RealWindow.Run(_ =>
        {
            var heading = new TextBlock { Text = "Heading" };
            KillerFamily.Theming.HeadingAccent.SetEnabled(heading, true);
            Assert.True(KillerFamily.Theming.Bevel.GetEnabled(heading), "HeadingAccent raises the heading with the bevel, as on Windows");
            KillerFamily.Theming.HeadingAccent.SetEnabled(heading, false);
            Assert.False(KillerFamily.Theming.Bevel.GetEnabled(heading));
        });

        [Fact]
        public Task TheWordmarkIsRaised() => RealWindow.Run(async real =>
        {
            for (int i = 0; i < 6; i++) { real.Settle(); await Task.Delay(40); }
            var bar = real.Named<Control>("NotesTitleBar");
            // The lettering is the top of the wordmark's stack; the copies under it are its shadow and emboss.
            var wordmark = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(bar).OfType<TextBlock>().Last(t => t.IsEffectivelyVisible
                && t.Inlines?.OfType<Run>().Select(r => r.Text).SequenceEqual(["Killer", "Notes"]) == true);
            Assert.True(KillerFamily.Theming.Bevel.GetEnabled(wordmark), "the title wordmark carries the bevel");
            var accent = ((ISolidColorBrush)wordmark.Inlines!.OfType<Run>().First(r => r.Text == "Notes").Foreground!).Color;
            var shaded = Color.FromRgb((byte)(accent.R * 0.78), (byte)(accent.G * 0.78), (byte)(accent.B * 0.78));
            var at = wordmark.TranslatePoint(default, real.Window)!.Value;
            double scale = real.Window.RenderScaling;
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            bool bgra = pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            int found = 0;
            for (int y = (int)(at.Y * scale); y < (int)((at.Y + wordmark.Bounds.Height) * scale); y++)
                for (int x = (int)(at.X * scale); x < (int)((at.X + wordmark.Bounds.Width) * scale); x++)
                    unsafe
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        (int r, int b) = bgra ? (p[2], p[0]) : (p[0], p[2]);
                        if (System.Math.Abs(r - shaded.R) <= 6 && System.Math.Abs(p[1] - shaded.G) <= 6 && System.Math.Abs(b - shaded.B) <= 6) found++;
                    }
            real.Shoot("bevel-wordmark");
            Assert.True(found >= 20, $"the wordmark's shaded edge shows ({found} pixels of {shaded})");
            // And only on the letters: nothing of it under the wordmark, where a misplaced rim once drew a second copy.
            int below = 0;
            int under = (int)((at.Y + wordmark.Bounds.Height) * scale);
            for (int y = under; y < under + (int)(8 * scale); y++)
                for (int x = (int)(at.X * scale); x < (int)((at.X + wordmark.Bounds.Width) * scale); x++)
                    unsafe
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        (int r, int b) = bgra ? (p[2], p[0]) : (p[0], p[2]);
                        if (System.Math.Abs(r - shaded.R) <= 6 && System.Math.Abs(p[1] - shaded.G) <= 6 && System.Math.Abs(b - shaded.B) <= 6) below++;
                    }
            Assert.True(below == 0, $"nothing of the bevel shows under the wordmark ({below} pixels)");

            // The control: switched off, the bevel's rims go and the letters' pixels change, so what was counted above is
            // the bevel drawing. (The shaded color alone can't be the control: the shadow under the accent letters
            // blends to it at their edges too.)
            KillerFamily.Theming.Bevel.SetEnabled(wordmark, false);
            try
            {
                for (int i = 0; i < 3; i++) { real.Settle(); await Task.Delay(40); }
                Assert.Empty(Avalonia.VisualTree.VisualExtensions.GetVisualChildren(wordmark));
                using var plain = real.Picture();
                using var plainPixels = plain.Lock();
                int changed = 0;
                for (int y = (int)(at.Y * scale); y < (int)((at.Y + wordmark.Bounds.Height) * scale); y++)
                    for (int x = (int)(at.X * scale); x < (int)((at.X + wordmark.Bounds.Width) * scale); x++)
                        unsafe
                        {
                            byte* p = (byte*)plainPixels.Address + y * plainPixels.RowBytes + x * 4;
                            byte* q = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                            if (System.Math.Abs(p[0] - q[0]) + System.Math.Abs(p[1] - q[1]) + System.Math.Abs(p[2] - q[2]) > 30) changed++;
                        }
                Assert.True(changed >= 20, $"switching the bevel off changes the letters ({changed} pixels)");
            }
            finally { KillerFamily.Theming.Bevel.SetEnabled(wordmark, true); real.Settle(); }
        });
    }
}
