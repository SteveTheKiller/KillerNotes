using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Every line reads the way its own letters do, in an app of either direction.</summary>
    public class DirectionTests
    {
        private const double Middle = 250;

        private static void Turn(Stage stage)
        {
            stage.Window.FlowDirection = FlowDirection.RightToLeft;
            stage.Draw();
        }

        private static double CaretAt(Stage stage, int block, int offset = 0) => stage.At(block, offset).X;

        private static byte[] Pixels(Stage stage)
        {
            using var frame = stage.Draw()!.Lock();
            var bytes = new byte[frame.RowBytes * frame.Size.Height];
            Marshal.Copy(frame.Address, bytes, 0, bytes.Length);
            return bytes;
        }

        private static NoteNode Numbered(string style, int start, params string[] items) =>
            NoteNode.Create(NodeKind.List, [.. items.Select(words => NoteNode.Create(NodeKind.ListItem, NoteNode.Paragraph(NoteNode.Run(words))))]).With("MarkerStyle", style).With("StartIndex", start.ToString());

        [Fact]
        public Task AnEnglishNoteIsNotMirroredInARightToLeftApp() => Stage.Run(NoteNode.Create(NodeKind.Section,
            Notes.From("<P>Friday only</P><L><I><P>first</P></I></L>").Children[0], Numbered("Disc", 1, "first"), Numbered("Decimal", 1, "first", "second")), stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            var before = Pixels(stage);
            Turn(stage);
            Assert.True(before.AsSpan().SequenceEqual(Pixels(stage)));
        });

        [Fact]
        public Task AFingerLandsOnTheLetterItTouchesInARightToLeftApp() => Stage.Run("<P>Friday only</P>", stage =>
        {
            Turn(stage);
            stage.Click(stage.At(0, 3));
            Assert.Equal(3, stage.Editor.Caret.Offset);
        });

        [Theory]
        [InlineData("שלום", true)]
        [InlineData("1. سلام", true)]
        [InlineData("Friday שלום", false)]
        public Task TheFirstLetterDecides(string text, bool leftward) => Stage.Run($"<P>{text}</P>", stage =>
        {
            Assert.Equal(leftward, CaretAt(stage, 0) > Middle);
            Turn(stage);
            Assert.Equal(leftward, CaretAt(stage, 0) > Middle);
        });

        [Fact]
        public Task ALineWithoutLettersFollowsTheApp() => Stage.Run("<P></P><P>12</P>", stage =>
        {
            Assert.True(CaretAt(stage, 0) < Middle && CaretAt(stage, 1) < Middle);
            Turn(stage);
            Assert.True(CaretAt(stage, 0) > Middle && CaretAt(stage, 1) > Middle);
        });

        [Fact]
        public Task CodeReadsLeftToRight() => Stage.Run(NoteNode.Create(NodeKind.Section, Code("שלום"), Code("12")), stage =>
        {
            Turn(stage);
            Assert.True(CaretAt(stage, 0, 4) < Middle);
            Assert.True(CaretAt(stage, 1) < Middle);
        });

        private static NoteNode Code(string text) => NoteNode.Paragraph(NoteNode.Run(text).With("FontFamily", "Consolas"));

        // The space a line was wrapped at hangs out on the other side.
        [Fact]
        public Task WrappedLinesStartUnderEachOther() => Stage.Run($"<P>{string.Concat(Enumerable.Repeat("םם ", 60)).Trim()}</P>", stage =>
        {
            stage.Window.FocusManager!.Focus(null);
            var bytes = Pixels(stage);
            int row = bytes.Length / 400;
            var edges = new List<int>();
            int edge = -1;
            for (int y = 0; y < 400; y++)
            {
                int ink = -1;
                for (int x = 499; x >= 0 && ink < 0; x--) if (bytes[y * row + x * 4 + 1] < 0x80) ink = x;
                if (ink < 0 && edge >= 0) { edges.Add(edge); edge = -1; }
                edge = Math.Max(edge, ink);
            }
            Assert.True(edges.Count > 2);
            Assert.All(edges, e => Assert.InRange(e, edges[^1] - 1, edges[^1] + 1));
        });

        // As in WPF, a right-to-left box is mirrored whole: its margin, like its edges and padding, starts from the right.
        [Fact]
        public Task ARightToLeftMarginStartsFromTheRight() => Stage.Run(NoteNode.Create(NodeKind.Section,
            NoteNode.Paragraph(NoteNode.Run("שלום")),
            NoteNode.Paragraph(NoteNode.Run("שלום")).With("Margin", "100,0,0,0")), stage =>
        {
            if (Environment.GetEnvironmentVariable("KN_DIRECTION_PNG_DIR") is { Length: > 0 } folder)
            {
                using var file = File.Create(Path.Combine(folder, "rtl-margin.png"));
                stage.Draw()!.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
            Assert.InRange(CaretAt(stage, 0) - CaretAt(stage, 1), 99, 101);
        });

        [Fact]
        public Task ABulletStandsWhereItsTextStarts() => Stage.Run("<L><I><P>שלום</P></I></L>", stage =>
        {
            var bytes = Pixels(stage);
            double text = CaretAt(stage, 0);
            Assert.InRange(text, Middle, 500 - 12 - 20);   // room for the bullet beside it
            int row = bytes.Length / 400, ink = 0;
            for (int y = 0; y < 40; y++)
                for (int x = (int)text + 4; x < 490; x++) if (bytes[y * row + x * 4 + 1] != 0xFF) ink++;
            Assert.True(ink > 5);
        });

        // What a list has that the same one without numbers hasn't is the numbers.
        [Theory]
        [InlineData("first", "Decimal", 1, false)]
        [InlineData("first", "Decimal", 1, true)]
        [InlineData("first", "UpperRoman", 8, true)]
        [InlineData("first", "Decimal", 998, true)]
        [InlineData("שלום", "Decimal", 1, false)]
        [InlineData("שלום", "Decimal", 1, true)]
        [InlineData("שלום", "LowerLatin", 1, true)]
        [InlineData("שלום", "Decimal", 98, false)]
        [InlineData("שלום", "Decimal", 98, true)]
        [InlineData("سلام", "Decimal", 1, true)]
        public async Task ANumberStandsBesideItsText(string words, string style, int start, bool turned)
        {
            byte[] with = [], without = [];
            double text = 0;
            foreach (string marks in new[] { style, "None" })
                await Stage.Run(NoteNode.Create(NodeKind.Section, Numbered(marks, start, words)), stage =>
                {
                    if (turned) Turn(stage);
                    stage.Window.FocusManager!.Focus(null);
                    text = CaretAt(stage, 0);
                    if (marks == "None") without = Pixels(stage); else with = Pixels(stage);
                });
            var ink = new List<int>();
            int row = with.Length / 400;
            for (int i = 0; i < with.Length; i++) if (with[i] != without[i]) ink.Add(i % row / 4);
            Assert.NotEmpty(ink);
            // Between the edge of the page and the first letter, close to that.
            if (text < Middle) { Assert.InRange(ink.Min(), 0, text); Assert.InRange(ink.Max(), text - 10, text - 4); }
            else { Assert.InRange(ink.Min(), text + 4, text + 10); Assert.InRange(ink.Max(), text, 499); }
        }

        /// <summary>The period is behind the number, the way the list is read.</summary>
        [Theory]
        [InlineData("first", false)]
        [InlineData("שלום", true)]
        public async Task ThePeriodFollowsTheNumber(string words, bool leftward)
        {
            foreach (bool turned in new[] { false, true })
                await Stage.Run(NoteNode.Create(NodeKind.Section, Numbered("Decimal", 1, words)), stage =>
                {
                    if (turned) Turn(stage);
                    stage.Window.FocusManager!.Focus(null);
                    var bytes = Pixels(stage);
                    int row = bytes.Length / 400, text = (int)CaretAt(stage, 0);
                    var (from, to) = leftward ? (text + 3, 499) : (0, text - 3);
                    // The highest ink of the first and of the last column that has some: the number is tall, the period is not.
                    var tops = Enumerable.Range(from, to - from).Select(x => Enumerable.Range(0, 60).Where(y => bytes[y * row + x * 4 + 1] < 0xA0).DefaultIfEmpty(-1).First()).Where(y => y >= 0).ToList();
                    Assert.Equal(leftward, tops[0] > tops[^1] + 3);
                });
        }

        [Fact]
        public Task TheFirstColumnIsWhereItsTextStarts() =>
            Stage.Run("<T><R><C><P>שלום</P></C><C><P>עולם</P></C></R></T>", stage =>
                Assert.True(CaretAt(stage, 0) > CaretAt(stage, 1) + 100));
    }
}
