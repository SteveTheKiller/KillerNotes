using KillerNotes.Documents;
using KillerNotes.Screens;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>Markdown that becomes a stored note has code as one paragraph, the way the Windows app stores it.</summary>
    public sealed class MarkdownToKeepTests
    {
        private const string Code = "```\nfirst\nsecond\n```";

        [Fact]
        public void CodeIsOneParagraphWithItsFontAndItsLines()
        {
            var block = Assert.Single(MarkdownView.ToNote(Code, toKeep: true).Children);
            Assert.Equal(NodeKind.Paragraph, block.Kind);
            Assert.Equal("Consolas", block["FontFamily"]);
            Assert.Equal([NodeKind.Run, NodeKind.LineBreak, NodeKind.Run], block.Children.Select(c => c.Kind));
        }

        [Fact]
        public void CodeInsideAQuoteIsAParagraphToo()
        {
            var quote = Assert.Single(MarkdownView.ToNote("> ```\n> first\n> ```", toKeep: true).Children);
            Assert.Equal(NodeKind.Section, quote.Kind);
            Assert.Equal(NodeKind.Paragraph, Assert.Single(quote.Children).Kind);
        }

        [Fact]
        public void OnlyLookedAtItStaysABox() =>
            Assert.Equal(NodeKind.Section, Assert.Single(MarkdownView.ToNote(Code).Children).Kind);
    }
}
