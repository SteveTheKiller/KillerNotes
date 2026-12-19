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
