using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>A code block in the Markdown preview is as many lines as its code: the newline that ends the last line
    /// is not one more, empty line. Windows reads the same HTML (KillerNotes.Tests/PreviewCodeBlockTests.cs).</summary>
    public sealed class PreviewCodeBlockTests
    {
        private static NoteNode Code(string markdown) =>
            PreviewDocument.Render(markdown).Descendants().First(n => n.Kind == NodeKind.Paragraph && n["FontFamily"] != null && n["Padding"] != null);

        [Fact]
        public void OneLineOfCodeIsOneLine() =>
            Assert.DoesNotContain(Code("```\nx = 1\n```").Children, n => n.Kind == NodeKind.LineBreak);

        [Fact]
        public void TwoLinesOfCodeKeepTheBreakBetweenThem()
        {
            var code = Code("```\nx = 1\ny = 2\n```");
            Assert.Single(code.Children, n => n.Kind == NodeKind.LineBreak);
            Assert.Equal(NodeKind.Run, code.Children[^1].Kind);
        }

        [Fact]
        public void CodeThatEndsInALinkIsOneLineToo() =>
            Assert.DoesNotContain(Code("<pre><a href=\"https://example.com\">x = 1\n</a></pre>").Descendants(), n => n.Kind == NodeKind.LineBreak);

        [Fact]
        public void AnEmptyLineInsideTheCodeStays() =>
            Assert.Equal(2, Code("```\nx = 1\n\ny = 2\n```").Children.Count(n => n.Kind == NodeKind.LineBreak));
    }
}
