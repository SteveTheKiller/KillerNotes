using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    public sealed class TableDataPasteTests
    {
        private static TableCell Cell(string text, int down = 1, int across = 1) =>
            new(new Paragraph(new Run(text))) { RowSpan = down, ColumnSpan = across };

        /// <summary>Pastes a grid at a cell of a table with these rows, and gives each row's cells as their text, with the
        /// rows and columns a cell covers when it is more than one.</summary>
        private static string Pasted(TableCell[][] rows, TableCell at, params string[][] grid)
        {
            var group = new TableRowGroup();
            foreach (var cells in rows)
            {
                var row = new TableRow();
                foreach (var cell in cells) row.Cells.Add(cell);
                group.Rows.Add(row);
            }
            var table = new Table();
            table.RowGroups.Add(group);
            var document = new FlowDocument(table);
            document.Resources["TextBrush"] = Brushes.Black;
            document.Resources["TableHeaderBrush"] = Brushes.LightGray;
            var shell = (MainWindow)FormatterServices.GetUninitializedObject(typeof(MainWindow));
            shell.Editor = new RichTextBox(document);
            shell.FillTable(at, new List<string[]>(grid));
            return string.Join(" | ", group.Rows.Select(row => string.Join(" ", row.Cells.Select(cell =>
                (new TextRange(cell.ContentStart, cell.ContentEnd).Text.Trim() is { Length: > 0 } text ? text : "-")
                + (cell.RowSpan > 1 ? "r" + cell.RowSpan : "") + (cell.ColumnSpan > 1 ? "c" + cell.ColumnSpan : "")))));
        }

        // As KillerNotes.Engine.Tests/MergedCellTests.cs holds the Linux and Android editor to.
        [Fact]
        public void AGridPastedUnderASpanLandsInTheColumnsItIsPastedAt() => Sta.Run(() =>
        {
            TableCell b = Cell("B");
            Assert.Equal("Ar2 1 2 | 3 4", Pasted([[Cell("A", down: 2), b, Cell("C")], [Cell("D"), Cell("E")]], b, ["1", "2"], ["3", "4"]));
        });

        [Fact]
        public void AGridPastedOverAMergedCellTakesItApart() => Sta.Run(() =>
        {
            TableCell a = Cell("A", down: 2), wide = Cell("A", across: 2);
            Assert.Equal("1 2 | 3 4", Pasted([[a, Cell("B")], [Cell("C")]], a, ["1", "2"], ["3", "4"]));
            Assert.Equal("1 2 | 3 4", Pasted([[wide], [Cell("B"), Cell("C")]], wide, ["1", "2"], ["3", "4"]));
        });

        [Fact]
        public void OneRowPastedAtAMergedCellLeavesItMerged() => Sta.Run(() =>
        {
            TableCell a = Cell("A", down: 2);
            Assert.Equal("1r2 2 | C", Pasted([[a, Cell("B")], [Cell("C")]], a, ["1", "2"]));
        });

        [Fact]
        public void AMergedCellThatReachesIntoThePasteKeepsItsText() => Sta.Run(() =>
        {
            TableCell c = Cell("C");
            Assert.Equal("A B | 1 2 | 3 4", Pasted([[Cell("A"), Cell("B", down: 2)], [c]], c, ["1", "2"], ["3", "4"]));
        });

        // The second row is short, and the paste starts past its end.
        [Fact]
        public void ARowPastedPastTheEndOfAShortRowKeepsItsColumn() => Sta.Run(() =>
        {
            TableCell c = Cell("C");
            Assert.Equal("A B 1 | D - 2", Pasted([[Cell("A"), Cell("B"), c], [Cell("D")]], c, ["1"], ["2"]));
        });

        [Fact]
        public void GrowingADataPasteKeepsTheHeaderColumnAfterReopening() => Sta.Run(() =>
        {
            var table = new Table();
            table.Columns.Add(new TableColumn());
            var group = new TableRowGroup();
            group.Rows.Add(new TableRow { Cells = { new TableCell(new Paragraph(new Run("old A"))) } });
            group.Rows.Add(new TableRow { Cells = { new TableCell(new Paragraph(new Run("old B"))) } });
            table.RowGroups.Add(group);
            var document = new FlowDocument(table);
            document.Resources["TextBrush"] = Brushes.Black;
            document.Resources["TableHeaderBrush"] = Brushes.LightGray;
            TableStyle.ApplyAppearance(table, new TableAppearance { HeaderColumn = true, Pattern = TableLinePattern.Dashed, Thickness = 3 });
            var editor = new RichTextBox(document);
            var shell = (MainWindow)FormatterServices.GetUninitializedObject(typeof(MainWindow));
            shell.Editor = editor;

            shell.FillTable(group.Rows[1].Cells[0], new List<string[]> { new[] { "pasted B" }, new[] { "pasted C" }, new[] { "pasted D" } });

            Assert.Equal(4, group.Rows.Count);
            Assert.True(TableStyle.ReadAppearance(table).HeaderColumn);
            using var package = new MemoryStream();
            new TextRange(document.ContentStart, document.ContentEnd).Save(package, DataFormats.XamlPackage);
            package.Position = 0;
            var reopened = new FlowDocument();
            new TextRange(reopened.ContentStart, reopened.ContentEnd).Load(package, DataFormats.XamlPackage);
            var restored = Assert.IsType<Table>(reopened.Blocks.FirstBlock);
            Assert.True(TableStyle.ReadAppearance(restored).HeaderColumn);
            Assert.Equal(3, TableStyle.ReadAppearance(restored).Thickness);
            Assert.Equal(TableLinePattern.Dashed, TableStyle.ReadAppearance(restored).Pattern);
            Assert.Contains("pasted D", new TextRange(restored.ContentStart, restored.ContentEnd).Text);
        });
    }
}
