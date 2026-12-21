using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Ctrl+Shift+V pastes the clipboard's text alone: no formatting of its own, the look of the line it lands
    /// in, its lines as lines, as on Linux. The box is never shown.</summary>
    public class PlainPasteTests
    {
        [Fact]
        public void PlainTextTakesTheLookOfItsLine() => Sta.Run(() =>
        {
            var line = new Paragraph(new Run("start ") { FontStyle = FontStyles.Italic });
            var box = new RichTextBox(new FlowDocument(line));
            box.CaretPosition = line.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);

            MainWindow.PastePlainInto(box, "first line\r\nsecond line");

            var paragraphs = box.Document.Blocks.OfType<Paragraph>().ToList();
            Assert.Equal("start first line", new TextRange(paragraphs[0].ContentStart, paragraphs[0].ContentEnd).Text);
            Assert.Contains(paragraphs, p => new TextRange(p.ContentStart, p.ContentEnd).Text == "second line");
            var pasted = new TextRange(paragraphs[0].ContentStart, paragraphs[0].ContentEnd);
            Assert.Equal(FontStyles.Italic, pasted.GetPropertyValue(TextElement.FontStyleProperty));
            Assert.Equal(FontWeights.Normal, pasted.GetPropertyValue(TextElement.FontWeightProperty));
        });

        [Fact]
        public void ItReplacesTheSelection() => Sta.Run(() =>
        {
            var line = new Paragraph(new Run("keep this, drop that"));
            var box = new RichTextBox(new FlowDocument(line));
            var start = line.ContentStart.GetPositionAtOffset("keep this, ".Length + 1)!;
            box.Selection.Select(start, line.ContentEnd);

            MainWindow.PastePlainInto(box, "and this");

            Assert.Equal("keep this, and this", new TextRange(line.ContentStart, line.ContentEnd).Text);
        });
    }
}
