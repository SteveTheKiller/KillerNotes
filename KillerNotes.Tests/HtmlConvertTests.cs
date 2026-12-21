using System.Linq;
using System.Windows.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// HtmlConvert reads an HTML note for the preview pane. It is a reader for the structure a note
    /// carries, so these check what the reader makes of tricky markup, not how it is spaced.
    /// </summary>
    public sealed class HtmlConvertTests
    {
        /// <summary>A code block in the preview is as many lines as its code: the newline that ends the last line is
        /// not one more, empty line. Linux reads the same HTML (KillerNotes.Linux.Tests/PreviewCodeBlockTests.cs).</summary>
        [Fact]
        public void OneLineOfCodeInThePreviewIsOneLine() => Sta.Run(() =>
        {
            var doc = PreviewDocument.Render("```\nx = 1\n```\n\nafter", 14);
            var code = doc.Blocks.OfType<Paragraph>().First(p => p.Padding.Top > 0);
            Assert.IsNotType<LineBreak>(code.Inlines.LastInline);

            // Laid out as the preview lays it out, nowhere on screen: the block ends on the line it starts on.
            var view = new System.Windows.Controls.FlowDocumentScrollViewer { Document = doc, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled };
            view.Measure(new System.Windows.Size(400, 400));
            view.Arrange(new System.Windows.Rect(0, 0, 400, 400));
            view.UpdateLayout();
            var (start, end) = (code.ContentStart.GetCharacterRect(LogicalDirection.Forward), code.ContentEnd.GetCharacterRect(LogicalDirection.Backward));
            Assert.Equal(start.Top, end.Top, 1);
        });

        [Fact]
        public void TwoLinesOfCodeKeepTheBreakBetweenThem() => Sta.Run(() =>
        {
            var code = PreviewDocument.Render("```\nx = 1\ny = 2\n```", 14).Blocks.OfType<Paragraph>().First(p => p.Padding.Top > 0);
            Assert.Single(code.Inlines.OfType<LineBreak>());
            Assert.IsType<Run>(code.Inlines.LastInline);
        });

        [Fact]
        public void AnHtmlRuleIsARuleToEveryReader() => Sta.Run(() =>
        {
            var doc = HtmlConvert.ToDocument("<p>above</p><hr><p>below</p>", 14);

            string markdown = MarkdownWriter.FromDocument(doc, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kn-rule.md"), null).Markdown;

            Assert.Contains("---", markdown);
        });

        [Fact]
        public void ALinkTakesItsHrefNotAnAttributeThatEndsInHref() => Sta.Run(() =>
        {
            var doc = HtmlConvert.ToDocument("<a data-href=\"https://other.example/\" href=\"https://shown.example/\">label</a>", 14);

            var link = doc.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines.OfType<Hyperlink>()).Single();

            Assert.Equal("shown.example", link.NavigateUri.Host);
        });

        [Fact]
        public void AListStartsAtItsStartNotAtADataStart() => Sta.Run(() =>
        {
            var doc = HtmlConvert.ToDocument("<ol data-start=\"9\" start=\"3\"><li>x</li></ol>", 14);

            Assert.Equal(3, doc.Blocks.OfType<List>().Single().StartIndex);
        });

        [Fact]
        public void ALessThanSignBeforeASpaceIsText() => Sta.Run(() =>
        {
            var doc = HtmlConvert.ToDocument("<p>if x &lt; y and y > 3 then</p><p>or x < y and y > 3</p>", 14);

            string text = new TextRange(doc.ContentStart, doc.ContentEnd).Text;

            Assert.Contains("if x < y and y > 3 then", text);
            Assert.Contains("or x < y and y > 3", text);
        });

        [Fact]
        public void AnEmbedWithNoClosingTagKeepsTheTextAfterIt() => Sta.Run(() =>
        {
            var doc = HtmlConvert.ToDocument("<p>before</p><embed src=\"x.swf\"><p>after</p><frame src=\"y\"><p>last</p>", 14);

            string text = new TextRange(doc.ContentStart, doc.ContentEnd).Text;

            Assert.Contains("before", text);
            Assert.Contains("after", text);
            Assert.Contains("last", text);
        });
    }
}
