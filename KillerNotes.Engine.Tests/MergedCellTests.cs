using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Pasting into and copying out of a table with merged cells goes by the columns the cells are in, not by
    /// their place in the row.</summary>
    public class MergedCellTests
    {
        private static NoteNode Cell(string text) => NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run(text)));
        private static NoteNode Row(params NoteNode[] cells) => NoteNode.Create(NodeKind.TableRow, cells);

        private static NoteEditor Open(params NoteNode[] rows) => new(NoteNode.Create(NodeKind.Section,
            NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, rows)), NoteNode.Paragraph()));

        private static int BlockOf(NoteEditor e, string text) =>
            Enumerable.Range(0, e.Blocks.Count).First(i => e.Blocks[i].IsParagraph && NoteInlines.Text(e.Blocks[i].Node) == text);

        // Each row's cells as column:text, with the rows and columns a cell covers when it is more than one.
        private static string Show(NoteNode table)
        {
            var firsts = NoteTableStyle.FirstColumns(table)[0];
            return string.Join(" | ", table.Children[0].Children.Select((row, r) => string.Join(" ", row.Children.Select((cell, c) =>
                firsts[r][c] + ":" + string.Join("+", cell.Children.Select(NoteInlines.Text))
                + (cell["RowSpan"] is { } down ? "r" + down : "") + (cell["ColumnSpan"] is { } across ? "c" + across : "")))));
        }

        [Fact]
        public void AGridPastedUnderASpanLandsInTheColumnsItIsPastedAt()
        {
            var e = Open(Row(Cell("A").With("RowSpan", "2"), Cell("B"), Cell("C")), Row(Cell("D"), Cell("E")));
            e.MoveTo(new(BlockOf(e, "B"), 0));
            Assert.True(e.PasteGrid([["1", "2"], ["3", "4"]]));
            Assert.Equal("0:Ar2 1:1 2:2 | 1:3 2:4", Show(e.Note.Children[0]));
            Assert.Equal("4", NoteInlines.Text(e.Blocks[e.Caret.Block].Node));
        }

        // Every pasted cell needs one of its own, so a merged cell under more than one of them comes apart.
        [Fact]
        public void AGridPastedOverAMergedCellTakesItApart()
        {
            var e = Open(Row(Cell("A").With("RowSpan", "2"), Cell("B")), Row(Cell("C")));
            e.MoveTo(new(BlockOf(e, "A"), 0));
            Assert.True(e.PasteGrid([["1", "2"], ["3", "4"]]));
            Assert.Equal("0:1 1:2 | 0:3 1:4", Show(e.Note.Children[0]));
        }

        [Fact]
        public void AGridPastedOverAHeaderThatSpansColumnsTakesItApart()
        {
            var e = Open(Row(Cell("A").With("ColumnSpan", "2")), Row(Cell("B"), Cell("C")));
            e.MoveTo(new(BlockOf(e, "A"), 0));
            Assert.True(e.PasteGrid([["1", "2"], ["3", "4"]]));
            Assert.Equal("0:1 1:2 | 0:3 1:4", Show(e.Note.Children[0]));
        }

        [Fact]
        public void OneRowPastedAtAMergedCellLeavesItMerged()
        {
            var e = Open(Row(Cell("A").With("RowSpan", "2"), Cell("B")), Row(Cell("C")));
            e.MoveTo(new(BlockOf(e, "A"), 0));
            Assert.True(e.PasteGrid([["1", "2"]]));
            Assert.Equal("0:1r2 1:2 | 1:C", Show(e.Note.Children[0]));
        }

        // B reaches down beside the paste. It keeps its text, and the table grows by the row that is missing.
        [Fact]
        public void AMergedCellThatReachesIntoThePasteKeepsItsText()
        {
            var e = Open(Row(Cell("A"), Cell("B").With("RowSpan", "2")), Row(Cell("C")));
            e.MoveTo(new(BlockOf(e, "C"), 0));
            Assert.True(e.PasteGrid([["1", "2"], ["3", "4"]]));
            Assert.Equal("0:A 1:B | 0:1 1:2 | 0:3 1:4", Show(e.Note.Children[0]));
        }

        // Selected from the top right to the bottom left, the block still starts at its top left.
        [Fact]
        public void AGridPastedOverABlockOfCellsStartsAtItsTopLeft()
        {
            var e = Open(Row(Cell("A"), Cell("B")), Row(Cell("C"), Cell("D")));
            e.Select(new(BlockOf(e, "B"), 0), new(BlockOf(e, "C"), 1));
            Assert.True(e.PasteGrid([["1", "2"], ["3", "4"]]));
            Assert.Equal("0:1 1:2 | 0:3 1:4", Show(e.Note.Children[0]));
        }

        [Fact]
        public void ACopiedSpanEndsWithTheCopy()
        {
            var e = Open(Row(Cell("A").With("RowSpan", "2"), Cell("B"), Cell("C")), Row(Cell("D"), Cell("E").With("RowSpan", "2")), Row(Cell("F"), Cell("G")));
            e.Select(new(BlockOf(e, "A"), 0), new(BlockOf(e, "E"), 1));
            Assert.Equal("0:Ar2 1:B 2:C | 1:D 2:E", Show(e.Copy().Children[0]));
        }

        // A reaches into the copied rows from above, so C needs an empty cell before it to stay in its column.
        [Fact]
        public void ACellCopiedBesideASpanFromAboveKeepsItsColumn()
        {
            var e = Open(Row(Cell("A").With("RowSpan", "2"), Cell("B")), Row(Cell("C")), Row(Cell("D"), Cell("E")));
            e.Select(new(BlockOf(e, "C"), 0), new(BlockOf(e, "D"), 1));
            Assert.Equal("0: 1:C | 0:D 1:E", Show(e.Copy().Children[0]));
        }
    }
}
