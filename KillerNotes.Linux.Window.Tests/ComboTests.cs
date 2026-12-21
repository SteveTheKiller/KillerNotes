using Avalonia;
using Avalonia.Controls;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The app's drop-down boxes (KnCombo in Controls/AppStyles.xaml), in the real window.</summary>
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
            }
            finally { card.IsVisible = false; Services.ThemeManager.Apply(previous); real.Settle(); }
        });
    }
}
