using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Controls;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The page width buttons in the footer: the picked one lies on a cut piece in the selection's color, and one under the
    /// mouse rises. 98SE has the line under it, as before.</summary>
    public sealed class FooterModeTests
    {
        [Theory]
        [InlineData(Theme.Dark, true)]
        [InlineData(Theme.Light, true)]
        [InlineData(Theme.SE98, false)]
        public Task ThePickedWidthLiesOnACutPiece(Theme theme, bool cut) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            RadioButton full = real.Named<RadioButton>("PageWidthFullRadio"), narrow = real.Named<RadioButton>("PageWidthNarrowRadio");
            CutFace Face(RadioButton button) => Assert.Single(button.GetVisualDescendants().OfType<CutFace>());
            async Task Wait() { for (int i = 0; i < 8; i++) { real.Settle(); await Task.Delay(30); } }
            Color Top(object? brush) => brush switch { ISolidColorBrush flat => flat.Color, IGradientBrush fade => fade.GradientStops[0].Color, _ => default };
            try
            {
                ThemeManager.Apply(theme);
                full.IsChecked = true;
                await Wait();
                Assert.Equal(cut, Face(full).IsCut);
                Assert.Equal(cut ? 24 : 20, full.Bounds.Height);
                Assert.Equal(cut ? 0 : 2, Face(full).BorderThickness.Bottom);
                if (cut) Assert.Equal(Top(full.FindResource("SelectionBg")), Top(Face(full).CutFill));
                else Assert.Equal(Top(full.FindResource("PrimaryBrush")), Top(Face(full).BorderBrush));
                Assert.Null(Face(narrow).CutFill);
                Assert.False(Face(narrow).Lifted);

                real.Window.MouseMove(narrow.TranslatePoint(new Point(narrow.Bounds.Width / 2, narrow.Bounds.Height / 2), real.Window)!.Value);
                await Wait();
                real.Shoot($"footer-modes-{theme}");
                Assert.True(Face(narrow).Lifted);
                Assert.Equal(Top(full.FindResource("ToolHoverFaceBrush")), Top(Face(narrow).CutFill));
            }
            finally
            {
                real.Window.MouseMove(new Point(700, 400));
                ThemeManager.Apply(before);
                await Wait();
            }
        });
    }
}
