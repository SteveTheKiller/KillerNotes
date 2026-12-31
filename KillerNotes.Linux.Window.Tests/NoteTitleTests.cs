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

        // Without room for a title beside the bar, it moves under the bar, and back up when there is room again.
        [Fact]
        public Task WithoutRoomBesideTheFormatBarTheTitleGoesUnderIt() => RealWindow.Run(async real =>
        {
            try
            {
                real.WriteNote("body");
                var box = real.Named<TextBox>("TitleBox");
                real.Click(box);
                real.Press(Key.A, RawInputModifiers.Control);
                real.Type(Long + ". " + Long);
                real.Click(real.Surface);
                await Wide(1200);
                var wide = In(real, box);
                await Wide(900);
                real.Shoot("title-under-bar");
                Rect bar = In(real, real.Named<Control>("FormatBar")), title = In(real, box), trim = In(real, real.Named<TextBlock>("TitleTrim"));
                Assert.True(title.Top >= bar.Bottom && title.Width > 300, $"title {title}, bar {bar}");
                Assert.True(real.Named<TextBlock>("TitleTrim").IsEffectivelyVisible, "A title too long for the whole width isn't trimmed.");
                Assert.True(trim.Top >= title.Top - 1 && trim.Bottom <= title.Bottom + 1, $"trimmed title {trim}, title {title}");
                Assert.True(In(real, real.Editor).Top >= title.Bottom, $"note {In(real, real.Editor)}, title {title}");
                await Wide(1200);
                Assert.Equal(wide, In(real, box));
            }
            finally { real.Window.Width = 1200; }

            async Task Wide(double width)
            {
                real.Window.Width = width;
                for (int i = 0; i < 8; i++) { real.Settle(); await Task.Delay(20); }
            }
        });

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

                // The trimmed title stands on its stroke, in dark letters, and the typed one is light on the page.
                double Ink(bool dark)
                {
                    using var picture = real.Picture();
                    using var pixels = picture.Lock();
                    var at = In(real, box);
                    int y0 = (int)at.Top + 8, y1 = (int)at.Bottom - 8;
                    for (int x = (int)In(real, trim).Left - 1; x < (int)at.Right; x++)
                        for (int y = y0; y < y1; y++)
                            unsafe
                            {
                                byte* p = (byte*)pixels.Address + y * pixels.RowBytes + x * 4;
                                int light = (p[0] + p[1] + p[2]) / 3;
                                if (dark ? light < 70 : light > 140) return x;
                            }
                    return -1;
                }
                double trimmed = Ink(dark: true);
                real.Click(box, new Point(box.Bounds.Width - 4, box.Bounds.Height / 2));
                real.Press(Key.Home);
                Assert.False(trim.IsEffectivelyVisible, "The trimmed title stays over the box being typed in.");
                real.Shoot("title-typing");
                // The title's first letter stays where it was when the box takes over.
                Assert.Equal(trimmed, Ink(dark: false), 1.0);
            }
            finally { real.Window.Width = 1200; }
        });
    }
}
