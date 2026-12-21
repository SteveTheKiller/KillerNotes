using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// A paste from a web page keeps what the text is (headings, lists, bold, italic, links, code, quotes, real tables)
    /// and drops how the page looked (fonts, colors, backgrounds, sizes, layout boxes and layout tables). Both ports run
    /// the same cleanup (WebPaste.cs), so a paste comes out the same on Windows and Linux. The pages are real clipboard
    /// copies (Fixtures/WebPaste/SOURCES.txt). This file is shared: the Linux tests compile it too.
    /// </summary>
    public class WebPasteTests
    {
        private static string Fixture(string name) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "WebPaste", name + ".html"));

        private static NoteNode Paste(string name) => WebPaste.ToNote(Fixture(name));

        private static string TextOf(NoteNode node) => node.Kind switch
        {
            NodeKind.Run => node.Text ?? "",
            NodeKind.LineBreak => "\n",
            _ => string.Concat(node.Children.Select(TextOf)),
        };

        private static IEnumerable<NoteNode> All(NoteNode note) => note.Descendants();
        private static IEnumerable<NoteNode> Paragraphs(NoteNode note) => All(note).Where(n => n.Kind == NodeKind.Paragraph);
        private static bool IsHeading(NoteNode paragraph) => paragraph["FontWeight"] == "Bold" && paragraph["FontSize"] != null;
        private static NoteNode? Link(NoteNode note, string text) => All(note).FirstOrDefault(n => n.Kind == NodeKind.Hyperlink && TextOf(n) == text);

        // Nothing of the page's own look comes along: no colors or grounds, and none of its fonts.
        private static void HasNoPageLook(NoteNode note)
        {
            foreach (var node in All(note))
                foreach (var attribute in node.Attributes)
                {
                    string name = attribute.Key.LocalName, value = attribute.Value;
                    Assert.False(name is "Foreground" or "Background", $"{node.Kind} keeps the page's {name} {value}");
                    Assert.DoesNotContain("rgb(", value);
                    foreach (string font in new[] { "Inter", "Georgia", "Verdana", "Mona Sans", "JetBrains", "Seravek" })
                        Assert.DoesNotContain(font, value);
                }
        }

        [Fact]
        public void ADocsPageKeepsItsHeadingsCodeLinksAndList()
        {
            var note = Paste("docs");
            HasNoPageLook(note);
            var title = Paragraphs(note).First();
            Assert.True(IsHeading(title));
            Assert.Equal("<table> HTML table element", TextOf(title));
            Assert.Contains(All(title), n => n.Kind == NodeKind.Run && n.Text == "<table>" && n["FontFamily"] != null);
            Assert.Contains("represents tabular data\u2014that is,", TextOf(note));
            Assert.Equal("https://developer.mozilla.org/en-US/docs/Web/HTML", Link(note, "HTML")?["NavigateUri"]);
            Assert.Contains(Paragraphs(note), p => IsHeading(p) && TextOf(p) == "In this article");
            var list = Assert.Single(All(note), n => n.Kind == NodeKind.List);
            Assert.Equal(9, list.Children.Count(c => c.Kind == NodeKind.ListItem));
        }

        [Fact]
        public void AReadmeKeepsItsHeadingsCodeItalicsAndLinks()
        {
            var note = Paste("readme");
            HasNoPageLook(note);
            Assert.Contains(Paragraphs(note), p => IsHeading(p) && TextOf(p) == "Syntax highlighting");
            Assert.Contains(Paragraphs(note), p => IsHeading(p) && TextOf(p) == "Git integration");
            Assert.Contains(All(note), n => n.Kind == NodeKind.Run && n.Text == "git" && n["FontFamily"] != null);
            Assert.Contains(All(note), n => n.Kind == NodeKind.Run && n.Text == "cat(1)" && n["FontStyle"] == "Italic");
            Assert.Equal("https://github.com/sharkdp/bat#installation", Link(note, "Installation")?["NavigateUri"]);
            Assert.Contains("Русский", TextOf(note));
        }

        [Fact]
        public void ANewsStoryKeepsItsParagraphsHeadingItalicsAndLinks()
        {
            var note = Paste("news");
            HasNoPageLook(note);
            Assert.Contains(Paragraphs(note), p => IsHeading(p) && TextOf(p) == "A heading in bold");
            Assert.Contains(All(note), n => n.Kind == NodeKind.Run && n.Text == "This story first ran in " && n["FontStyle"] == "Italic");
            Assert.Equal("https://en.wikipedia.org/wiki/Brazilian_Health_Regulatory_Agency", Link(note, "a second link")?["NavigateUri"]);
            Assert.Contains(Paragraphs(note), p => TextOf(p) == "The first part of the second paragraph.\n\nThe second part of the second paragraph.");
            Assert.Contains(Paragraphs(note), p => TextOf(p) == "The fifth paragraph.");
        }

        // A page laid out with tables: its words and links come along, its tables do not.
        [Fact]
        public void APageLaidOutWithTablesComesWithoutTheTables()
        {
            var note = Paste("layout");
            HasNoPageLook(note);
            Assert.DoesNotContain(All(note), n => n.Kind == NodeKind.Table);
            Assert.Equal("http://ycombinator.com/", Link(note, "Y Combinator")?["NavigateUri"]);
            foreach (string comment in new[] { "The first comment.", "The second comment.", "The third comment." })
                Assert.Contains(Paragraphs(note), p => TextOf(p) == comment);
            Assert.Contains("Hacker News", TextOf(note));
        }

        // A paste that is all one table lands as a grid of cells (TableGrid), but a page laid out with tables is no grid.
        [Fact]
        public void APageLaidOutWithTablesIsNoGrid()
        {
            Assert.Null(WebPaste.Grid(Fixture("layout"), tableOnly: true));
            var grid = WebPaste.Grid("<table><tr><th>Name</th><th>Size</th></tr><tr><td>a</td><td>1</td></tr></table>", tableOnly: true);
            Assert.Equal(new[] { "a", "1" }, Assert.IsType<List<string[]>>(grid)[1]);
        }

        // A table of data stays a table; a table only there to place things does not.
        [Fact]
        public void ADataTableStaysATable()
        {
            var note = WebPaste.ToNote("<table style=\"color: rgb(1, 2, 3)\"><tr><th>Name</th><th>Size</th></tr><tr><td>a</td><td>1</td></tr></table>");
            var table = Assert.Single(All(note), n => n.Kind == NodeKind.Table);
            Assert.Equal(2, All(table).Count(n => n.Kind == NodeKind.TableRow));
            Assert.Equal(4, All(table).Count(n => n.Kind == NodeKind.TableCell));
            HasNoPageLook(note);
        }

        // Only the role attribute marks a layout table. A page's own data-role (as web frameworks write) does not.
        [Fact]
        public void ADataRoleIsNoRole()
        {
            var grid = WebPaste.Grid("<table data-role=\"none\"><tr><td>a</td><td>1</td></tr><tr><td>b</td><td>2</td></tr></table>", tableOnly: true);
            Assert.NotNull(grid);
            Assert.Equal(2, grid!.Count);
        }

        [Theory]
        [InlineData("<table role=\"presentation\"><tr><td>left</td><td>right</td></tr></table>")]
        [InlineData("<table><tr><td>only cell</td></tr></table>")]
        [InlineData("<table><tr><td><table><tr><td>a</td><td>b</td></tr></table></td></tr></table>")]
        public void ALayoutTableIsTakenApart(string html)
        {
            var note = WebPaste.ToNote(html);
            Assert.DoesNotContain(All(note), n => n.Kind == NodeKind.Table);
            Assert.NotEqual("", TextOf(note).Trim());
        }
    }
}
