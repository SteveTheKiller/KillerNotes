using System.Linq;
using System.Windows.Documents;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// A table inserted with the caret in a list goes right after that list, where Linux puts it (the engine inserts after
    /// the caret's top-level block). Windows used to add it at the very end of the note. Nothing is shown on screen.
    /// </summary>
    public class TableInListPlacementTests
    {
        [Fact]
        public void ATableInsertedInAListGoesRightAfterTheList() => Sta.Run(() =>
        {
            var item = new Paragraph(new Run("an item"));
            var list = new List(new ListItem(item));
            var after = new Paragraph(new Run("the line after the list"));
            var doc = new FlowDocument();
            doc.Blocks.Add(new Paragraph(new Run("first")));
            doc.Blocks.Add(list);
            doc.Blocks.Add(after);
            var table = new Table();

            MainWindow.PlaceTable(doc, item, table);

            Assert.Same(table, list.NextBlock);
            Assert.Same(after, table.NextBlock);
        });

        [Fact]
        public void ATableInsertedOnALineGoesRightAfterIt() => Sta.Run(() =>
        {
            var line = new Paragraph(new Run("a line"));
            var doc = new FlowDocument(line);
            doc.Blocks.Add(new Paragraph(new Run("the next line")));
            var table = new Table();

            MainWindow.PlaceTable(doc, line, table);

            Assert.Same(table, line.NextBlock);
        });

        [Fact]
        public void WithNoCaretLineTheTableGoesAtTheEnd() => Sta.Run(() =>
        {
            var doc = new FlowDocument(new Paragraph(new Run("only")));
            var table = new Table();

            MainWindow.PlaceTable(doc, null, table);

            Assert.Same(table, doc.Blocks.LastBlock);
        });
    }
}
