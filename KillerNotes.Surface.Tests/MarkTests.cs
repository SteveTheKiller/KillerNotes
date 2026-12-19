using Avalonia;
using Avalonia.Media;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Rules in each style, and the marks on what a search found.</summary>
    public class MarkTests
    {
        private static unsafe int Count(Stage stage, Rect part, Func<uint, bool> wanted)
        {
            using var frame = stage.Draw()!.Lock();
            // As 0xRRGGBB, whichever way round the frame has its colors.
            bool swapped = frame.Format == Avalonia.Platform.PixelFormat.Rgba8888;
            uint Color(uint p) => swapped ? (p & 0xFF) << 16 | (p & 0xFF00) | (p >> 16 & 0xFF) : p & 0xFFFFFF;
            int count = 0;
            for (int y = Math.Max(0, (int)part.Y); y < (int)part.Bottom; y++)
            {
                var row = new ReadOnlySpan<uint>((void*)(frame.Address + y * frame.RowBytes), frame.Size.Width);
                for (int x = Math.Max(0, (int)part.X); x < (int)part.Right; x++) if (wanted(Color(row[x]))) count++;
            }
            return count;
        }

        [Fact]
        public Task ANoteOnlyForReadingHasNoCaret() => Stage.Run("<P></P><P>two</P>", stage =>
        {
            stage.Surface.Focus();
            stage.Editor.MoveTo(new(0, 0));
            var caret = stage.Surface.CaretRect(new(0, 0));
            Assert.True(Count(stage, caret, p => p != 0xFFFFFF) > 0);
            stage.Surface.IsReadOnly = true;
            stage.Surface.InvalidateVisual();
            Assert.Equal(0, Count(stage, caret, p => p != 0xFFFFFF));
        });

        private static int RuleInk(Stage stage) => Count(stage, new(40, stage.Surface.CaretRect(new(0, 0)).Bottom + 1, 240, 24), p => p != 0xFFFFFF);

        [Theory]
        [InlineData(0, 1.0)]
        [InlineData(1, 0.5)]
        [InlineData(2, 0.667)]
        public Task ADottedOrDashedRuleHasItsGaps(int pattern, double share)
        {
            var rule = new NoteRule((RulePattern)pattern, 4, "#FF000000").Create();
            return Stage.Run(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(), rule, NoteNode.Paragraph()), stage =>
            {
                stage.Window.FocusManager!.Focus(null);
                Assert.InRange(RuleInk(stage), 240 * 4 * share * 0.9, 240 * 4 * share * 1.1);
            });
        }

        // Long enough in the second case to be wrapped in parts, as a pasted script in one paragraph is.
        [Theory]
        [InlineData(1)]
        [InlineData(700)]
        public Task ColorsOverALineAreDrawnAndNeverStored(int words) => Stage.Run($"<P>{string.Concat(Enumerable.Repeat("one two ", words))}</P><P>two</P>", stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            static bool Red(uint p) => (p >> 16) > 200 && (p & 0xFFFF) < 0x4040;
            Rect Word(int from) => new(stage.Surface.CaretRect(new(0, from)).TopLeft, stage.Surface.CaretRect(new(0, from + 3)).BottomRight);
            var (note, line) = (stage.Editor.Note, stage.Editor.Blocks[0].Node);

            stage.Surface.Tint([(line, [new NoteTint(4, 3, Brushes.Red)])]);
            Assert.True(Count(stage, Word(4), Red) > 10);
            Assert.Equal(0, Count(stage, Word(0), Red));
            Assert.Same(note, stage.Editor.Note);

            stage.Editor.MoveTo(new(1, 0));
            stage.Editor.Insert("x");   // another line changed, so this one keeps its colors
            stage.Editor.MoveTo(new(0, 0));
            Assert.True(Count(stage, Word(4), Red) > 10);

            stage.Surface.Tint([(line, [])]);
            Assert.Equal(0, Count(stage, new(0, 0, 500, 400), Red));
        });

        [Theory]
        [InlineData("if x then", "if yx then", "0+2 6+4")]   // typed before the second color
        [InlineData("if x then", "i then", "0+1 2+4")]       // taken out across the end of the first
        [InlineData("if x then", "if x tAhen", "0+2 5+1 7+3")]
        public void ColorsMoveWithTheTextAroundAnEdit(string was, string now, string expected) =>
            Assert.Equal(expected, string.Join(' ', NoteTint.Moved([new(0, 2, Brushes.Red), new(5, 4, Brushes.Red)], was, now).Select(t => $"{t.Start}+{t.Length}")));

        [Fact]
        public Task FoundTextIsMarkedAndTheCurrentOneStandsOut() => Stage.Run("<P>one two</P><P>two</P>", stage =>
        {
            var surface = stage.Surface;
            static bool Red(uint p) => p == 0xFF0000;
            static bool Blue(uint p) => p == 0x0000FF;
            Rect Place(int block, int from, int to) => new(surface.CaretRect(new(block, from)).TopLeft, surface.CaretRect(new(block, to)).BottomRight);

            surface.MarkBrush = Brushes.Red;
            surface.CurrentMarkBrush = Brushes.Blue;
            surface.SetMarks([(new(0, 4), new(0, 7)), (new(1, 0), new(1, 3))], 1);
            Assert.True(Count(stage, Place(0, 4, 7), Red) > 50);
            Assert.Equal(0, Count(stage, Place(0, 0, 3), Red));
            Assert.True(Count(stage, Place(1, 0, 3), Blue) > 50);
            Assert.Equal(0, Count(stage, Place(1, 0, 3), Red));

            surface.SetMarks([], -1);
            Assert.Equal(0, Count(stage, new(0, 0, 500, 400), p => Red(p) || Blue(p)));
        });

        [Fact]
        public Task AnEditTakesTheMarksAway() => Stage.Run("<P>one</P>", stage =>
        {
            stage.Surface.MarkBrush = Brushes.Red;
            stage.Surface.SetMarks([(new(0, 0), new(0, 3))], -1);
            Assert.True(Count(stage, new(0, 0, 500, 400), p => p == 0xFF0000) > 50);
            stage.Type("x");
            Assert.Equal(0, Count(stage, new(0, 0, 500, 400), p => p == 0xFF0000));
        });
    }
}
