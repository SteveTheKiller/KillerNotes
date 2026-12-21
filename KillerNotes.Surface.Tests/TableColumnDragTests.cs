using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>A table's column walls are dragged to size the column, as on Windows.</summary>
    public sealed class TableColumnDragTests
    {
        private static NoteNode Note()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            e.PasteGrid([["one", "two"], ["three", "four"]], "#FF000000", new TableAppearance(), "#FFD9D9D9");
            e.SetCaretTable(NoteTableStyle.WithWidths(e.CaretTable!, [100, 100]));
            return e.Note;
        }

        private static NoteNode Shared()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            e.PasteGrid([["one", "two"], ["three", "four"]], "#FF000000", new TableAppearance(), "#FFD9D9D9");
            return e.Note;
        }

        [Fact]
        public Task DraggingAWallInATableThatFillsThePageMovesOnlyThatWall() => Stage.Run(Shared(), stage =>
        {
            var wall = Wall(stage);
            var two = stage.At(Block(stage, "two"), 0);
            stage.Window.MouseDown(wall, MouseButton.Left);
            stage.Window.MouseMove(wall + new Point(40, 0), RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(wall + new Point(40, 0), MouseButton.Left);
            var widths = NoteTableStyle.Widths(Table(stage));
            // Both columns had the same share, so the first is now 40 wider than the second, which kept its size.
            Assert.Equal(40, widths[0]!.Value - widths[1]!.Value, 0.5);
            Assert.Equal(two.X + 40, stage.At(Block(stage, "two"), 0).X, 0.5);
        });

        [Fact]
        public Task InARightToLeftTableTheWallBetweenTheColumnsIsDraggedTheOtherWay()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            e.PasteGrid([["אחד", "שתיים"], ["שלוש", "ארבע"]], "#FF000000", new TableAppearance(), "#FFD9D9D9");
            e.SetCaretTable(NoteTableStyle.WithWidths(e.CaretTable!, [100, 100]));
            return Stage.Run(e.Note, stage =>
            {
                stage.Surface.MovesPictures = true;
                // The first column is on the right, so the wall between the two is the first column's left one.
                var (one, two) = (stage.At(Block(stage, "אחד"), 0), stage.At(Block(stage, "שתיים"), 0));
                Assert.True(one.X > two.X);
                var wall = Enumerable.Range((int)two.X + 1, (int)(one.X - two.X) - 1).Select(x => new Point(x, one.Y))
                    .First(p => stage.Surface.ColumnWallAt(stage.Window.TranslatePoint(p, stage.Surface)!.Value) != null);
                stage.Window.MouseDown(wall, MouseButton.Left);
                stage.Window.MouseMove(wall - new Point(40, 0), RawInputModifiers.LeftMouseButton);
                stage.Window.MouseUp(wall - new Point(40, 0), MouseButton.Left);
                Assert.Equal([140.0, 100.0], NoteTableStyle.Widths(Table(stage)));
            });
        }

        [Fact]
        public Task TheSizingPointerStaysWhileTheWallIsHeldPastWhereItCanGo() => Stage.Run(Note(), stage =>
        {
            var wall = Wall(stage);
            stage.Window.MouseMove(wall);
            stage.Window.MouseDown(wall, MouseButton.Left);
            stage.Window.MouseMove(wall - new Point(150, 0), RawInputModifiers.LeftMouseButton);   // the column is as narrow as it goes
            Assert.Equal(new Cursor(StandardCursorType.SizeWestEast).ToString(), stage.Surface.Cursor?.ToString());
            stage.Window.MouseUp(wall - new Point(150, 0), MouseButton.Left);
        });

        [Fact]
        public Task TextTypedWhileTheWallIsHeldIsKept() => Stage.Run(Note(), stage =>
        {
            var wall = Wall(stage);
            stage.Window.MouseDown(wall, MouseButton.Left);
            stage.Window.MouseMove(wall + new Point(20, 0), RawInputModifiers.LeftMouseButton);
            stage.Type("x");
            stage.Window.MouseUp(wall + new Point(20, 0), MouseButton.Left);
            Assert.Contains(stage.Editor.Blocks, b => b.IsParagraph && NoteInlines.Text(b.Node) == "xone");
        });

        [Fact]
        public Task TakingAWallBesideATallCellDoesNotScrollItFromUnderTheMouse() => Stage.Run(Note(), stage =>
        {
            stage.Surface.MovesPictures = true;
            stage.Editor.MoveTo(new(Block(stage, "one"), 3));
            for (int i = 0; i < 40; i++) { stage.Press(Key.Enter); stage.Type("l" + i); }
            int last = Block(stage, "l39");
            stage.Surface.Offset = new(0, stage.Surface.Offset.Y);   // the last line stays in sight, the first is far above
            stage.Window.UpdateLayout();
            double scrolled = stage.Surface.Offset.Y;
            Assert.True(scrolled > 100);
            var line = stage.At(last, 0);
            var wall = Enumerable.Range((int)line.X + 20, 300).Select(x => new Point(x, line.Y))
                .First(p => stage.Surface.ColumnWallAt(stage.Window.TranslatePoint(p, stage.Surface)!.Value) != null);
            stage.Window.MouseDown(wall, MouseButton.Left);
            stage.Window.UpdateLayout();
            Assert.Equal(scrolled, stage.Surface.Offset.Y);
            stage.Window.MouseUp(wall, MouseButton.Left);
        });

        private static unsafe uint PixelAt(Stage stage, Point at)
        {
            stage.Window.FocusManager!.Focus(null);
            var picture = stage.Draw()!;
            // A folder to look at the pictures in.
            if (Environment.GetEnvironmentVariable("KN_TABLE_PNG_DIR") is { Length: > 0 } folder)
                using (var file = File.Create(Path.Combine(folder, $"cells-{Guid.NewGuid():N}.png"))) picture.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var frame = picture.Lock();
            return ((uint*)(frame.Address + (int)at.Y * frame.RowBytes))[(int)at.X] & 0xFFFFFF;
        }

        [Fact]
        public Task ABlockOfCellsIsShownAsWholeCells() => Stage.Run(Shared(), stage =>
        {
            // Beside the text of the bottom right cell, where a selection of text alone never reaches.
            var four = stage.At(Block(stage, "four"), 4);
            var beside = new Point(four.X + 30, four.Y + 6);
            uint plain = PixelAt(stage, beside);
            stage.Editor.Select(new(Block(stage, "two"), 0), new(Block(stage, "four"), 4));
            Assert.NotEqual(plain, PixelAt(stage, beside));
        });

        [Fact]
        public Task ABlockFromTheTopRightToTheBottomLeftShowsAllFourCells() => Stage.Run(Shared(), stage =>
        {
            // The bottom right cell comes after the selection in reading order, but it is in the block.
            var four = stage.At(Block(stage, "four"), 4);
            var beside = new Point(four.X + 30, four.Y + 6);
            uint plain = PixelAt(stage, beside);
            stage.Editor.Select(new(Block(stage, "two"), 0), new(Block(stage, "three"), 5));
            Assert.NotEqual(plain, PixelAt(stage, beside));
        });

        [Fact]
        public Task APressOnAnyCellOfABlockDragsTheBlock() => Stage.Run(Shared(), stage =>
        {
            var was = NoteSurface.StartDrag;
            bool dragged = false;
            NoteSurface.StartDrag = (_, _, _) => { dragged = true; return Task.FromResult(DragDropEffects.None); };
            try
            {
                // The bottom right cell is in the block, though it comes after the selection in reading order.
                stage.Editor.Select(new(Block(stage, "two"), 0), new(Block(stage, "three"), 5));
                var four = stage.At(Block(stage, "four"), 2);
                stage.Window.MouseDown(four, MouseButton.Left);
                stage.Window.MouseMove(four + new Point(20, 0), RawInputModifiers.LeftMouseButton);
                stage.Window.MouseUp(four + new Point(20, 0), MouseButton.Left);
                Assert.True(dragged);
            }
            finally { NoteSurface.StartDrag = was; }
        });

        [Fact]
        public Task UnderACellThatSpansRowsTheWallDraggedIsTheCellsOwnColumn()
        {
            // "one" spans both rows, so "four" is alone in its row and stands in the second column.
            static bool Holds(NoteNode cell, string text) => cell.Descendants().Any(p => p.Kind == NodeKind.Paragraph && NoteInlines.Text(p) == text);
            static NoteNode Span(NoteNode n) => n.Kind switch
            {
                NodeKind.TableCell when Holds(n, "one") => n.With("RowSpan", "2"),
                NodeKind.TableRow => n.WithChildren([.. n.Children.Where(c => !Holds(c, "three")).Select(Span)]),
                _ => n.Children.Count == 0 ? n : n.WithChildren([.. n.Children.Select(Span)]),
            };
            return Stage.Run(Span(Note()), stage =>
            {
                stage.Surface.MovesPictures = true;
                var four = stage.At(Block(stage, "four"), 0);
                var wall = Enumerable.Range((int)four.X + 20, 200).Select(x => new Point(x, four.Y))
                    .First(p => stage.Surface.ColumnWallAt(stage.Window.TranslatePoint(p, stage.Surface)!.Value) != null);
                stage.Window.MouseDown(wall, MouseButton.Left);
                stage.Window.MouseMove(wall + new Point(40, 0), RawInputModifiers.LeftMouseButton);
                stage.Window.MouseUp(wall + new Point(40, 0), MouseButton.Left);
                Assert.Equal([100.0, 140.0], NoteTableStyle.Widths(Table(stage)));
            });
        }

        private static NoteNode Table(Stage stage) => stage.Editor.Note.Descendants().First(n => n.Kind == NodeKind.Table);

        private static int Block(Stage stage, string text) =>
            stage.Editor.Blocks.Select((b, i) => (b, i)).First(x => x.b.IsParagraph && NoteInlines.Text(x.b.Node) == text).i;

        private static Point Wall(Stage stage)
        {
            stage.Surface.MovesPictures = true;   // the mouse works on what is in the note, as on the desktop
            var (one, two) = (stage.At(Block(stage, "one"), 0), stage.At(Block(stage, "two"), 0));
            return Enumerable.Range((int)one.X + 20, (int)(two.X - one.X)).Select(x => new Point(x, one.Y))
                .First(p => stage.Surface.ColumnWallAt(stage.Window.TranslatePoint(p, stage.Surface)!.Value) != null);
        }

        [Fact]
        public Task TheMouseOverAWallShowsTheSizingPointer() => Stage.Run(Note(), stage =>
        {
            var wall = Wall(stage);
            stage.Window.MouseMove(wall);
            Assert.Equal(new Cursor(StandardCursorType.SizeWestEast).ToString(), stage.Surface.Cursor?.ToString());
            stage.Window.MouseMove(wall - new Point(30, 0));
            Assert.NotEqual(new Cursor(StandardCursorType.SizeWestEast).ToString(), stage.Surface.Cursor?.ToString());
        });

        [Fact]
        public Task DraggingTheWallBetweenTwoColumnsSizesTheFirst() => Stage.Run(Note(), stage =>
        {
            var wall = Wall(stage);   // between the text of the two cells of the first row
            stage.Window.MouseMove(wall);
            stage.Window.MouseDown(wall, MouseButton.Left);
            stage.Window.MouseMove(wall + new Point(20, 0), RawInputModifiers.LeftMouseButton);
            stage.Window.MouseMove(wall + new Point(40, 0), RawInputModifiers.LeftMouseButton);
            stage.Window.MouseUp(wall + new Point(40, 0), MouseButton.Left);
            Assert.Equal([140.0, 100.0], NoteTableStyle.Widths(Table(stage)));
            Assert.Equal("one", NoteInlines.Text(stage.Editor.Blocks[Block(stage, "one")].Node));   // the text stays as it was
            stage.Editor.Undo();
            Assert.Equal([100.0, 100.0], NoteTableStyle.Widths(Table(stage)));
        });
    }
}
