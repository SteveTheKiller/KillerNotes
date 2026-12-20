using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>The note's title beside the floating format bar, in the real window.</summary>
    public sealed class NoteTitleTests
    {
        private const string Long = "A title far too long to fit beside the format bar in a window this narrow";

        private static Rect In(RealWindow real, Visual c) => new(c.TranslatePoint(new Point(), real.Window)!.Value, c.Bounds.Size);

        // A title the box can't hold ends in an ellipsis before the format bar, as tab titles do, and shows whole while it is typed in.
        [Fact]
        public Task ALongTitleEndsInAnEllipsisBeforeTheFormatBar() => RealWindow.Run(async real =>
        {
            try
            {
                real.WriteNote("body");
                var box = real.Named<TextBox>("TitleBox");
                real.Click(box);
                real.Press(Key.A, RawInputModifiers.Control);
                real.Type(Long);
                Assert.False(real.Named<TextBlock>("TitleTrim").IsEffectivelyVisible);
                real.Click(real.Surface);
                real.Window.Width = 1080;
                for (int i = 0; i < 5; i++) { real.Settle(); await Task.Delay(20); }
                real.Shoot("title-trimmed");

                var trim = real.Named<TextBlock>("TitleTrim");
                Assert.True(trim.IsEffectivelyVisible, "No trimmed title shows.");
                Assert.Equal(Long, trim.Text);
                Assert.True(trim.TextLayout.TextLines[0].HasCollapsed, "The title is cut without an ellipsis.");
                var bar = In(real, real.Named<Control>("FormatBar"));
                Assert.True(In(real, trim).Right <= bar.Left, $"The title runs to {In(real, trim).Right}, the bar starts at {bar.Left}.");

                double Ink()
                {
                    using var picture = real.Picture();
                    using var pixels = picture.Lock();
                    var at = In(real, box);
                    int y0 = (int)at.Top, y1 = (int)at.Bottom;
                    for (int x = (int)at.Left; x < (int)at.Right; x++)
                        for (int y = y0; y < y1; y++)
                            unsafe
                            {
                                byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                                if ((p[0] + p[1] + p[2]) / 3 > 140) return x;
                            }
                    return -1;
                }
                double trimmed = Ink();
                real.Click(box, new Point(box.Bounds.Width - 4, box.Bounds.Height / 2));
                real.Press(Key.Home);
                Assert.False(trim.IsEffectivelyVisible, "The trimmed title stays over the box being typed in.");
                real.Shoot("title-typing");
                // The title's first letter stays where it was when the box takes over.
                Assert.Equal(trimmed, Ink(), 1.0);
            }
            finally { real.Window.Width = 1200; }
        });
    }
}
