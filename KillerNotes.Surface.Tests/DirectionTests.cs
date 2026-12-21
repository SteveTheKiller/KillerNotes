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

        [Fact]
        public Task AnEnglishNoteIsNotMirroredInARightToLeftApp() => Stage.Run("<P>Friday only</P><L><I><P>first</P></I></L>", stage =>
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

        [Fact]
        public Task TheFirstColumnIsWhereItsTextStarts() =>
            Stage.Run("<T><R><C><P>שלום</P></C><C><P>עולם</P></C></R></T>", stage =>
                Assert.True(CaretAt(stage, 0) > CaretAt(stage, 1) + 100));
    }
}
