using Avalonia;
using Avalonia.Input;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>The lines under misspelled words. Here "teh" is the one word that is wrong.</summary>
    public class SpellingTests
    {
        private static IReadOnlyList<(int, int)> Teh(string text)
        {
            var found = new List<(int, int)>();
            for (int at = text.IndexOf("teh", StringComparison.Ordinal); at >= 0; at = text.IndexOf("teh", at + 3, StringComparison.Ordinal)) found.Add((at, 3));
            return found;
        }

        /// <summary>How much red is drawn from one place in a line to another.</summary>
        private static unsafe int Red(Stage stage, int block, int from, int to)
        {
            using var frame = stage.Draw()!.Lock();
            bool swapped = frame.Format == Avalonia.Platform.PixelFormat.Rgba8888;
            var area = new Rect(stage.InWindow(stage.Surface.CaretRect(new(block, from)).TopLeft), stage.InWindow(stage.Surface.CaretRect(new(block, to)).BottomRight));
            int count = 0;
            for (int y = Math.Max(0, (int)area.Y); y < Math.Min(frame.Size.Height, (int)area.Bottom + 2); y++)
                for (int x = (int)area.X; x < (int)area.Right; x++)
                {
                    uint p = *(uint*)(frame.Address + y * frame.RowBytes + x * 4);
                    int r = (int)(swapped ? p & 0xFF : p >> 16 & 0xFF), b = (int)(swapped ? p >> 16 & 0xFF : p & 0xFF);
                    int g = (int)(p >> 8 & 0xFF);
                    if (r > 225 && Math.Abs(g - b) < 25 && g < 150) count++;   // not the colored edges of smoothed letters
                }
            return count;
        }

        [Fact]
        public Task AMisspelledWordHasARedLineUnderItForAsLongAsTheCheckIsOn() => Stage.Run("<P>the cat</P><P>see <B>teh</B> cat</P>", stage =>
        {
            Assert.Equal(0, Red(stage, 1, 0, 11));
            stage.Surface.Misspelled = Teh;
            Assert.InRange(Red(stage, 1, 4, 7), 10, 200);
            Assert.Equal(0, Red(stage, 1, 0, 3));
            Assert.Equal(0, Red(stage, 1, 8, 11));
            Assert.Equal(0, Red(stage, 0, 0, 7));
            Assert.Equal("<P>the cat</P><P>see <B>teh</B> cat</P>", stage.Note);   // drawn, and not in the note
            stage.Surface.Misspelled = null;
            Assert.Equal(0, Red(stage, 1, 0, 11));
        });

        [Fact]
        public Task AWordIsLeftAloneWhileItIsTyped() => Stage.Run("<P>see </P>", stage =>
        {
            stage.Surface.Misspelled = Teh;
            stage.Editor.MoveTo(new(0, 4));
            stage.Type("teh");
            Assert.Equal(0, Red(stage, 0, 0, 7));
            stage.Type(" ");
            Assert.True(Red(stage, 0, 4, 7) > 10);
            stage.Press(Key.Back);
            Assert.Equal(0, Red(stage, 0, 0, 7));
            stage.Press(Key.Left);   // no longer typing
            Assert.True(Red(stage, 0, 4, 7) > 10);
        });

        [Fact]
        public Task CorrectingAWordTakesItsLineOff() => Stage.Run("<P>teh cat</P><P>teh</P>", stage =>
        {
            stage.Surface.Misspelled = Teh;
            stage.Editor.Select(new(0, 1), new(0, 3));
            stage.Type("he");
            stage.Press(Key.End);
            Assert.Equal("<P>the cat</P><P>teh</P>", stage.Note);
            Assert.Equal(0, Red(stage, 0, 0, 7));
            Assert.True(Red(stage, 1, 0, 3) > 10);
        });
    }
}
