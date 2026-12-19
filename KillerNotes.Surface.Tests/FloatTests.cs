using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Pictures that stand beside the text, and what the mouse does with any picture.</summary>
    public sealed class FloatTests
    {
        private const string Words = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty ";
        private static readonly string Long = string.Concat(Enumerable.Repeat(Words, 4)).TrimEnd();

        // A real one, 300 by 150 pixels, shown smaller.
        private static NoteNode Picture(double width = 120)
        {
            using var bitmap = new SkiaSharp.SKBitmap(300, 150);
            bitmap.Erase(SkiaSharp.SKColors.Orange);
            using var file = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            return NoteNode.Image(new NotePicture(file.ToArray(), "png")).With("Width", width.ToString()).With("ToolTip", "one");
        }

        private static NoteNode Line(string text, params NoteNode[] more) => NoteNode.Paragraph([NoteNode.Run(text), .. more]);
        private static NoteNode Beside(bool right, double margin = 0) => NoteFloat.Placed(NoteFloat.Around(Picture()), right, margin, 120);
        private static NoteNode InLine() => NoteNode.Create(NodeKind.InlineUIContainer, Picture());

        private static Task Run(Action<Stage> test, params NoteNode[] blocks) => Stage.Run(NoteNode.Create(NodeKind.Section, blocks), stage =>
        {
            stage.Surface.MovesPictures = true;
            test(stage);
            Save(stage);
        });

        private static int _saved;

        // A folder to look at the pictures in.
        private static void Save(Stage stage)
        {
            if (Environment.GetEnvironmentVariable("KN_FLOAT_PNG_DIR") is not { Length: > 0 } folder) return;
            using var file = File.Create(Path.Combine(folder, $"float-{Interlocked.Increment(ref _saved)}.png"));
            stage.Draw()!.Save(file, PngBitmapEncoderOptions.Default);
        }

        private static Rect RectOf(Stage stage)
        {
            for (double y = 0; y < 400; y += 12)
                for (double x = 0; x < 500; x += 12)
                    if (stage.Surface.PictureAt(new(x, y)) is { } hit) return hit.Rect;
            throw new Xunit.Sdk.XunitException("There is no picture on the screen.");
        }

        private static Rect Caret(Stage stage, int block, int offset) => stage.Surface.CaretRect(new(block, offset));

        // ---- Where the text goes ----

        [Fact]
        public Task TheTextGoesAroundAPictureOnTheLeftAndOnBelowIt() => Run(stage =>
        {
            var picture = RectOf(stage);
            Assert.Equal((120, 60), (picture.Width, picture.Height));
            Assert.Equal(Caret(stage, 0, 0).Y + 6, picture.Y, 1);
            double full = stage.Surface.Page.Left;
            var starts = Enumerable.Range(0, Long.Length).Select(i => Caret(stage, 0, i)).GroupBy(r => r.Y).Select(g => (Y: g.Key, X: g.Min(r => r.X))).ToList();
            Assert.All(starts.Where(s => s.Y < picture.Bottom + 6), s => Assert.Equal(picture.Right + 6, s.X, 1));
            Assert.All(starts.Where(s => s.Y >= picture.Bottom + 6), s => Assert.Equal(full, s.X, 1));
            Assert.Contains(starts, s => s.Y > picture.Bottom + 6);
        }, Line(Long, Beside(right: false)));

        [Fact]
        public Task APictureOnTheRightReachesIntoTheLinesBelow() => Run(stage =>
        {
            var picture = RectOf(stage);
            var last = Caret(stage, 1, 0);
            Assert.True(last.Y < picture.Bottom, "the second line starts beside the picture");
            var ends = Enumerable.Range(0, Long.Length).Select(i => Caret(stage, 1, i)).GroupBy(r => r.Y).Select(g => (Y: g.Key, X: g.Max(r => r.X))).ToList();
            Assert.All(ends.Where(s => s.Y < picture.Bottom + 6), s => Assert.True(s.X <= picture.X - 5, $"{s.X} is beside {picture.X}"));
            Assert.Contains(ends, s => s.X > picture.X);
        }, Line("short", Beside(right: true)), Line(Long));

        [Fact]
        public Task AListAndItsBulletsStandBesideThePicture() => Run(stage =>
        {
            var picture = RectOf(stage);
            Assert.True(Caret(stage, 1, 0).X >= picture.Right + 24, "there is room for the bullet");
        }, Line("short", Beside(right: false)), NoteNode.Create(NodeKind.List, NoteNode.Create(NodeKind.ListItem, Line("item"))).With("MarkerStyle", "Disc"));

        [Fact]
        public Task ATableThatDoesNotFitBesideItGoesBelow() => Run(stage =>
        {
            Assert.True(Caret(stage, 1, 0).Y > RectOf(stage).Bottom);
        }, [Line("short", NoteFloat.Placed(NoteFloat.Around(Picture(340)), right: false, 0, 340)), .. Notes.From("<T><R><C><P>a</P></C><C><P>b</P></C></R></T>").Children]);

        [Fact]
        public Task ThePictureShowsWhenItsOwnLineIsAboveTheScreen() => Stage.Run(
            NoteNode.Create(NodeKind.Section, [Line("short", Beside(right: true)), .. Enumerable.Range(0, 60).Select(i => Line("line " + i))]), stage =>
        {
            stage.Surface.Offset = new(0, 40);
            stage.Draw();
            Assert.True(Caret(stage, 0, 0).Bottom < 0);
            Assert.NotNull(stage.Surface.PictureAt(new(430, 10)));
        });

        [Fact]
        public Task TheNoteIsAsTallAsThePictureBesideItsLastLine() => Run(stage =>
        {
            Assert.True(stage.Surface.Extent.Height >= 400);
            stage.Editor.SizePicture(new(0, 1), 300, stage.Surface.PageRoom);
            stage.Draw();
            Assert.True(stage.Surface.Extent.Height >= RectOf(stage).Bottom + 6);
        }, Line("x", Beside(right: true)));

        [Fact]
        public Task TheArrowsGoPastIt() => Run(stage =>
        {
            stage.Editor.MoveTo(new(0, 2));
            stage.Press(Key.Right);
            Assert.Equal(new(1, 0), stage.Editor.Caret);
            stage.Press(Key.Left);
            stage.Press(Key.Left);
            Assert.Equal(new(0, 1), stage.Editor.Caret);
        }, Line("ab", Beside(right: true)), Line("cd"));

        // ---- The mouse ----

        private static Point Middle(Stage stage) => stage.InWindow(RectOf(stage).Center);

        [Fact]
        public Task AClickSelectsAPictureAndChangesNothing() => Run(stage =>
        {
            var note = stage.Editor.Note;
            stage.Click(Middle(stage));
            Assert.Equal(new NotePosition(0, 2), stage.Surface.PickedPicture);
            Assert.Same(note, stage.Editor.Note);
            stage.Press(Key.LeftCtrl);
            Assert.NotNull(stage.Surface.PickedPicture);
            stage.Type("x");
            stage.Press(Key.A);
            Assert.Null(stage.Surface.PickedPicture);
        }, Line("ab", InLine(), NoteNode.Run("cd")));

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task DeleteTakesTheSelectedPictureOutInOneStep(bool beside) => Run(stage =>
        {
            var note = stage.Editor.Note;
            stage.Click(Middle(stage));
            stage.Press(Key.Delete);
            Assert.DoesNotContain(stage.Editor.Note.Descendants(), n => n.Kind is NodeKind.Image or NodeKind.Floater or NodeKind.InlineUIContainer);
            Assert.Equal("abcd", NoteInlines.Text(stage.Editor.Blocks[0].Node));
            stage.Editor.Undo();
            Assert.Same(note, stage.Editor.Note);
        }, Line("ab", beside ? Beside(right: true) : InLine(), NoteNode.Run("cd")));

        [Fact]
        public Task ACornerSizesItInOneStepAndNoFurtherThanItsPixels() => Run(stage =>
        {
            var note = stage.Editor.Note;
            stage.Click(Middle(stage));
            var rect = RectOf(stage);
            var corner = stage.InWindow(rect.BottomRight);
            stage.Window.MouseDown(corner, MouseButton.Left);
            stage.Window.MouseMove(corner + new Point(30, 3), RawInputModifiers.LeftMouseButton);
            stage.Draw();
            Assert.Same(note, stage.Editor.Note);   // not before it is let go
            stage.Window.MouseMove(corner + new Point(40, 3), RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(corner + new Point(40, 3), MouseButton.Left);
            stage.Draw();
            Assert.Equal((160.0, 80.0), (RectOf(stage).Width, RectOf(stage).Height));
            Assert.Equal(new NotePosition(0, 2), stage.Surface.PickedPicture);

            corner = stage.InWindow(RectOf(stage).BottomRight);
            stage.Drag(corner, corner + new Point(300, 0));
            stage.Draw();
            Assert.Equal(300, RectOf(stage).Width);
            stage.Editor.Undo();
            stage.Editor.Undo();
            Assert.Same(note, stage.Editor.Note);
        }, Line("ab", InLine(), NoteNode.Run("cd")));

        [Fact]
        public Task DraggedOutOfItsLineItStandsBesideAnotherInOneStep() => Run(stage =>
        {
            var note = stage.Editor.Note;
            var from = Middle(stage);
            stage.Window.MouseDown(from, MouseButton.Left);
            foreach (int far in new[] { 60, 120, 200, 330 })
            {
                stage.Window.MouseMove(from + new Point(far, 40), RawInputModifiers.LeftMouseButton);
                stage.Draw();
                Assert.Same(note, stage.Editor.Note);
            }
            stage.Window.MouseUp(from + new Point(330, 40), MouseButton.Left);
            stage.Draw();
            var floater = stage.Editor.Note.Descendants().Single(n => n.Kind == NodeKind.Floater);
            Assert.Equal(("Right", "132"), (floater["HorizontalAlignment"], floater["Width"]));
            Assert.NotNull(stage.Surface.PickedPicture);
            Assert.True(RectOf(stage).X > 300);
            stage.Editor.Undo();
            Assert.Same(note, stage.Editor.Note);
        }, Line("ab", InLine(), NoteNode.Run("cd")), Line(Long), Line(Long));

        [Fact]
        public Task EscapeOrALockPutsItBack() => Run(stage =>
        {
            var note = stage.Editor.Note;
            foreach (bool escape in new[] { true, false })
            {
                var before = RectOf(stage);
                var from = Middle(stage);
                stage.Window.MouseDown(from, MouseButton.Left);
                stage.Window.MouseMove(from + new Point(250, 90), RawInputModifiers.LeftMouseButton);
                stage.Draw();
                if (escape) stage.Press(Key.Escape); else stage.Surface.LetGo();
                stage.Window.MouseUp(from + new Point(250, 90), MouseButton.Left);
                stage.Draw();
                Assert.Same(note, stage.Editor.Note);
                Assert.Equal(before, RectOf(stage));
                stage.Window.MouseMove(new(5, 5), RawInputModifiers.None);
            }
        }, Line("ab", InLine(), NoteNode.Run("cd")), Line(Long));

        [Fact]
        public Task DraggedBelowTheTextItStaysThere() => Run(stage =>
        {
            var from = Middle(stage);
            stage.Drag(from, from + new Point(0, 200));
            stage.Draw();
            Assert.True(stage.Editor.Blocks.Count > 5);
            Assert.Contains(stage.Editor.Blocks[^1].Node.Children, NoteFloat.Is);
            Assert.InRange(RectOf(stage).Center.Y, from.Y + 180, from.Y + 220);
        }, Line("only", InLine()));

        [Fact]
        public Task DroppedOnATableItGoesIntoTheCell() => Run(stage =>
        {
            var from = Middle(stage);
            stage.Drag(from, stage.At(2, 1));
            stage.Draw();
            Assert.Equal("<P>ab</P><T><R><C><P>a</P></C><C><P>b<X/></P></C></R></T>", Notes.Show(stage.Editor.Note));
        }, [Line("ab", InLine()), .. Notes.From("<T><R><C><P>a</P></C><C><P>b</P></C></R></T>").Children]);

        [Fact]
        public Task ANoteThatCanOnlyBeReadKeepsItsPictures() => Run(stage =>
        {
            var note = stage.Editor.Note;
            stage.Surface.IsReadOnly = true;
            var from = Middle(stage);
            stage.Drag(from, from + new Point(200, 60));
            stage.Press(Key.Delete);
            Assert.Same(note, stage.Editor.Note);
            Assert.Null(stage.Surface.PickedPicture);
        }, Line("ab", InLine()), Line(Long));

        [Fact]
        public Task MovingOneOverALongNoteKeepsTheScreenStill() => Stage.Run(
            NoteNode.Create(NodeKind.Section, [.. Enumerable.Range(0, 80).Select(i => i == 45 ? Line("here", InLine()) : Line(i % 3 == 0 ? Long : "line " + i))]), stage =>
        {
            stage.Surface.MovesPictures = true;
            stage.Editor.MoveTo(new(45, 0));
            stage.Draw();
            var from = Middle(stage);
            double offset = stage.Surface.Offset.Y;
            stage.Drag(from, from + new Point(120, -80));
            stage.Draw();
            Assert.Equal(offset, stage.Surface.Offset.Y, 1);
            Assert.Contains(stage.Editor.Note.Descendants(), n => n.Kind == NodeKind.Floater);
        });
    }
}
