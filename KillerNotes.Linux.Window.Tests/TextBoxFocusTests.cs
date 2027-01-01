using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A text box with the keyboard has the accent color around it, as the kit's own text boxes do. 98SE's keeps its sunken edge.</summary>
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
                    int[] before = FromColor(real, accent);
                    box.Focus();
                    real.Settle();
                    RealWindow.Shoot($"focus-{theme}", real.Window);
                    int[] after = FromColor(real, accent);
                    if (theme == Theme.SE98)
                    {
                        Assert.Equal(before, after);   // Windows 98's sunken edge stays as it is
                        continue;
                    }
                    // A cut edge leans, and two rows of pixels can share its color, so it need not be all of the accent.
                    int nearer = after.Zip(before, (now, then) => now < then - 40).Count(yes => yes);
                    Assert.True(nearer > after.Length * 0.8, $"{theme}: {nearer} of {after.Length} pixels of the field's upper edge turn to the accent {accent}.");
                    Assert.True(after.Min() < 120, $"{theme}: nothing of the edge comes nearer to the accent {accent} than {after.Min()}.");
                }
            }
            finally { ThemeManager.Apply(was); real.Editor.Focus(); }
        });

        // For each pixel across, how far the nearest of the field's upper eight rows is from the color.
        private static unsafe int[] FromColor(RealWindow real, Color color)
        {
            var field = real.Named<Control>("TitleNoteSearch");
            var at = field.TranslatePoint(default, real.Window)!.Value;
            using var picture = real.Picture();
            using var pixels = picture.Lock();
            int from = (int)at.X + 30;
            var nearest = new int[(int)(at.X + field.Bounds.Width) - 70 - from];
            for (int i = 0; i < nearest.Length; i++)
            {
                nearest[i] = int.MaxValue;
                for (int y = Math.Max(0, (int)at.Y - 2); y < (int)at.Y + 6; y++)
                {
                    byte* p = (byte*)pixels.Address + y * pixels.RowBytes + (from + i) * 4;
                    // Red is first in the picture of a window.
                    nearest[i] = Math.Min(nearest[i], Math.Abs(p[0] - color.R) + Math.Abs(p[1] - color.G) + Math.Abs(p[2] - color.B));
                }
            }
            return nearest;
        }
    }
}
