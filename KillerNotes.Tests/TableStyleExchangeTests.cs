using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Linux and the phone store a table through the engine and Windows through WPF. Each has to read the
    /// look the other one saved, from a real note package.</summary>
    public sealed class TableStyleExchangeTests
    {
        public static IEnumerable<object[]> Looks()
        {
            foreach (TableLines lines in Enum.GetValues(typeof(TableLines)))
                foreach (TableLinePattern pattern in Enum.GetValues(typeof(TableLinePattern)))
                    yield return new object[] { new TableAppearance { Lines = lines, Pattern = pattern }.ToSetting() };
            foreach (TableSpacing spacing in Enum.GetValues(typeof(TableSpacing)))
                for (int header = 0; header < 4; header++)
                    yield return new object[] { new TableAppearance { Pattern = TableLinePattern.Dashed, Thickness = 3, Spacing = spacing,
                        HeaderRow = (header & 1) != 0, HeaderColumn = (header & 2) != 0 }.ToSetting() };
        }

        private static FlowDocument Themed(params Block[] blocks)
        {
            var doc = new FlowDocument();
            doc.Resources["TextBrush"] = Brushes.Black;
            doc.Resources["TableHeaderBrush"] = Brushes.LightGray;
            doc.Blocks.AddRange(blocks);
            return doc;
        }

        private static Table Opened(byte[] package)
        {
            var doc = Themed();
            using var stream = new MemoryStream(package);
            new TextRange(doc.ContentStart, doc.ContentEnd).Load(stream, DataFormats.XamlPackage);
            return doc.Blocks.OfType<Table>().Single();
        }

        private static byte[] Saved(FlowDocument doc)
        {
            using var stream = new MemoryStream();
            new TextRange(doc.ContentStart, doc.ContentEnd).Save(stream, DataFormats.XamlPackage);
            return stream.ToArray();
        }

        private static Table Plain()
        {
            static TableRow Row(string a, string b) => new() { Cells = { new TableCell(new Paragraph(new Run(a))), new TableCell(new Paragraph(new Run(b))) } };
            return new Table { CellSpacing = 0, Columns = { new TableColumn(), new TableColumn() }, RowGroups = { new TableRowGroup { Rows = { Row("a", "b"), Row("c", "d") } } } };
        }

        private static NoteNode TableIn(NoteNode note) => note.Descendants().Single(n => n.Kind == NodeKind.Table);

        [Theory]
        [MemberData(nameof(Looks))]
        public void WindowsReadsWhatTheEngineSaved(string setting) => Sta.Run(() =>
        {
            var look = TableAppearance.FromSetting(setting);
            var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("above"))));
            editor.InsertTable(2, 2, "#FF112233", look, "#FF445566");

            var table = Opened(NotePackage.Write(editor.Note));

            Assert.Equal(NoteTableStyle.Read(editor.CaretTable!).ToSetting(), TableStyle.ReadAppearance(table).ToSetting());
            TableStyle.RestoreGridBrushes(table);   // what opening a note does
            Assert.Equal(NoteTableStyle.Read(editor.CaretTable!).ToSetting(), TableStyle.ReadAppearance(table).ToSetting());
        });

        [Theory]
        [MemberData(nameof(Looks))]
        public void TheEngineReadsWhatWindowsSaved(string setting) => Sta.Run(() =>
        {
            var table = Plain();
            var doc = Themed(table, new Paragraph());
            TableStyle.ApplyAppearance(table, TableAppearance.FromSetting(setting));

            var read = TableIn(NotePackage.Read(Saved(doc)));

            Assert.Equal(TableStyle.ReadAppearance(table).ToSetting(), NoteTableStyle.Read(read).ToSetting());
        });

        /// <summary>The same look put on the same table by both has the same edges, padding and weights in WPF.</summary>
        [Theory]
        [MemberData(nameof(Looks))]
        public void BothMakeTheSameTable(string setting) => Sta.Run(() =>
        {
            var look = TableAppearance.FromSetting(setting);
            var before = Plain();
            var note = NotePackage.Read(Saved(Themed(before, new Paragraph())));
            note = note.WithChildren([.. note.Children.Select(n => n.Kind == NodeKind.Table ? NoteTableStyle.Apply(n, look) : n)]);
            TableStyle.ApplyAppearance(before, look);

            var (ours, theirs) = (Opened(NotePackage.Write(note)), before);

            Assert.Equal(theirs.BorderThickness, ours.BorderThickness);
            foreach (var (a, b) in theirs.RowGroups[0].Rows.SelectMany(r => r.Cells).Zip(ours.RowGroups[0].Rows.SelectMany(r => r.Cells), (a, b) => (a, b)))
            {
                Assert.Equal(a.BorderThickness, b.BorderThickness);
                Assert.Equal(a.Padding, b.Padding);
                Assert.Equal(((Paragraph)a.Blocks.FirstBlock).Inlines.FirstInline.FontWeight, ((Paragraph)b.Blocks.FirstBlock).Inlines.FirstInline.FontWeight);
            }
        });

        [Fact]
        public void ColumnWidthsGoBothWays() => Sta.Run(() =>
        {
            var editor = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            editor.InsertTable(1, 3);
            editor.SetCaretTable(NoteTableStyle.WithColumnWidth(editor.CaretTable!, 1, 200, 800));
            var table = Opened(NotePackage.Write(editor.Note));
            Assert.Equal(new[] { 300.0, 200.0, 300.0 }, table.Columns.Select(c => c.Width.Value));
            Assert.All(table.Columns, c => Assert.True(c.Width.IsAbsolute));

            var windows = Plain();
            TableStyle.SetColumnWidth(windows, 0, 150, 500);
            var read = TableIn(NotePackage.Read(Saved(Themed(windows, new Paragraph()))));
            Assert.Equal(windows.Columns.Select(c => (double?)c.Width.Value), NoteTableStyle.Widths(read));
        });
    }
}
