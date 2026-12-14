using Avalonia;
using Avalonia.Media;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Line numbers beside a note: one for each paragraph however often it wraps, each line of a
    /// list, each picture and each whole table, as in the Windows app.</summary>
    public class LineNumberTests
    {
        private const string Long = "A line that is much too long for this page, so that it goes on below, and below that, and even once more.";

        private static void Number(Stage stage)
        {
            stage.Window.FocusManager!.Focus(null);
            stage.Surface.LineNumbers = Brushes.Gray;
            stage.Draw();
        }

        /// <summary>The block each number stands beside, by the height of its first line.</summary>
        private static string Beside(Stage stage) => string.Join(" ", stage.Surface.NumbersOnScreen().Select(n =>
        {
            int block = Enumerable.Range(0, stage.Editor.Blocks.Count).First(b => stage.Surface.CaretRect(new(b, 0)) is var line && n.Baseline > line.Y && n.Baseline <= line.Bottom);
            return $"{n.Number}:{block}";
        }));

        [Theory]
        [InlineData("<P>a</P><P></P><P>b</P>", "1:0 2:1 3:2")]
        [InlineData("<P>" + Long + "</P><P>b</P>", "1:0 2:1")]
        [InlineData("<P>a</P><L><I><P>b</P></I><I><P>c</P><L><I><P>d</P></I></L></I></L><P>e</P>", "1:0 2:1 3:2 4:3 5:4")]
        [InlineData("<P>a</P><T><R><C><P>b</P></C><C><P>c</P></C></R><R><C><P>d</P></C><C><P>e</P></C></R></T><P>f</P>", "1:0 2:1 3:5")]
        public Task EveryLineHasOneNumberBesideItsStart(string note, string beside) => Stage.Run(note, stage =>
        {
            Assert.Empty(stage.Surface.NumbersOnScreen());
            Number(stage);
            Assert.Equal(beside, Beside(stage));
        }, width: 300);

        [Fact]
        public Task TheTextMakesRoomForThemAndMoreRoomForLongerOnes() => Stage.Run("<P>a</P>", stage =>
        {
            double At() { stage.Draw(); return stage.Surface.CaretRect(new(0, 0)).X; }
            double without = At();
            Number(stage);
            double two = At();
            Assert.InRange(two - without, 4, 24);
            stage.Editor.MoveTo(new(0, 1));
            for (int i = 0; i < 98; i++) stage.Editor.BreakParagraph();
            Assert.Equal(two, At());
            stage.Editor.BreakParagraph();   // the hundredth
            Assert.InRange(At() - two, 4, 12);
            stage.Surface.LineNumbers = null;
            Assert.Equal(without, At());
        });

        [Fact]
        public Task FarDownInALongNoteTheyAreStillRight() => Stage.Run(string.Concat(Enumerable.Range(1, 600).Select(i => $"<P>{i}</P>")), stage =>
        {
            Number(stage);
            stage.Editor.MoveTo(new(449, 0));
            stage.Draw();
            var shown = stage.Surface.NumbersOnScreen().ToList();
            Assert.InRange(shown.Count, 10, 40);   // only what is on the screen
            var line = stage.Surface.CaretRect(new(449, 0));
            Assert.InRange(Assert.Single(shown, n => n.Number == 450).Baseline, line.Y, line.Bottom);
        });

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task SwitchingThemOnOrTurningThePhoneLeavesTheTextWhereItWas(bool turn) => Stage.Run(string.Concat(Enumerable.Range(1, 600).Select(i => $"<P>{i} {(i % 3 == 0 ? Long : "")}</P>")), stage =>
        {
            stage.Editor.MoveTo(new(449, 0));
            stage.Draw();
            stage.Editor.MoveTo(new(0, 0));
            stage.Draw();
            while (stage.Surface.CaretRect(new(449, 0)).Y > 100) { stage.Surface.Offset += new Vector(0, 80); stage.Draw(); }
            double was = stage.Surface.CaretRect(new(449, 0)).Y;
            if (turn)
            {
                stage.Window.FocusManager!.Focus(null);
                stage.Window.Width = 600;
                stage.Draw();
            }
            else
            {
                Number(stage);
                Assert.Contains(stage.Surface.NumbersOnScreen(), n => n.Number == 450);
            }
            Assert.InRange(stage.Surface.CaretRect(new(449, 0)).Y, was - 60, was + 60);
        }, width: 300);

        [Theory]
        [InlineData(FlowDirection.LeftToRight)]
        [InlineData(FlowDirection.RightToLeft)]
        public unsafe Task TheyStandWhereTheAppStartsItsLines(FlowDirection way) => Stage.Run("<P></P><P></P>", stage =>
        {
            stage.Surface.FlowDirection = way;
            Number(stage);
            using var frame = stage.Draw()!.Lock();
            int left = 0, right = 0;
            for (int y = 0; y < 60; y++)
            {
                var row = new ReadOnlySpan<uint>((void*)(frame.Address + y * frame.RowBytes), frame.Size.Width);
                for (int x = 0; x < row.Length; x++)
                    if ((row[x] & 0xFFFFFF) != 0xFFFFFF) { if (x < 40) left++; else if (x > row.Length - 40) right++; else Assert.Fail($"Something is drawn at {x}, {y}."); }
            }
            Assert.True(way == FlowDirection.LeftToRight ? left > 10 && right == 0 : right > 10 && left == 0, $"{left} pixels at the left and {right} at the right.");
        });
    }
}
