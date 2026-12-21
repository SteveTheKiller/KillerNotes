using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The desktop's own pointers, read from its cursor theme's Xcursor files, as Windows hands out its pen.</summary>
    public sealed class CursorThemeTests
    {
        // An Xcursor file: "Xcur", header size, version, entries; each entry's type, nominal size and place; then each
        // image's header (36, type, nominal size, version, width, height, hot x, hot y, delay) and its ARGB words.
        private static byte[] Xcursor(params (int Nominal, int Side, int HotX, int HotY, uint Argb)[] images)
        {
            var file = new List<byte>();
            void Word(uint value) => file.AddRange(BitConverter.GetBytes(value));
            Word(0x72756358); Word(16); Word(0x10000); Word((uint)images.Length);
            int at = 16 + 12 * images.Length;
            foreach (var image in images)
            {
                Word(0xfffd0002); Word((uint)image.Nominal); Word((uint)at);
                at += 36 + 4 * image.Side * image.Side;
            }
            foreach (var image in images)
            {
                Word(36); Word(0xfffd0002); Word((uint)image.Nominal); Word(1);
                Word((uint)image.Side); Word((uint)image.Side); Word((uint)image.HotX); Word((uint)image.HotY); Word(0);
                for (int i = 0; i < image.Side * image.Side; i++) Word(image.Argb);
            }
            return [.. file];
        }

        [Fact]
        public void TheImageNearestTheSizeIsTakenWithItsHotSpot()
        {
            var image = CursorTheme.Read(Xcursor((24, 24, 1, 22, 0xFF102030), (48, 48, 2, 44, 0xFF405060)), 40)!.Value;
            Assert.Equal((48, 48, 2, 44), (image.Width, image.Height, image.HotX, image.HotY));
            Assert.Equal(new byte[] { 0x60, 0x50, 0x40, 0xFF }, image.Bgra[..4]);   // blue, green, red, alpha
        }

        // As on Windows (CursorTooltipPlacement.cs): a tooltip starts 4 px below what the cursor draws, so a large one
        // doesn't cover it.
        [Fact]
        public void ATooltipStartsBelowWhatTheArrowDraws()
        {
            var bgra = new byte[10 * 10 * 4];
            for (int y = 2; y <= 7; y++) bgra[(y * 10 + 3) * 4 + 3] = 255;   // drawn from row 2 to row 7
            Assert.Equal(7 - 2 + 1 + 4, CursorTheme.Below((10, 10, 3, 2, bgra), 1));
            Assert.Equal((7 - 2 + 1) / 2.0 + 4, CursorTheme.Below((10, 10, 3, 2, bgra), 2));   // at 200% in screen units
        }

        [Fact]
        public void TheCursorSizeIsTheDesktops()
        {
            Assert.Equal(48, CursorTheme.Size("48", null, null));
            Assert.Equal(32, CursorTheme.Size(null, "[Mouse]\ncursorSize=32\n", "[Settings]\ngtk-cursor-theme-size=40\n"));
            Assert.Equal(40, CursorTheme.Size(null, null, "[Settings]\ngtk-cursor-theme-size=40\n"));
            Assert.Equal(24, CursorTheme.Size(null, null, null));
        }

        [Fact]
        public void AFileThatIsNoCursorGivesNone() => Assert.Null(CursorTheme.Read([1, 2, 3, 4, 5, 6], 24));

        [Fact]
        public void TheThemesFileIsFoundThroughWhatItInherits()
        {
            string root = Path.Combine(Path.GetTempPath(), "kn-cursor-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Mine"));
                File.WriteAllLines(Path.Combine(root, "Mine", "index.theme"), ["[Icon Theme]", "Inherits=Base"]);
                Directory.CreateDirectory(Path.Combine(root, "Base", "cursors"));
                File.WriteAllBytes(Path.Combine(root, "Base", "cursors", "pencil"), Xcursor((24, 24, 0, 23, 0xFF000000)));
                Assert.Equal(Path.Combine(root, "Base", "cursors", "pencil"), CursorTheme.Find("pencil", "Mine", [root]));
                Assert.Null(CursorTheme.Find("nothing-like-it", "Mine", [root]));
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
