using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The app's drop-down boxes (KnCombo in Controls/AppStyles.xaml, the kit's DarkComboBox), in the real window.</summary>
    public sealed class ComboTests
    {
        // A box takes the theme's control corners: square in 98SE, as Windows 98's were, round in the others.
        [Theory]
        [InlineData(Services.Theme.SE98, true)]
        [InlineData(Services.Theme.Dark, false)]
        public Task ADropDownHasTheThemesCorners(Services.Theme theme, bool square) => RealWindow.Run(async real =>
        {
            var previous = Services.ThemeManager.Current;
            // The Fonts card shown as it stands: opening it through the app fills its lists from the system's fonts,
            // which the later tests in this window would then share.
            var card = real.Named<Control>("FontsOverlay");
            try
            {
                Services.ThemeManager.Apply(theme);
                card.IsVisible = true;
                card.Opacity = 1;
                for (int i = 0; i < 8; i++) { real.Settle(); await Task.Delay(40); }
                var combo = real.Named<ComboBox>("FontHeaderCombo");
                Assert.True(combo.IsEffectivelyVisible);
                var at = combo.TranslatePoint(new Point(), real.Window)!.Value;
                real.Shoot($"combo-{theme}");
                using var picture = real.Picture();
                using var pixels = picture.Lock();
                int Gray(int x, int y)
                {
                    unsafe
                    {
                        byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                        return (p[0] + p[1] + p[2]) / 3;
                    }
                }
                // The corner pixel against the edge a few pixels along it: the same in a square box, not in a round one.
                int x0 = (int)Math.Round(at.X), y0 = (int)Math.Round(at.Y);
                int corner = Gray(x0, y0), edge = Gray(x0 + 6, y0);
                Assert.True(square == Math.Abs(corner - edge) <= 8, $"{theme}: the box's corner is {corner}, its top edge {edge}.");
                if (theme != Services.Theme.SE98) return;
                // Windows 98's field: sunken two pixels deep, gray over black, white inside with the grain on it, and at its
                // right end a raised gray button.
                Assert.Equal((0x80, 0), (Gray(x0 + 20, y0), Gray(x0 + 20, y0 + 1)));
                int right = x0 + (int)Math.Round(combo.Bounds.Width), foot = y0 + (int)Math.Round(combo.Bounds.Height);
                Assert.InRange(Gray(right - 40, y0 + 5), 235, 255);
                Assert.Equal((255, 0), (Gray(right - 10, y0 + 2), Gray(right - 10, foot - 3)));
                // Its arrow: four rows of 7, 5, 3 and 1 black pixels.
                var rows = Enumerable.Range(y0 + 4, foot - y0 - 8)
                    .Select(y => Enumerable.Range(right - 16, 12).Count(x => Gray(x, y) < 16)).Where(n => n > 0);
                Assert.Equal(new[] { 7, 5, 3, 1 }, rows);
            }
            finally { card.IsVisible = false; Services.ThemeManager.Apply(previous); real.Settle(); }
        });

        // A drop-down nobody gave a style has the same arrow in 98SE, and its old chevron in the other themes.
        [Theory]
        [InlineData(Services.Theme.SE98, true)]
        [InlineData(Services.Theme.Dark, false)]
        public Task ADropDownWithoutAStyleHasTheThemesArrow(Services.Theme theme, bool classic) => RealWindow.Run(async real =>
        {
            var previous = Services.ThemeManager.Current;
            var combo = new ComboBox { Width = 120, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            var window = new Avalonia.Controls.Window { Width = 160, Height = 60, Content = combo };
            try
            {
                Services.ThemeManager.Apply(theme);
                window.Show();
                for (int i = 0; i < 5; i++) { real.Settle(); await Task.Delay(40); }
                RealWindow.Shoot($"combo-plain-{theme}", window);
                using var picture = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)!;
                using var pixels = picture.Lock();
                var at = combo.TranslatePoint(new Point(), window)!.Value;
                int right = (int)Math.Round(at.X + combo.Bounds.Width), top = (int)Math.Round(at.Y), foot = (int)Math.Round(at.Y + combo.Bounds.Height);
                bool Black(int x, int y)
                {
                    unsafe { byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4; return p[0] + p[1] + p[2] < 48; }
                }
                var rows = Enumerable.Range(top + 5, foot - top - 10).Select(y => Enumerable.Range(right - 16, 12).Count(x => Black(x, y))).Where(n => n > 0);
                if (classic) Assert.Equal(new[] { 7, 5, 3, 1 }, rows);
                else Assert.Contains(combo.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "\uE70D" && t.IsEffectivelyVisible);
            }
            finally { window.Close(); Services.ThemeManager.Apply(previous); real.Settle(); }
        });
    }
}
