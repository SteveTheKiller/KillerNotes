using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Right-to-left keys, combining marks, uneven tables, odd stored values and large pictures.</summary>
    public class EdgeCaseTests
    {
        private const RawInputModifiers Ctrl = RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

        private static NoteNode NoteOf(params NoteNode[] blocks) => NoteNode.Create(NodeKind.Section, blocks);

        // ---- Right to left ----

        [Fact]
        public Task InARightToLeftLineTheArrowKeysMoveTheWayTheyPoint() => Stage.Run("<P>שלום עולם</P>", stage =>
        {
            stage.Editor.MoveTo(new(0, 0));
            double before = stage.At(0, 0).X;
            stage.Press(Key.Left);
            Assert.Equal(1, stage.Editor.Caret.Offset);
            Assert.True(stage.At(0, 1).X < before);
            stage.Press(Key.Right);
            Assert.Equal(0, stage.Editor.Caret.Offset);
            stage.Press(Key.Left, Ctrl);
            Assert.Equal(5, stage.Editor.Caret.Offset);

            stage.Editor.Select(new(0, 2), new(0, 4));
            stage.Press(Key.Left);
            Assert.Equal(new NotePosition(0, 4), stage.Editor.Caret);
            stage.Editor.Select(new(0, 2), new(0, 4));
            stage.Press(Key.Right);
            Assert.Equal(new NotePosition(0, 2), stage.Editor.Caret);
        });

        [Fact]
        public Task InALeftToRightLineTheArrowKeysAreAsTheyWere() => Stage.Run("<P>one two</P>", stage =>
        {
            stage.Editor.MoveTo(new(0, 0));
            stage.Press(Key.Right);
            Assert.Equal(1, stage.Editor.Caret.Offset);
            stage.Press(Key.Left);
            Assert.Equal(0, stage.Editor.Caret.Offset);
        });

        [Fact]
        public Task AFingerTicksTheBoxOfARightToLeftLine() => Stage.Run("<P>first</P><P>☐ חלב</P>", stage =>
        {
            stage.Editor.MoveTo(new(0, 2));
            var box = stage.At(1, 0) - new Vector(4, 0);
            stage.Window.TouchEnd(stage.Window.TouchBegin(box), box);
            Assert.Equal("☑ חלב", NoteInlines.Text(stage.Editor.Blocks[1].Node));
            Assert.Equal(new NotePosition(0, 2), stage.Editor.Caret);

            var word = stage.At(1, 4);
            stage.Window.TouchEnd(stage.Window.TouchBegin(word), word);
            Assert.Equal("☑ חלב", NoteInlines.Text(stage.Editor.Blocks[1].Node));
        });

        // ---- Words ----

        [Theory]
        [InlineData("हिन्दी")]
        [InlineData("كِتَابٌ")]
        [InlineData("שָׁלוֹם")]
        [InlineData("می‌خواهم")]
        public Task AWordWithMarksIsTakenWhole(string word) => Stage.Run("<P>a " + word + " b</P>", stage =>
        {
            var at = stage.At(0, 4);
            stage.Click(at);
            stage.ClickAgain(at);
            Assert.Equal((2, 2 + word.Length), (stage.Editor.Start.Offset, stage.Editor.End.Offset));
        });

        [Fact]
        public Task CtrlBackspaceTakesAJoinedEmojiWhole() => Stage.Run("<P>a 👨‍👩‍👧</P>", stage =>
        {
            stage.Press(Key.End);
            stage.Press(Key.Back, Ctrl);
            Assert.Equal("a ", NoteInlines.Text(stage.Editor.Blocks[0].Node));
        });

        // Some signs become an emoji only through an unseen character after them.
        [Theory]
        [InlineData("\u2764\uFE0F")]
        [InlineData("\u261D\U0001F3FD")]
        [InlineData("\u2764\uFE0F\u200D\U0001F525")]
        [InlineData("\U0001F468\u200D\u2764\uFE0F\u200D\U0001F468")]
        public Task AnEmojiMadeOfSeveralCharactersStaysWhole(string emoji) => Stage.Run("<P>a " + emoji + "</P>", stage =>
        {
            var at = stage.At(0, 2);
            stage.Click(at);
            stage.ClickAgain(at);
            Assert.Equal((2, 2 + emoji.Length), (stage.Editor.Start.Offset, stage.Editor.End.Offset));
            stage.Press(Key.End);
            stage.Press(Key.Back, Ctrl);
            Assert.Equal("a ", NoteInlines.Text(stage.Editor.Blocks[0].Node));
        });

        // ---- Moving through the note ----

        [Fact]
        public Task PageDownAndPageUpFromAShortCellBesideATallOneGoToTheNextRow()
        {
            string tall = string.Concat(Enumerable.Range(0, 60).Select(i => "<P>" + i + "</P>"));
            string after = string.Concat(Enumerable.Range(0, 60).Select(i => "<P>" + i + "</P>"));
            return Stage.Run("<P>start</P><T><R><C><P>a</P></C><C><P>b</P></C></R><R><C><P>short</P></C><C>" + tall + "</C></R><R><C><P>next</P></C><C><P>c</P></C></R></T>" + after, stage =>
            {
                stage.Editor.MoveTo(new(3, 1));
                stage.Press(Key.PageDown);
                Assert.Equal(64, stage.Editor.Caret.Block);
                stage.Press(Key.PageUp);
                Assert.InRange(stage.Editor.Caret.Block, 1, 3);
            });
        }

        [Fact]
        public Task PageDownInALongTableDoesNotLookThroughAllOfIt()
        {
            string rows = string.Concat(Enumerable.Range(0, 1500).Select(i => "<R><C><P>" + i + "</P></C><C><P>b</P></C></R>"));
            return Stage.Run("<T>" + rows + "</T>", stage =>
            {
                stage.Editor.MoveTo(stage.Editor.EndOfNote);
                stage.Draw();
                stage.Surface.Offset = default;
                stage.Draw();
                Assert.Equal(0, stage.Surface.Offset.Y);
                var time = System.Diagnostics.Stopwatch.StartNew();
                stage.Press(Key.PageDown);
                Assert.Equal(2999, stage.Editor.Caret.Block);
                Assert.InRange(time.ElapsedMilliseconds, 0, 1000);
            });
        }

        [Fact]
        public Task DownFromAShortCellBesideATallOneGoesToTheNextRow()
        {
            string tall = string.Concat(Enumerable.Range(0, 60).Select(i => "<P>" + i + "</P>"));
            return Stage.Run("<T><R><C><P>short</P></C><C>" + tall + "</C></R><R><C><P>next</P></C><C><P>b</P></C></R></T><P>end</P>", stage =>
            {
                stage.Editor.MoveTo(new(0, 1));
                stage.Press(Key.Down);
                Assert.Equal(61, stage.Editor.Caret.Block);
                stage.Press(Key.Up);
                Assert.Equal(0, stage.Editor.Caret.Block);
            });
        }

        [Fact]
        public Task PageDownAndPageUpReachTheLastAndTheFirstLine()
        {
            string lines = string.Concat(Enumerable.Range(0, 50).Select(i => "<P>" + i + "</P>"));
            return Stage.Run(lines, stage =>
            {
                stage.Editor.MoveTo(default);
                for (int i = 0; i < 12; i++) stage.Press(Key.PageDown);
                Assert.Equal(49, stage.Editor.Caret.Block);
                for (int i = 0; i < 12; i++) stage.Press(Key.PageUp);
                Assert.Equal(0, stage.Editor.Caret.Block);
            });
        }

        // ---- Pictures ----

        [Fact]
        public Task APictureThatWasCutCanBePasted() => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Run("ab"), NoteNode.Image(new NotePicture([1, 2, 3], "png")).With("Width", "40").With("Height", "20"), NoteNode.Run("cd"))), stage =>
        {
            stage.Editor.Select(new(0, 2), new(0, 3));
            stage.Press(Key.X, Ctrl);
            Assert.Equal("abcd", NoteInlines.Text(stage.Editor.Blocks[0].Node));
            stage.Press(Key.V, Ctrl);
            Assert.Equal(NodeKind.Image, stage.Editor.Blocks[0].Node.Children[1].Kind);
            Assert.Equal(5, stage.Editor.Blocks[0].Length);
        });

        [Fact]
        public Task ALargePictureIsDecodedForTheSizeItIsDrawnAt() => Stage.Run("<P></P>", stage =>
        {
            byte[] png;
            using (var large = new WriteableBitmap(new PixelSize(3000, 1500), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
            {
                var file = new MemoryStream();
                large.Save(file, PngBitmapEncoderOptions.Default);
                png = file.ToArray();
            }
            var node = NoteNode.Image(new NotePicture(png, "png")).With("Width", "400");
            var image = new NoteImage(node, 460, new NoteSurface(NoteOf(node)).Look);
            Assert.Equal(new Size(400, 200), image.Size);
            Assert.Equal(3000, image.Pixels);
            Assert.InRange(image.DecodedWidth, 400, 1200);
        });

        // ---- Stored values nobody would pick ----

        [Theory]
        [InlineData("0")]
        [InlineData("-5")]
        [InlineData("100000")]
        public Task AWeightThatIsNoneIsOrdinary(string weight) => Stage.Run(
            NoteOf(NoteNode.Paragraph(NoteNode.Run("text").With("FontWeight", weight))), stage => Assert.True(stage.At(0, 4).X > stage.At(0, 0).X));

        [Fact]
        public Task AHugeColumnSpanIsShown()
        {
            static NoteNode Cell(string text) => NoteNode.Create(NodeKind.TableCell, [NoteNode.Paragraph(NoteNode.Run(text))]).With("ColumnSpan", "2000000000");
            var table = NoteNode.Create(NodeKind.Table, [NoteNode.Create(NodeKind.TableRowGroup, [NoteNode.Create(NodeKind.TableRow, [Cell("a"), Cell("b")])])]);
            return Stage.Run(NoteOf(table), stage => Assert.Equal(2, stage.Editor.Blocks.Count));
        }
    }
}
