using System.Text;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The form in which two saves of a note are compared: the same for notes that say and show the
    /// same, however an app wrote them, and different after any edit.</summary>
    public sealed class NoteFormTests
    {
        private const string Open = "<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xml:space=\"preserve\"";
        private static readonly byte[] Red = [1, 2, 3], Blue = [1, 2, 4];

        private static string Form(string blocks, string root = "") => NoteForm.HashOf(Packages.With(Open + " " + root + ">" + blocks + "</Section>"), isMarkdown: false);
        private static string Run(string attributes, string text = "Text") => $"<Paragraph><Run {attributes}>{text}</Run></Paragraph>";

        private static string WithPicture(byte[] file, string name = "Image1.png", string attributes = "Width=\"20\"") => NoteForm.HashOf(Packages.With(
            Open + $"><Paragraph><InlineUIContainer><Image {attributes}><Image.Source><BitmapImage UriSource=\"./{name}\" CacheOption=\"OnLoad\"/></Image.Source></Image></InlineUIContainer></Paragraph></Section>",
            ("Xaml/" + name, file)), isMarkdown: false);

        [Theory]
        // Where a setting is written
        [InlineData("<Paragraph FontWeight=\"Bold\"><Run>Text</Run></Paragraph>", "<Paragraph><Run FontWeight=\"Bold\">Text</Run></Paragraph>")]
        [InlineData("<Paragraph><Bold><Underline>Text</Underline></Bold></Paragraph>", "<Paragraph><Run TextDecorations=\"Underline\" FontWeight=\"Bold\">Text</Run></Paragraph>")]
        [InlineData("<Section FontSize=\"20\"><Paragraph>Text</Paragraph></Section>", "<Paragraph><Run FontSize=\"20\">Text</Run></Paragraph>")]
        [InlineData("<Paragraph><Run><Run.TextDecorations><TextDecoration Location=\"Strikethrough\"/></Run.TextDecorations>Text</Run></Paragraph>", "<Paragraph><Run TextDecorations=\"Strikethrough\">Text</Run></Paragraph>")]
        // How the text is cut
        [InlineData("<Paragraph><Run>Te</Run><Run></Run><Run xml:lang=\"de-de\">xt</Run></Paragraph>", "<Paragraph><Run>Text</Run></Paragraph>")]
        // How a value is written
        [InlineData("<Paragraph Margin=\"5\"><Run Foreground=\"#FF7a8ca3\">Text</Run></Paragraph>", "<Paragraph Margin=\"5,5,5,5\"><Run Foreground=\"#7A8CA3\">Text</Run></Paragraph>")]
        [InlineData("<Paragraph><Run FontSize=\"17.333333333333332\">Text</Run></Paragraph>", "<Paragraph><Run FontSize=\"17.3333333333333\">Text</Run></Paragraph>")]
        // What is standard anyway
        [InlineData("<Paragraph TextAlignment=\"Left\" FlowDirection=\"RightToLeft\"><Run FontStyle=\"Normal\" BaselineAlignment=\"Baseline\" FontFamily=\"segoe ui\" Typography.Kerning=\"True\">Text</Run></Paragraph>", "<Paragraph><Run>Text</Run></Paragraph>")]
        // The text and page colors of a theme, which every app draws in its own
        [InlineData("<Paragraph><Run Foreground=\"#FFFFFFFF\" Background=\"#FF1E1E1E\">Text</Run></Paragraph>", "<Paragraph><Run>Text</Run></Paragraph>")]
        // A link looks like a link
        [InlineData("<Paragraph><Hyperlink NavigateUri=\"https://example.com/\" Foreground=\"#FF0066CC\" TextDecorations=\"Underline\"><Run Foreground=\"#FF0066CC\">a</Run></Hyperlink></Paragraph>", "<Paragraph><Hyperlink NavigateUri=\"https://example.com/\"><Run>a</Run></Hyperlink></Paragraph>")]
        // 2.0.0's subscript
        [InlineData("<Paragraph><Run FontSize=\"18\" Typography.Variants=\"Subscript\">2</Run></Paragraph>", "<Paragraph><Run FontSize=\"12\" BaselineAlignment=\"Subscript\">2</Run></Paragraph>")]
        // The empty line Windows puts after a table, a rule or a picture
        [InlineData("<List><ListItem><Paragraph>a</Paragraph></ListItem></List><Paragraph FontSize=\"14\"/>", "<List><ListItem><Paragraph>a</Paragraph></ListItem></List>")]
        [InlineData("<Paragraph FontSize=\"2\" BorderThickness=\"0,0,0,1\"/><Paragraph/>", "<Paragraph FontSize=\"2\" BorderThickness=\"0,0,0,1\"/>")]
        public void AnotherWayToWriteTheSameNoteIsTheSame(string one, string other) => Assert.Equal(Form(one), Form(other));

        [Fact]
        public void TheFontAndTextColorOfTheDeviceDoNotCount()
        {
            string plain = Form(Run(""));
            Assert.Equal(plain, Form(Run(""), "FontFamily=\"Georgia\" Foreground=\"#FF7A8CA3\""));
            Assert.Equal(plain, Form(Run("FontFamily=\"georgia\" Foreground=\"#7a8ca3\""), "FontFamily=\"Georgia\" Foreground=\"#FF7A8CA3\""));
            Assert.NotEqual(plain, Form(Run("FontFamily=\"Segoe UI\""), "FontFamily=\"Georgia\""));
            Assert.Equal(plain, Form(Run(""), "FontSize=\"13\""));      // a note made on the phone names no size
            Assert.NotEqual(plain, Form(Run(""), "FontSize=\"18\""));   // no app writes text in another one
        }

        [Fact]
        public void DarkTextOnALightHighlightCountsAlsoWhenItIsTheDevicesColor()
        {
            string yellow = "Background=\"#FFFFFF00\"", black = "Foreground=\"#FF000000\"";
            string chosen = Form(Run(yellow + " " + black));
            Assert.Equal(chosen, Form(Run(yellow), black));
            Assert.NotEqual(chosen, Form(Run(yellow), "Foreground=\"#FFFFFFFF\""));
            Assert.NotEqual(chosen, Form(Run(black)));
        }

        [Theory]
        [InlineData("<Run>Text</Run>", "<Run>Text </Run>")]
        [InlineData("<Run>Text</Run>", "<Run>text</Run>")]
        [InlineData("<Run>Te</Run><LineBreak/><Run>xt</Run>", "<Run>Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run FontWeight=\"Bold\">Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run FontStyle=\"Italic\">Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run FontSize=\"14\">Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run FontFamily=\"Consolas\">Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run Foreground=\"#FFDD504B\">Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run Foreground=\"#FF808080\">Text</Run>")]   // the gray swatch belongs to no theme
        [InlineData("<Run>Text</Run>", "<Run Background=\"#FFDD504B\">Text</Run>")]
        [InlineData("<Run TextDecorations=\"Underline\">Text</Run>", "<Run TextDecorations=\"Strikethrough\">Text</Run>")]
        [InlineData("<Run BaselineAlignment=\"Subscript\">2</Run>", "<Run BaselineAlignment=\"Superscript\">2</Run>")]
        [InlineData("<Run>Text</Run>", "<Run Typography.Capitals=\"SmallCaps\">Text</Run>")]
        [InlineData("<Run>Text</Run>", "<Run SomethingNew=\"1\">Text</Run>")]
        [InlineData("<Hyperlink NavigateUri=\"https://example.com/a\">a</Hyperlink>", "<Hyperlink NavigateUri=\"https://example.com/b\">a</Hyperlink>")]
        [InlineData("<Hyperlink NavigateUri=\"https://example.com/a\">a</Hyperlink>", "<Hyperlink NavigateUri=\"https://example.com/a\"><Run TextDecorations=\"Strikethrough\">a</Run></Hyperlink>")]
        public void AnEditInALineShows(string before, string after) =>
            Assert.NotEqual(Form("<Paragraph>" + before + "</Paragraph>"), Form("<Paragraph>" + after + "</Paragraph>"));

        [Theory]
        [InlineData("<Paragraph>a</Paragraph>", "<Paragraph>a</Paragraph><Paragraph/>")]
        [InlineData("<Paragraph>a</Paragraph><Paragraph>b</Paragraph>", "<Paragraph>ab</Paragraph>")]
        [InlineData("<Paragraph>a</Paragraph>", "<Paragraph TextAlignment=\"Center\">a</Paragraph>")]
        [InlineData("<Paragraph>a</Paragraph>", "<Paragraph Margin=\"20,0,0,0\">a</Paragraph>")]
        [InlineData("<Paragraph/><Paragraph>a</Paragraph>", "<Paragraph FontSize=\"40\"/><Paragraph>a</Paragraph>")]
        [InlineData("<List MarkerStyle=\"Disc\"><ListItem><Paragraph>a</Paragraph></ListItem></List>", "<List MarkerStyle=\"Decimal\"><ListItem><Paragraph>a</Paragraph></ListItem></List>")]
        [InlineData("<Table><TableRowGroup><TableRow><TableCell><Paragraph>a</Paragraph></TableCell></TableRow></TableRowGroup></Table>", "<Table><TableRowGroup><TableRow><TableCell Background=\"#FFDD504B\"><Paragraph>a</Paragraph></TableCell></TableRow></TableRowGroup></Table>")]
        [InlineData("<Table><Table.Columns><TableColumn Width=\"80\"/></Table.Columns><TableRowGroup><TableRow><TableCell><Paragraph>a</Paragraph></TableCell></TableRow></TableRowGroup></Table>", "<Table><Table.Columns><TableColumn Width=\"90\"/></Table.Columns><TableRowGroup><TableRow><TableCell><Paragraph>a</Paragraph></TableCell></TableRow></TableRowGroup></Table>")]
        public void AnEditOfABlockShows(string before, string after) => Assert.NotEqual(Form(before), Form(after));

        [Fact]
        public void TheLinesAndHeaderOfATableTakeTheirColorFromTheTheme()
        {
            string Table(string line, string shade, string dots = "2", string viewbox = "0,0,17,19") => Form(
                $"<Table><Table.BorderBrush><DrawingBrush Viewport=\"0,0,{dots},{dots}\" TileMode=\"Tile\"><DrawingBrush.Drawing><GeometryDrawing Brush=\"{line}\"/></DrawingBrush.Drawing></DrawingBrush></Table.BorderBrush>" +
                $"<TableRowGroup><TableRow><TableRow.Background><DrawingBrush Viewbox=\"{viewbox}\"><DrawingBrush.Drawing><GeometryDrawing Brush=\"{shade}\"/></DrawingBrush.Drawing></DrawingBrush></TableRow.Background>" +
                "<TableCell BorderBrush=\"" + line + "\"><Paragraph>a</Paragraph></TableCell></TableRow></TableRowGroup></Table>");
            string one = Table("#FFF2F2F2", "#33FFFFFF");
            Assert.Equal(one, Table("#FF1A1A1A", "#22000000"));
            Assert.NotEqual(one, Table("#FFF2F2F2", "#33FFFFFF", dots: "8"));
            Assert.NotEqual(one, Table("#FFF2F2F2", "#33FFFFFF", viewbox: "0,0,1,1"));
        }

        [Fact]
        public void EverySystemGetsThisHash() => Assert.StartsWith("cd88653b3ce0cd94c012a3b802e43cf9d34a63c2", Form(
            "<Paragraph Margin=\"0,6.5\"><Run FontSize=\"17.333333333333332\" FontWeight=\"Bold\">Grüße 😀</Run><LineBreak/><Run Foreground=\"#DD504B\">x</Run></Paragraph>" +
            "<List MarkerStyle=\"Disc\"><ListItem><Paragraph><Run Typography.Variants=\"Superscript\">2</Run></Paragraph></ListItem></List>", "FontFamily=\"Georgia\" FontSize=\"13\""));

        [Fact]
        public void TextCannotPassForSomethingElse()
        {
            string[] tricky = ["a", "1:a", "(Paragraph", "a)(b", "a\u0001b", ""];
            var forms = tricky.SelectMany(a => tricky.Select(b => NoteForm.HashOf(NotePackage.Write(
                NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(a)), NoteNode.Paragraph(NoteNode.Run(b)))), isMarkdown: false))).ToList();
            Assert.Equal(forms.Count, forms.Distinct().Count());
        }

        [Fact]
        public void APictureIsItsFile()
        {
            string red = WithPicture(Red);
            Assert.Equal(red, WithPicture(Red, "Image7.png"));
            Assert.NotEqual(red, WithPicture(Blue));
            Assert.NotEqual(red, WithPicture(Red, attributes: "Width=\"30\""));
        }

        [Fact]
        public void ADrawingIsItsMarkerBecauseWindowsPacksItsPictureAgain()
        {
            string Marked(char c) => $"Width=\"20\" ToolTip=\"kn-sk:{new string(c, 64)}\"";
            Assert.Equal(WithPicture(Red, attributes: Marked('a')), WithPicture(Blue, attributes: Marked('a')));
            Assert.NotEqual(WithPicture(Red, attributes: Marked('a')), WithPicture(Red, attributes: Marked('b')));
        }

        [Fact]
        public void AMarkdownNoteIsItsText()
        {
            string form = NoteForm.HashOf(MarkdownNote.Encode("# a\nb"), isMarkdown: true);
            Assert.Equal(form, NoteForm.HashOf(Encoding.UTF8.GetBytes("# a\r\nb"), isMarkdown: true));
            Assert.NotEqual(form, NoteForm.HashOf(MarkdownNote.Encode("# a\nb\n"), isMarkdown: true));
            Assert.NotEqual(form, NoteForm.HashOf(MarkdownNote.Encode("# a\nb"), isMarkdown: false));
        }

        [Fact]
        public void AnEmptyNoteIsTheSameHoweverItIsStored()
        {
            string empty = NoteForm.HashOf(null, isMarkdown: false);
            Assert.Equal(empty, Form(""));
            Assert.Equal(empty, Form("<Paragraph Margin=\"0,0,0,0\"/>"));
            Assert.NotEqual(empty, Form("<Paragraph/><Paragraph/>"));
        }

        [Fact]
        public void ANoteThatCannotBeReadIsOnlyTheSameByteForByte()
        {
            byte[] one = [0x50, 0x4B, 3, 4, 1], other = [0x50, 0x4B, 3, 4, 2];
            Assert.Equal(NoteForm.HashOf(one, isMarkdown: false), NoteForm.HashOf([.. one], isMarkdown: false));
            Assert.NotEqual(NoteForm.HashOf(one, isMarkdown: false), NoteForm.HashOf(other, isMarkdown: false));
            Assert.NotEqual(NoteForm.HashOf(null, isMarkdown: false), NoteForm.HashOf(one, isMarkdown: false));
        }
    }
}
