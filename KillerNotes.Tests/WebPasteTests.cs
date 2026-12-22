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

        // ---- Pasted into a table cell ----

        private static string Cells(List<string[]>? grid) => grid == null ? "none" : string.Join(" / ", grid.Select(row => string.Join("|", row)));

        // A column copied out of a sheet or a page is one column of cells, whatever spaces and commas its words hold.
        [Fact]
        public void AColumnPastedInACellStaysOneColumn()
        {
            const string column = "<table><tr><td>new york</td></tr><tr><td>1,200 people</td></tr></table>";
            Assert.Equal("new york / 1,200 people", Cells(WebPaste.CellGrid(column, "new york\n1,200 people")));
            // As a spreadsheet hands it over: a page of its own, with a head.
            string page = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Sheet</title><style>td { }</style></head><body>" + column + "</body></html>";
            Assert.Equal("new york / 1,200 people", Cells(WebPaste.CellGrid(page, "new york\n1,200 people")));
        }

        [Fact]
        public void ARowPastedInACellStaysOneRow() =>
            Assert.Equal("new york|1,200", Cells(WebPaste.CellGrid("<table><tr><td>new york</td><td>1,200</td></tr></table>", "new york\t1,200")));

        // One cell, or a page laid out with tables, is no grid, and its plain text must not be split into one either.
        [Theory]
        [InlineData("<table><tr><td>1,200</td></tr></table>", "1,200")]
        [InlineData("<table role=\"presentation\"><tr><td>one two</td></tr><tr><td>three four</td></tr></table>", "one two\nthree four")]
        public void WhatIsNoDataPastedInACellIsNoGrid(string html, string text) => Assert.Equal("none", Cells(WebPaste.CellGrid(html, text)));

        // The words around a one-column table are not dropped for the sake of the table.
        [Fact]
        public void TextAroundALayoutColumnPastedInACellIsNotLost() =>
            Assert.Equal("none", Cells(WebPaste.CellGrid("<p>before</p><table><tr><td>a</td></tr><tr><td>b</td></tr></table>", "before\na\nb")));

        [Theory]
        [InlineData(null)]
        [InlineData("<pre>a\tb\nc\td</pre>")]
        public void PlainRowsAndColumnsPastedInACellFillCells(string? html) =>
            Assert.Equal("a|b / c|d", Cells(WebPaste.CellGrid(html, "a\tb\nc\td")));

        // ---- What a paste keeps ----

        // Subscript and superscript are what the text is, at two thirds of the size of the text they are in.
        [Theory]
        [InlineData("<p>H<sub>2</sub>O</p>", "2", "Subscript", "8.6667")]
        [InlineData("<p>x<sup>n</sup></p>", "n", "Superscript", "8.6667")]
        [InlineData("<pre>x<sup>n</sup></pre>", "n", "Superscript", "8.2333")]
        public void SubscriptAndSuperscriptComeAlong(string html, string text, string shift, string size)
        {
            var run = Assert.Single(All(WebPaste.ToNote(html)), n => n.Kind == NodeKind.Run && n.Text == text);
            Assert.Equal((shift, size), (run["BaselineAlignment"], run["FontSize"]));
        }

        [Fact]
        public void TextAfterASubscriptIsPlainAgain()
        {
            var run = Assert.Single(All(WebPaste.ToNote("<p>H<sub>2</sub>O</p>")), n => n.Kind == NodeKind.Run && n.Text == "O");
            Assert.Empty(run.Attributes);
        }

        // A bare line takes the look of the line it goes into. A copied heading or line of code is more than that.
        [Theory]
        [InlineData("<p>words</p>", true)]
        [InlineData("<h2>words</h2>", false)]
        [InlineData("<pre>words</pre>", false)]
        [InlineData("<p>H<sub>2</sub>O</p>", false)]
        public void OnlyABareLineIsPlain(string html, bool plain) => Assert.Equal(plain, WebPaste.IsPlain(WebPaste.ToNote(html)));

        // Tags in a comment or a script are no tags: they don't make the table around them a layout table.
        [Theory]
        [InlineData("<!-- <table><tr><td>old</td></tr></table> -->")]
        [InlineData("<script>var t = '<table><tr><td>x</td></tr></table>';</script>")]
        [InlineData("<style>/* <table> */</style>")]
        public void ATableInACommentOrAScriptIsNoTable(string hidden)
        {
            string html = "<table><tr><td>a</td><td>1" + hidden + "</td></tr><tr><td>b</td><td>2</td></tr></table>";
            Assert.Equal("a|1 / b|2", Cells(WebPaste.Grid(html, tableOnly: true)));
            Assert.Single(All(WebPaste.ToNote(html)), n => n.Kind == NodeKind.Table);
        }

        [Fact]
        public void AColumnSpanTooLongToBeANumberIsRead() =>
            Assert.Equal(50, WebPaste.Grid("<table><tr><td colspan=99999999999999>a</td></tr><tr><td>b</td><td>c</td></tr></table>", tableOnly: true)![0].Length);

        // The rows below a cell that spans rows start beside it, with an empty cell where it reaches, as below a wide one.
        [Theory]
        [InlineData("<tr><td rowspan=2>A</td><td>B</td></tr><tr><td>C</td></tr>", "A|B / |C")]
        [InlineData("<tr><td>A</td><td rowspan='2'>B</td><td>C</td></tr><tr><td>D</td><td>E</td></tr>", "A|B|C / D||E")]
        [InlineData("<tr><td>A</td><td rowspan=2>B</td></tr><tr><td>C</td></tr><tr><td>D</td><td>E</td></tr>", "A|B / C| / D|E")]
        [InlineData("<tr><td rowspan=2 colspan=2>A</td><td>B</td></tr><tr><td>C</td></tr>", "A||B / ||C")]
        [InlineData("<tr><td rowspan=0>A</td><td>B</td></tr><tr><td>C</td></tr><tr><td>D</td></tr>", "A|B / |C / |D")]
        [InlineData("<tr><td rowspan=99999999999999>A</td><td>B</td></tr><tr><td>C</td></tr>", "A|B / |C")]
        [InlineData("<thead><tr><th rowspan=3>A</th><th>B</th></tr></thead><tbody><tr><td>C</td><td>D</td></tr></tbody>", "A|B / C|D")]
        [InlineData("<tr><td>a</td><td rowspan=2>b</td></tr><tr></tr><tr><td>c</td><td>d</td></tr>", "a|b / c|d")]
        [InlineData("<tr><td>A</td><td data-rowspan='2' data-colspan='2'>B</td></tr><tr><td>C</td><td>D</td></tr>", "A|B / C|D")]
        public void ACellThatSpansRowsKeepsTheRowsBelowInLine(string rows, string cells) =>
            Assert.Equal(cells, Cells(WebPaste.Grid("<table>" + rows + "</table>", tableOnly: true)));

        // Merged cells stay merged in a pasted table (columns x rows), over no more columns and rows than the table has.
        [Theory]
        [InlineData("<tr><td rowspan=2>A</td><td>B</td></tr><tr><td>C</td></tr>", "A 1x2|B / C")]
        [InlineData("<tr><td colspan=2>A</td></tr><tr><td>B</td><td>C</td></tr>", "A 2x1 / B|C")]
        [InlineData("<tr><td colspan=100>A</td></tr><tr><td>B</td><td>C</td></tr>", "A 2x1 / B|C")]
        [InlineData("<tr><td rowspan=2>A</td><td colspan=9>B</td></tr><tr><td>C</td><td>D</td></tr>", "A 1x2|B 2x1 / C|D")]
        [InlineData("<tr><td rowspan=0>A</td><td>B</td></tr><tr><td>C</td></tr><tr><td>D</td></tr>", "A 1x3|B / C / D")]
        [InlineData("<thead><tr><th rowspan=3>A</th><th>B</th></tr></thead><tbody><tr><td>C</td><td>D</td></tr></tbody>", "A|B / C|D")]
        [InlineData("<tr><td>a</td><td rowspan=2>b</td></tr><tr></tr><tr><td>c</td><td>d</td></tr>", "a|b / c|d")]
        [InlineData("<tr><td>A</td><td data-rowspan=2>B</td></tr><tr><td>C</td><td>D</td></tr>", "A|B / C|D")]
        public void MergedCellsOfAPageStayMerged(string rows, string cells)
        {
            var table = All(WebPaste.ToNote("<p>x</p><table>" + rows + "</table>")).Single(n => n.Kind == NodeKind.Table);
            static string Show(NoteNode cell) => TextOf(cell) + (cell["ColumnSpan"] == null && cell["RowSpan"] == null ? "" : $" {cell["ColumnSpan"] ?? "1"}x{cell["RowSpan"] ?? "1"}");
            Assert.Equal(cells, string.Join(" / ", All(table).Where(n => n.Kind == NodeKind.TableRow).Select(r => string.Join("|", r.Children.Select(Show)))));
        }

        // Tags that never end must not each be looked for to the end of the page.
        [Theory]
        [InlineData("<td")]
        [InlineData("<!--")]
        [InlineData("<style ")]
        [InlineData("<style>")]
        [InlineData("<p ")]
        public async System.Threading.Tasks.Task ManyUnfinishedTagsAreReadQuickly(string tag)
        {
            string html = "<table><tr><td>a</td><td>b</td></tr>" + string.Concat(Enumerable.Repeat(tag, 200_000));
            var reading = System.Threading.Tasks.Task.Run(() => { WebPaste.Grid(html, tableOnly: false); WebPaste.ToNote(html); });
            Assert.Same(reading, await System.Threading.Tasks.Task.WhenAny(reading, System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(5))));
            await reading;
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
