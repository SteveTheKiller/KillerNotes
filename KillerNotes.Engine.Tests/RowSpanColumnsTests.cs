using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>A cell that spans rows keeps its columns in the rows below, within its group, as WPF places it. The column
    /// count, and the block of cells a selection takes, go by where the cells really are.</summary>
    public class RowSpanColumnsTests
    {
        private static NoteNode Cell(string text) => NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run(text)));

        // A spans two rows; the row under it holds the given cells.
        private static NoteNode Table(params string[] below) => NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
            NoteNode.Create(NodeKind.TableRow, Cell("A").With("RowSpan", "2"), Cell("B")),
            NoteNode.Create(NodeKind.TableRow, [.. below.Select(Cell)])));

        [Fact]
        public void TheRowUnderASpanStartsBesideIt() => Assert.Equal([1, 2], NoteTableStyle.FirstColumns(Table("C", "D"))[0][1]);

        [Fact]
        public void ARowPushedPastTheFirstOneWidensTheTable() => Assert.Equal(3, NoteTableStyle.ColumnCount(Table("C", "D")));

        [Fact]
        public void ASpanEndsWithItsRows()
        {
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                NoteNode.Create(NodeKind.TableRow, Cell("A").With("RowSpan", "2"), Cell("B")),
                NoteNode.Create(NodeKind.TableRow, Cell("C")),
                NoteNode.Create(NodeKind.TableRow, Cell("D"), Cell("E"))));
            Assert.Equal([0, 1], NoteTableStyle.FirstColumns(table)[0][2]);
        }

        [Fact]
        public void ASelectionFromTheSpanToTheCellBesideItTakesBothColumns()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, Table("C"), NoteNode.Paragraph()));
            int Block(string text) => Enumerable.Range(0, e.Blocks.Count).First(i => e.Blocks[i].IsParagraph && NoteInlines.Text(e.Blocks[i].Node) == text);
            e.Select(new(Block("A"), 0), new(Block("C"), 1));
            var block = e.CellBlock!.Value;
            Assert.Equal((0, 1, 0, 1), (block.Top, block.Bottom, block.Left, block.Right));
            Assert.True(e.InCellBlock(block, Block("B")));
        }

        [Fact]
        public void ASpanTwoColumnsWideHoldsBothBelow()
        {
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                NoteNode.Create(NodeKind.TableRow, Cell("A").With("RowSpan", "2").With("ColumnSpan", "2"), Cell("B")),
                NoteNode.Create(NodeKind.TableRow, Cell("C"))));
            Assert.Equal([2], NoteTableStyle.FirstColumns(table)[0][1]);
        }

        [Fact]
        public void OverlappingSpansPushACellPastBoth()
        {
            // A holds column 0 for three rows, B column 1 for two; C, in the second row, starts after both.
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup,
                NoteNode.Create(NodeKind.TableRow, Cell("A").With("RowSpan", "3"), Cell("B").With("RowSpan", "2")),
                NoteNode.Create(NodeKind.TableRow, Cell("C")),
                NoteNode.Create(NodeKind.TableRow, Cell("D"))));
            var firsts = NoteTableStyle.FirstColumns(table)[0];
            Assert.Equal([2], firsts[1]);
            Assert.Equal([1], firsts[2]);
        }

        [Fact]
        public void ASpanStopsAtTheEndOfItsGroup()
        {
            var table = NoteNode.Create(NodeKind.Table,
                NoteNode.Create(NodeKind.TableRowGroup, NoteNode.Create(NodeKind.TableRow, Cell("A").With("RowSpan", "5"), Cell("B"))),
                NoteNode.Create(NodeKind.TableRowGroup, NoteNode.Create(NodeKind.TableRow, Cell("C"), Cell("D"))));
            Assert.Equal([0, 1], NoteTableStyle.FirstColumns(table)[1][0]);
        }

        [Fact]
        public void APictureDroppedInACellBesideTheSpanWidensThatCellsColumn()
        {
            var picture = NoteFloat.Placed(NoteFloat.Around(NoteNode.Image(new NotePicture([1, 2, 3], "png")).With("Width", "100")), right: true, 0, 100);
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("x"), picture), Table("C"), NoteNode.Paragraph()));
            int c = Enumerable.Range(0, e.Blocks.Count).First(i => e.Blocks[i].IsParagraph && NoteInlines.Text(e.Blocks[i].Node) == "C");
            var moved = e.PutInCell(new(0, 1), c, 100)!;
            Assert.True(e.Take(moved));
            // C sits in the second column, beside A; the first column, A's, keeps its width.
            Assert.Equal([null, 100 + NoteFloat.CellRoom], NoteTableStyle.Widths(e.Note.Children[1]));
        }
    }
}
