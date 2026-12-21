using Avalonia.Media;
using KillerFamily.Compat;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>A pixel read off an X11 screen becomes the color the user clicked, whatever the screen's depth.</summary>
    public sealed class ScreenPixelTests
    {
        [Fact]
        public void ATrueColorPixelIsItsOwnBytes() =>
            Assert.Equal(Color.FromRgb(0x33, 0x66, 0x99), ScreenColor.FromPixel(0x336699, 0xff0000, 0x00ff00, 0x0000ff));

        [Fact]
        public void ASixteenBitPixelIsSpreadToFullBytes()
        {
            Assert.Equal(Colors.White, ScreenColor.FromPixel(0xffff, 0xf800, 0x07e0, 0x001f));
            // Red 16 of 31, green 32 of 63 and blue 16 of 31, each scaled to 255 and rounded.
            Assert.Equal(Color.FromRgb(132, 130, 132), ScreenColor.FromPixel(0x8410, 0xf800, 0x07e0, 0x001f));
        }

        [Fact]
        public void AnIndexedScreenGivesNoColorRatherThanBlack() => Assert.Null(ScreenColor.FromPixel(5, 0, 0, 0));

        [Fact]
        public void ATenBitPixelKeepsItsTopBits() =>
            Assert.Equal(Color.FromRgb(255, 0, 128), ScreenColor.FromPixel((0x3ffUL << 20) | 0x201, 0x3ff00000, 0x000ffc00, 0x000003ff));
    }
}
