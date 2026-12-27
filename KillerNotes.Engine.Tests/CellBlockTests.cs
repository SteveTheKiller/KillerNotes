using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>With a block of cells selected, a command does its work in those cells. The cells that come in between in
    /// reading order stay as they were.</summary>
    public class CellBlockTests
    {
        private static NoteNode Cell(string text) => NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph(NoteNode.Run(text)));
        private static NoteNode Row(params NoteNode[] cells) => NoteNode.Create(NodeKind.TableRow, cells);
        private static NoteEditor Open(params NoteNode[] rows) =>
            new(NoteNode.Create(NodeKind.Section, NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, rows)), NoteNode.Paragraph(NoteNode.Run("after"))));

        private static int Block(NoteEditor e, string text) => Enumerable.Range(0, e.Blocks.Count).First(i => e.Blocks[i].IsParagraph && NoteInlines.Text(e.Blocks[i].Node).EndsWith(text));

        /// <summary>a b over c d over e f, with the left column chosen.</summary>
        private static NoteEditor LeftColumn()
        {
            var e = Open(Row(Cell("a"), Cell("b")), Row(Cell("c"), Cell("d")), Row(Cell("e"), Cell("f")));
            e.Select(new(Block(e, "a"), 0), new(Block(e, "e"), 1));
            return e;
        }

        private static string Where(NoteEditor e, Func<int, bool> has) =>
            string.Concat("abcdef".Where(c => has(Block(e, c.ToString()))));

        private static bool Runs(NoteEditor e, int block, string property, string value) =>
            NoteInlines.Runs(e.Blocks[block].Node.Children).All(r => r[property] == value);

        [Fact]
        public void BoldGoesToTheChosenCells()
        {
            var e = LeftColumn();
            Assert.True(e.ToggleBold());
            Assert.Equal("ace", Where(e, b => Runs(e, b, "FontWeight", "Bold")));
            Assert.True(e.FormatAcross("FontWeight", out string? shown));
            Assert.Equal("Bold", shown);
            e.ToggleBold();
            Assert.Equal("", Where(e, b => Runs(e, b, "FontWeight", "Bold")));
        }

        /// <summary>A cell is chosen whole, wherever in it the selection began or ended.</summary>
        [Fact]
        public void ACellIsFormattedWhole()
        {
            var e = Open(Row(Cell("first a"), Cell("b")), Row(Cell("c"), Cell("d")));
            e.Select(new(Block(e, "first a"), 3), new(Block(e, "c"), 0));
            e.SetFormat("Foreground", "#FFDD504B");
            Assert.True(Runs(e, Block(e, "first a"), "Foreground", "#FFDD504B"));
            Assert.True(Runs(e, Block(e, "c"), "Foreground", "#FFDD504B"));
            Assert.False(Runs(e, Block(e, "b"), "Foreground", "#FFDD504B"));
        }

        [Fact]
        public void AlignmentIndentHeadingsChecksAndListsGoToTheChosenCells()
        {
            var e = LeftColumn();
            e.SetParagraphFormat("TextAlignment", "Center");
            Assert.Equal("ace", Where(e, b => e.Blocks[b].Node["TextAlignment"] == "Center"));
            e = LeftColumn();
            e.IndentLines(false, _ => false);
            Assert.Equal("ace", Where(e, b => e.Blocks[b].Node["Margin"] != null));
            e = LeftColumn();
            e.SetHeading(1);
            Assert.Equal("ace", Where(e, b => e.HeadingAt(b) == 1));
            e = LeftColumn();
            e.ToggleChecklist();
            Assert.Equal("ace", Where(e, b => NoteInlines.Text(e.Blocks[b].Node)[0] == NoteEditor.EmptyBox));
            e = LeftColumn();
            e.ToggleList("Disc");
            Assert.Equal("ace", Where(e, b => NoteTree.DepthOf(e.Note, e.Blocks[b].Path, NodeKind.ListItem) > 0));
            e.ToggleList("Disc");
            Assert.Equal("", Where(e, b => NoteTree.DepthOf(e.Note, e.Blocks[b].Path, NodeKind.ListItem) > 0));
        }

        /// <summary>A merged cell that reaches into the block comes along whole, and so does what is under and over it.</summary>
        [Fact]
        public void AMergedCellWidensTheBlock()
        {
            var e = Open(Row(Cell("a"), Cell("b"), Cell("c")), Row(Cell("d").With("ColumnSpan", "2"), Cell("e")), Row(Cell("f"), Cell("g"), Cell("h")));
            e.Select(new(Block(e, "a"), 0), new(Block(e, "f"), 1));
            var block = e.CellBlock!.Value;
            Assert.Equal((0, 2, 0, 1), (block.Top, block.Bottom, block.Left, block.Right));
            Assert.True(e.InCellBlock(block, Block(e, "b")));
            Assert.False(e.InCellBlock(block, Block(e, "e")));
            var rows = e.Copy().Children[0].Children[0].Children;
            Assert.All(rows, row => Assert.Equal(2, row.Children.Sum(NoteTableStyle.Span)));
        }
    }
}
