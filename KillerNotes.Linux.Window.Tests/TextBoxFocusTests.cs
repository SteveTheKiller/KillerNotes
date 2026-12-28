using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A text box with the keyboard has the accent color around it, as the kit's own text boxes do.</summary>
    public sealed class TextBoxFocusTests
    {
        [Fact]
        public Task TheEdgeTakesTheAccentColor() => RealWindow.Run(async real =>
        {
            var was = ThemeManager.Current;
            try
            {
                foreach (var theme in new[] { Theme.Black, Theme.Light, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    await Task.Delay(400);
                    var box = real.Named<TextBox>("SearchBox");
                    real.Editor.Focus();
                    real.Settle();
                    Color accent = ((ISolidColorBrush)real.Window.FindResource("PrimaryBrush")!).Color;
                    Assert.DoesNotContain(accent, Edges(box));
                    box.Focus();
                    real.Settle();
                    RealWindow.Shoot($"focus-{theme}", real.Window);
                    Assert.Contains(accent, Edges(box));
                }
            }
            finally { ThemeManager.Apply(was); real.Editor.Focus(); }
        });

        private static Color[] Edges(TextBox box) => box.GetVisualAncestors().OfType<Border>().Take(2)
            .Where(b => b.BorderThickness != default).Select(b => b.BorderBrush).OfType<ISolidColorBrush>().Select(b => b.Color).ToArray();
    }
}
