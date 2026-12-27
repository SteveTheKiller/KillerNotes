using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>The lines and the header of a table, as they come out on the screen.</summary>
    public class TableLookTests
    {
        private static NoteNode Note(TableAppearance look, int rows = 3)
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            e.PasteGrid([.. Enumerable.Range(0, rows).Select(r => new[] { r == 0 ? "Name" : "Item " + r, r == 0 ? "What" : "Text" })], "#FF000000", look, "#FFD9D9D9");
            return e.Note;
        }

        private static unsafe uint[,] Pixels(Stage stage)
        {
            stage.Window.FocusManager!.Focus(null);   // no caret
            var picture = stage.Draw()!;
            // A folder to look at the pictures in.
            if (Environment.GetEnvironmentVariable("KN_TABLE_PNG_DIR") is { Length: > 0 } folder)
                using (var file = File.Create(Path.Combine(folder, $"table-{Interlocked.Increment(ref _saved)}.png"))) picture.Save(file, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var frame = picture.Lock();
            var pixels = new uint[frame.Size.Width, frame.Size.Height];
            for (int y = 0; y < frame.Size.Height; y++)
            {
                var row = new ReadOnlySpan<uint>((void*)(frame.Address + y * frame.RowBytes), frame.Size.Width);
                for (int x = 0; x < frame.Size.Width; x++) pixels[x, y] = row[x] & 0xFFFFFF;
            }
            return pixels;
        }

        private static int _saved;

        // The column of pixels that has the table's left line in it.
        private static int LeftLine(Stage stage) => (int)stage.Surface.Page.Left;

        private static string Down(uint[,] pixels, int x, int from, int count) =>
            string.Concat(Enumerable.Range(from, count).Select(y => pixels[x, y] == 0 ? '#' : pixels[x, y] == 0xFFFFFF ? '.' : '?'));

        private static int Top(uint[,] pixels, int x) => Enumerable.Range(0, pixels.GetLength(1)).First(y => pixels[x, y] != 0xFFFFFF);

        [Theory]
        [InlineData("Solid", "################")]
        [InlineData("Dotted", "#.#.#.#.#.#.#.#.")]
        [InlineData("Dashed", "####....####....")]
        public Task ALineIsDrawnInItsPattern(string pattern, string expected) => Stage.Run(Note(new() { Pattern = Enum.Parse<TableLinePattern>(pattern) }), stage =>
        {
            var pixels = Pixels(stage);
            int x = LeftLine(stage);
            // The corner can be in the middle of a dash.
            Assert.Contains(expected, Down(pixels, x, Top(pixels, x), 24));
        });

        [Theory]
        [InlineData("Dotted")]
        [InlineData("Dashed")]
        public Task ThePatternScrollsWithTheTable(string pattern) => Stage.Run(Note(new() { Pattern = Enum.Parse<TableLinePattern>(pattern) }, 60), stage =>
        {
            int x = LeftLine(stage);
            var before = Pixels(stage);
            stage.Surface.Offset = new(0, 101);
            var after = Pixels(stage);
            Assert.Equal(Down(before, x, 151, 64), Down(after, x, 50, 64));
        });

        [Fact]
        public Task AHeaderHasItsShadeAndTheRowUnderItHasNone() => Stage.Run(Note(new() { HeaderRow = true }), stage =>
        {
            uint Ground(int block)
            {
                var pixels = Pixels(stage);
                var at = stage.InWindow(new(stage.Surface.CaretRect(new(block, 0)).X - 3, stage.Surface.CaretRect(new(block, 0)).Center.Y));
                return pixels[(int)at.X, (int)at.Y];
            }
            Assert.NotEqual(0xFFFFFFu, Ground(1));
            Assert.Equal(0xFFFFFFu, Ground(3));
            stage.Surface.TableHeader = Brushes.Lime;
            Assert.Equal(0x00FF00u, Ground(1));
        });

        [Fact]
        public Task ADarkThemeDrawsTheLinesInItsOwnColor() => Stage.Run(Note(new() { HeaderRow = true, Pattern = TableLinePattern.Dashed }), stage =>
        {
            stage.Window.Background = Brushes.Black;
            stage.Surface.Foreground = Brushes.White;
            var pixels = Pixels(stage);
            Assert.Contains(0xFFFFFFu, Enumerable.Range(0, 100).Select(y => pixels[LeftLine(stage), y]));
        });

        [Fact]
        public Task APreviewIsShownAndNotKept() => Stage.Run(Note(new()), stage =>
        {
            var note = stage.Editor.Note;
            stage.Editor.MoveTo(new(1, 0));
            double before = stage.Surface.CaretRect(new(3, 0)).Y;
            stage.Surface.Preview(stage.Editor.WithCaretTable(NoteTableStyle.Apply(stage.Editor.CaretTable!, new() { Spacing = TableSpacing.Roomy })));
            stage.Draw();
            Assert.Equal(before + 15, stage.Surface.CaretRect(new(3, 0)).Y);   // 5 above and below in the first row, and 5 above here
            Assert.Same(note, stage.Editor.Note);
            stage.Surface.Preview(null);
            stage.Draw();
            Assert.Equal(before, stage.Surface.CaretRect(new(3, 0)).Y);
        });

        /// <summary>A chosen cell is shaded to its edges, also beside a table it holds.</summary>
        [Fact]
        public Task AChosenCellIsShadedAroundATableInsideIt()
        {
            static NoteNode Cell(params NoteNode[] blocks) => NoteNode.Create(NodeKind.TableCell, blocks).With("Padding", "12,8,12,8");
            static NoteNode Line(string text) => NoteNode.Paragraph(NoteNode.Run(text)).With("Margin", "0,0,0,0");
            static NoteNode Table(params NoteNode[] rows) => NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, rows)).With("Margin", "0,0,0,0");
            static NoteNode Row(params NoteNode[] cells) => NoteNode.Create(NodeKind.TableRow, cells);
            var note = NoteNode.Create(NodeKind.Section,
                Table(Row(Cell(Line("a")), Cell(Line("b"))), Row(Cell(Table(Row(Cell(Line("in"))))), Cell(Line("d"))), Row(Cell(Line("e")), Cell(Line("f")))),
                NoteNode.Paragraph());
            return Stage.Run(note, stage =>
            {
                int Block(string text) => Enumerable.Range(0, stage.Editor.Blocks.Count).First(i => stage.Editor.Blocks[i].IsParagraph && NoteInlines.Text(stage.Editor.Blocks[i].Node) == text);
                stage.Editor.Select(new(Block("a"), 0), new(Block("e"), 1));
                var pixels = Pixels(stage);
                // Five pixels into the outer cell, left of what it holds.
                double x = stage.Surface.CaretRect(new(Block("a"), 0)).X - 7;
                uint At(string beside)
                {
                    var at = stage.InWindow(new(x, stage.Surface.CaretRect(new(Block(beside), 0)).Center.Y));
                    return pixels[(int)at.X, (int)at.Y];
                }
                Assert.NotEqual(0xFFFFFFu, At("a"));
                Assert.Equal(At("a"), At("in"));
            });
        }

        [Fact]
        public Task ColumnsFitTheLongestLineInThem() => Stage.Run(Note(new()), stage =>
        {
            stage.Editor.MoveTo(default);   // the table took the place of the empty line
            stage.Editor.Insert("A name that is a good deal longer than the others are ");
            double[] widths = stage.Surface.FitColumns(stage.Editor.CaretTable!);
            stage.Editor.SetCaretTable(NoteTableStyle.WithWidths(stage.Editor.CaretTable!, widths));
            stage.Draw();
            Assert.True(widths[0] > widths[1] * 3, string.Join(" ", widths));
            // All of it is on one row, and there is no room to spare.
            var (start, end) = (stage.Surface.CaretRect(default), stage.Surface.CaretRect(new(0, stage.Editor.Blocks[0].Length)));
            Assert.Equal(start.Y, end.Y);
            Assert.InRange(widths[0] - (end.X - start.X), 12, 24);
        });
    }
}
