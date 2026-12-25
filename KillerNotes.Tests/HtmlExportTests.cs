using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// What HtmlExport keeps of a note's structure, in the standalone page and in the clipboard
    /// fragment, which share one walker.
    /// </summary>
    public sealed class HtmlExportTests
    {
        private const string P = "<p style=\"margin:0\">";

        // Pasted into a ticket or mail, a bare <p> takes the target's full blank-line margin, so
        // every line of a note landed double-spaced. The fragment has no stylesheet, so the
        // spacing has to ride on each paragraph.
        [Fact]
        public void ClipboardLinesPasteWithoutABlankLineBetweenThem() => Sta.Run(() =>
        {
            var doc = new FlowDocument(new Paragraph(new Run("-Checked admin email")));
            doc.Blocks.Add(new Paragraph(new Run("-Logged into Pax8")));

            Assert.Equal(P + "-Checked admin email</p>" + P + "-Logged into Pax8</p>",
                HtmlExport.FragmentFromDocument(doc));
        });

        // With margin:0, an empty paragraph has no height, so a blank line typed between two
        // blocks vanished on paste. It carries a line break to keep its height.
        [Fact]
        public void ABlankLineStillPastesAsABlankLine() => Sta.Run(() =>
        {
            var doc = new FlowDocument(new Paragraph(new Run("above")));
            doc.Blocks.Add(new Paragraph());
            doc.Blocks.Add(new Paragraph(new Run("below")));

            Assert.Equal(P + "above</p>" + P + "<br/></p>" + P + "below</p>",
                HtmlExport.FragmentFromDocument(doc));
        });

        [Fact]
        public void TwoParagraphsInOneListItemStayApart() => Sta.Run(() =>
        {
            var list = new List { MarkerStyle = TextMarkerStyle.Disc };
            var item = new ListItem(new Paragraph(new Run("first line")));
            item.Blocks.Add(new Paragraph(new Run("second line")));
            list.ListItems.Add(item);

            string html = HtmlExport.FragmentFromDocument(new FlowDocument(list));

            Assert.Contains(P + "first line</p>", html);
            Assert.Contains(P + "second line</p>", html);
        });

        [Fact]
        public void TwoParagraphsInOneTableCellStayApart() => Sta.Run(() =>
        {
            var cell = new TableCell(new Paragraph(new Run("first line")));
            cell.Blocks.Add(new Paragraph(new Run("second line")));
            var row = new TableRow();
            row.Cells.Add(cell);
            var group = new TableRowGroup();
            group.Rows.Add(row);
            var table = new Table();
            table.RowGroups.Add(group);

            string html = HtmlExport.FragmentFromDocument(new FlowDocument(table));

            Assert.Contains(P + "first line</p>", html);
            Assert.Contains(P + "second line</p>", html);
        });

        [Fact]
        public void AMergedCellIsMergedInTheWebPage() => Sta.Run(() =>
        {
            var row = new TableRow();
            row.Cells.Add(new TableCell(new Paragraph(new Run("a"))) { RowSpan = 2, ColumnSpan = 3 });
            row.Cells.Add(new TableCell(new Paragraph(new Run("b"))));
            var group = new TableRowGroup();
            group.Rows.Add(row);
            var table = new Table();
            table.RowGroups.Add(group);

            Assert.Contains("<td rowspan=\"2\" colspan=\"3\">a</td><td>b</td>", HtmlExport.FragmentFromDocument(new FlowDocument(table)));
        });

        [Fact]
        public void AParagraphAloneInAListItemIsNotWrapped() => Sta.Run(() =>
        {
            var list = new List { MarkerStyle = TextMarkerStyle.Disc };
            list.ListItems.Add(new ListItem(new Paragraph(new Run("only"))));

            Assert.Equal("<ul><li>only</li></ul>", HtmlExport.FragmentFromDocument(new FlowDocument(list)));
        });

        [Fact]
        public void AnOrderedListThatContinuesAtFiveKeepsItsStart() => Sta.Run(() =>
        {
            var list = new List { MarkerStyle = TextMarkerStyle.Decimal, StartIndex = 5 };
            list.ListItems.Add(new ListItem(new Paragraph(new Run("five"))));

            Assert.StartsWith("<ol start=\"5\">", HtmlExport.FragmentFromDocument(new FlowDocument(list)));
        });

        [Fact]
        public void AnOrderedListFromOneHasNoStartAttribute() => Sta.Run(() =>
        {
            var list = new List { MarkerStyle = TextMarkerStyle.Decimal };
            list.ListItems.Add(new ListItem(new Paragraph(new Run("one"))));

            Assert.StartsWith("<ol>", HtmlExport.FragmentFromDocument(new FlowDocument(list)));
        });

        [Fact]
        public void StrikethroughSetOnASpanReachesTheText() => Sta.Run(() =>
        {
            var span = new Span(new Run("gone")) { TextDecorations = TextDecorations.Strikethrough };

            Assert.Contains("<s>gone</s>", HtmlExport.FragmentFromDocument(new FlowDocument(new Paragraph(span))));
        });

        [Fact]
        public void AnUnderlineElementReachesTheText() => Sta.Run(() =>
        {
            var p = new Paragraph(new Underline(new Run("marked")));

            Assert.Contains("<u>marked</u>", HtmlExport.FragmentFromDocument(new FlowDocument(p)));
        });

        /// <summary>WPF puts the colors of Rich Text, which is what Word copies, on spans and cells around the text.</summary>
        [Fact]
        public void TextFromWordKeepsItsColorsInTheWebPageAsLinuxWritesIt() => Sta.Run(() =>
        {
            const string word = @"{\rtf1\ansi{\colortbl;\red221\green80\blue75;\red255\green228\blue92;}\pard\cf1 red\cf0  plain \highlight2 marked\highlight0\par" +
                @"\trowd\clcbpat2\cellx3000\cellx6000\pard\intbl yellow cell\cell\cf1 red cell\cell\row\pard\cf0 end\par}";
            var doc = new FlowDocument();
            new TextRange(doc.ContentStart, doc.ContentEnd).Load(new MemoryStream(Encoding.ASCII.GetBytes(word)), DataFormats.Rtf);
            var note = NotePackage.Read(NoteCorpus.Save(doc));
            Assert.Contains("Str_MdLoss_Colors", MarkdownConvert.Losses(doc));
            Assert.Contains("Str_MdLoss_Colors", NoteMarkdown.Losses(note));
            Shell.MainWindow.NormalizeThemeColors(doc);

            string page = HtmlExport.FromDocument(doc, "t", "#1c1c1c", "#e0e0e0", "#B982E3", "#3a3a3a");
            Assert.Contains("<body><p><span style=\"color:#DD504B;\">red</span> plain <span style=\"color:#000000;background:#FFE45C;\">marked</span></p>" +
                "<table><tr><td style=\"background:#FFE45C\"><span style=\"color:#000000;\">yellow cell</span></td><td><span style=\"color:#DD504B;\">red cell</span></td></tr></table>" +
                "<p>end</p></body>", page);
            Assert.Equal(page, NoteHtmlFile.Page(NoteHtmlFile.Of(note, colors: true), "t", "#1c1c1c", "#e0e0e0", "#B982E3", "#3a3a3a"));
        });

        [Fact]
        public void AColorAroundTheTextIsInTheWebPageButNotInALink() => Sta.Run(() =>
        {
            static SolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));
            var link = new Hyperlink(new Run("site")) { NavigateUri = new Uri("https://example.com/") };
            var doc = new FlowDocument(new Paragraph { Inlines = { new Run("red "), link }, Foreground = Brush(0xDD, 0x50, 0x4B) });
            var list = new List { MarkerStyle = TextMarkerStyle.Disc, Background = Brush(0x1F, 0x3A, 0x5F) };
            list.ListItems.Add(new ListItem(new Paragraph(new Run("a")) { Background = Brush(0xFF, 0xE4, 0x5C) }) { Foreground = Brush(0xDD, 0x50, 0x4B) });
            doc.Blocks.Add(list);
            doc.Blocks.Add(new Section(new Paragraph(new Run("b"))) { Background = Brush(0x1F, 0x3A, 0x5F) });

            Assert.Contains("<body><p><span style=\"color:#DD504B;\">red </span><a href=\"https://example.com/\" target=\"_blank\" rel=\"noopener\">site</a></p>" +
                "<ul style=\"background:#1F3A5F\"><li><p style=\"background:#FFE45C\"><span style=\"color:#DD504B;\">a</span></p></li></ul>" +
                "<div style=\"background:#1F3A5F\"><p>b</p></div></body>", HtmlExport.FromDocument(doc, "t", "#1c1c1c", "#e0e0e0", "#B982E3", "#3a3a3a"));
            Assert.DoesNotContain("color", HtmlExport.FragmentFromDocument(doc));
            Assert.DoesNotContain("background", HtmlExport.FragmentFromDocument(doc));
        });
    }
}
