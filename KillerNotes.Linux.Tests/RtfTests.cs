using System.Text;
using System.Text.RegularExpressions;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>Rich Text files as the Linux app writes and reads them. What other programs made of each was looked at in
    /// WPF's reader and in LibreOffice, and the words asked for here are the ones they need.</summary>
    public sealed class RtfTests
    {
        private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static NoteNode Read(string rtf) => NoteRtf.Read(Encoding.ASCII.GetBytes(rtf));

        private static string Write(params NoteNode[] blocks)
        {
            using var file = new MemoryStream();
            NoteRtf.Write(NoteNode.Create(NodeKind.Section, blocks), file);
            return Encoding.ASCII.GetString(file.ToArray());
        }

        private static NoteNode Through(params NoteNode[] blocks) => Read(Write(blocks));

        private static NoteNode Line(string text) => NoteNode.Paragraph(NoteNode.Run(text));
        private static NoteNode Item(params NoteNode[] blocks) => NoteNode.Create(NodeKind.ListItem, blocks);
        private static NoteNode Cell(params NoteNode[] blocks) => NoteNode.Create(NodeKind.TableCell, blocks);
        private static NoteNode Row(params NoteNode[] cells) => NoteNode.Create(NodeKind.TableRow, cells);
        private static NoteNode Row(params string[] cells) => Row([.. cells.Select(text => Cell(Line(text)))]);
        private static NoteNode Table(params NoteNode[] rows) => NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, rows));

        /// <summary>How often a control word is in the file, whatever number it has.</summary>
        private static int Count(string rtf, string word) => Regex.Count(rtf, @"\\" + word + "(?![a-z])");

        // ---- Pictures ----

        private static string Mark(string body) => NoteText.Of(Read(@"{\rtf1\ansi before " + body + @" after\par}"));

        [Theory]
        [InlineData(@"{\pict\wmetafile8\picwgoal300\pichgoal300 0100090000}", "before [WMF] after")]
        [InlineData(@"{\pict\emfblip\picwgoal300\pichgoal300 0100000000}", "before [EMF] after")]
        [InlineData(@"{\pict\dibitmap0\picwgoal300\pichgoal300 2800000000}", "before [BMP] after")]
        [InlineData(@"{\pict\pngblip 00}", "before [PNG] after")]
        [InlineData(@"{\v {\pict\wmetafile8 0100090000}}", "before  after")]
        [InlineData(@"{\pict\wmetafile8 }", "before  after")]
        public void APictureThatCannotBeShownLeavesAMark(string picture, string text) => Assert.Equal(text, Mark(picture).Trim());

        [Fact]
        public void ThePictureItselfNeedsNoMark()
        {
            string png = Convert.ToHexString(Dot);
            var note = Read(@"{\rtf1 a{\*\shppict{\pict\pngblip " + png + @"}}{\nonshppict{\pict\wmetafile8 0100090000}}b\par}");
            Assert.DoesNotContain("[", NoteText.Of(note));
            Assert.Contains("Image", Encoding.Latin1.GetString(NotePackage.Write(note)));
        }

        // Windows shows nothing for a picture whose file names only one side, or none. A pasted one has only the widest
        // it may be, and a resized one only its width.
        [Theory]
        [InlineData(null, null, "640", @"\picwgoal6000\pichgoal3000")]   // 400 by 200 pixels fit
        [InlineData(null, null, "300", @"\picwgoal4500\pichgoal2250")]
        [InlineData("200", null, null, @"\picwgoal3000\pichgoal1500")]
        [InlineData("900", null, "640", @"\picwgoal9600\pichgoal4800")]
        [InlineData(null, "50", null, @"\picwgoal1500\pichgoal750")]
        [InlineData("80", "60", null, @"\picwgoal1200\pichgoal900")]
        public void APictureHasBothItsSides(string? width, string? height, string? most, string size)
        {
            byte[] png = [.. Dot];
            (png[18], png[19], png[23]) = (1, 144, 200);
            var picture = NoteNode.Image(new NotePicture(png, "png")).With("Width", width).With("Height", height).With("MaxWidth", most);
            Assert.Contains(size + "\r", Write(NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, picture))));
        }

        [Fact]
        public void AnItemWithOnlyAPictureIsStillAnItem()
        {
            var picture = NoteNode.Create(NodeKind.BlockUIContainer, NoteNode.Image(new NotePicture(Dot, "png")));
            var list = NoteNode.Create(NodeKind.List, Item(Line("a")), Item(picture)).With("MarkerStyle", "Decimal");
            Assert.Equal(2, Assert.Single(Through(list).Children).Children.Count);
        }

        // ---- Raised and lowered letters ----

        // They are two thirds of the size of the text around them, a heading's as well.
        [Theory]
        [InlineData(@"H{\sub 2}O", "8.6667")]
        [InlineData(@"\fs20 H{\sub 2}O", "8.6667")]
        [InlineData(@"\fs60 x{\super 2}", "26.6667")]
        public void RaisedAndLoweredTextFollowsTheSizeAroundIt(string body, string size)
        {
            var line = Read(@"{\rtf1\ansi " + body + @"\par}").Children[0];
            Assert.Equal(size, line.Children.Single(run => run.Text == "2")["FontSize"]);
        }

        // Exported and read back, they keep the size they show at, whatever size the paragraph has.
        [Theory]
        [InlineData("Subscript", null, "8.6667")]      // in the note's 13
        [InlineData("Subscript", "26", "17.3333")]     // in a heading
        [InlineData("Superscript", null, "16")]        // in 24 of its own
        [InlineData("Subscript", null, "6.6667")]      // in 10 of its own
        public void RaisedAndLoweredTextKeepsItsSize(string shift, string? line, string size)
        {
            var two = NoteNode.Run("2").With("BaselineAlignment", shift).With("FontSize", size);
            var back = Through(NoteNode.Paragraph(NoteNode.Run("H"), two, NoteNode.Run("O")).With("FontSize", line)).Children[0].Children.Single(run => run.Text == "2");
            Assert.Equal((shift, size), (back["BaselineAlignment"], back["FontSize"]));
        }

        // 2.0.0's subscript never changed the size, so its size is already the whole one.
        [Fact]
        public void An200SubscriptKeepsItsSize()
        {
            var two = NoteNode.Run("2").With("Typography.Variants", "Subscript").With("FontSize", "24");
            Assert.Equal("16", Through(NoteNode.Paragraph(NoteNode.Run("H"), two)).Children[0].Children.Single(run => run.Text == "2")["FontSize"]);
        }

        // ---- Colors, links and signs ----

        private static string? Ink(NoteNode note, string text) => note.Descendants().Single(n => n.Kind == NodeKind.Run && n.Text == text)["Foreground"];

        [Fact]
        public void ColoredTextKeepsAColorThatStandsAroundIt()
        {
            static NoteNode Red(NoteNode node) => node.With("Foreground", "#FFDD504B");
            Assert.Equal("#FFDD504B", Ink(Through(NoteNode.Paragraph(Red(NoteNode.Create(NodeKind.Span, NoteNode.Run("x"))))), "x"));
            Assert.Equal("#FFDD504B", Ink(Through(Red(Line("x"))), "x"));
            Assert.Equal("#FFDD504B", Ink(Through(Red(Table(Row("x")))), "x"));
            var own = Through(Red(NoteNode.Paragraph(NoteNode.Run("theme").With("Foreground", "#FFE0E0E0"), NoteNode.Run("green").With("Foreground", "#FF1EA54C"))));
            Assert.Equal((null, "#FF1EA54C"), (Ink(own, "theme"), Ink(own, "green")));

            // The color of the whole note is the theme's.
            using var file = new MemoryStream();
            NoteRtf.Write(Red(NoteNode.Create(NodeKind.Section, Line("x"))), file);
            Assert.Null(Ink(NoteRtf.Read(file.ToArray()), "x"));
        }

        /// <summary>On Windows, a highlight from Word is on a span around the text.</summary>
        [Fact]
        public void AHighlightAroundTheTextGoesAlong()
        {
            var back = Through(NoteNode.Paragraph(NoteNode.Create(NodeKind.Span, NoteNode.Run("x"), NoteNode.Create(NodeKind.Bold, NoteNode.Run("y"))).With("Background", "#FFFFE45C"), NoteNode.Run("z")));
            string? Behind(string text) => back.Descendants().Single(n => n.Kind == NodeKind.Run && n.Text == text)["Background"];
            Assert.Equal(("#FFFFE45C", "#FFFFE45C", null), (Behind("x"), Behind("y"), Behind("z")));
        }

        [Fact]
        public void AColorWrittenWithoutItsOpacityCounts()
        {
            var back = Through(NoteNode.Paragraph(NoteNode.Run("x").With("Foreground", "#7A8CA3").With("Background", "#FFE45C"))).Children[0].Children[0];
            Assert.Equal(("#FF7A8CA3", "#FFFFE45C"), (back["Foreground"], back["Background"]));
        }

        [Fact]
        public void ALinkLooksLikeOneElsewhereAndHasNoColorHere()
        {
            // Windows stores the theme's link color with the link.
            static NoteNode Link(NoteNode text) => NoteNode.Paragraph(NoteNode.Create(NodeKind.Hyperlink, text).With("NavigateUri", "https://example.com/").With("Foreground", "#FFB982E3"));
            string rtf = Write(Link(NoteNode.Run("site")));
            Assert.Contains(@"\red0\green102\blue204;", rtf);   // the blue Windows' own links have
            Assert.Null(Ink(Read(@"{\rtf1{\colortbl;\red0\green0\blue255;}{\field{\*\fldinst HYPERLINK ""https://example.com/""}{\fldrslt \cf1 site}}\par}"), "site"));
            Assert.Contains(@"\ul\cf1 site}", rtf);
            var link = Assert.Single(Read(rtf).Children[0].Children);
            Assert.Equal((NodeKind.Hyperlink, null), (link.Kind, link.Children[0]["Foreground"]));   // the theme colors it
            Assert.Equal("#FF1EA54C", Ink(Through(Link(NoteNode.Run("green").With("Foreground", "#FF1EA54C"))), "green"));
            // Word's own link color is not one somebody chose either.
            Assert.Null(Ink(Read(@"{\rtf1{\colortbl;\red5\green99\blue193;}{\field{\*\fldinst HYPERLINK ""https://example.com/""}{\fldrslt \cf1 site}}\par}"), "site"));
        }

        // LibreOffice drops a whole line of emoji when the sign that joins two of them is written as a number.
        [Fact]
        public void EmojiMadeOfSeveralStayTogether()
        {
            string text = "\U0001F469\u200D\U0001F4BB \u200F\u05D0\u200E \u0645\u200C\u0646";
            string rtf = Write(Line(text));
            Assert.Equal((1, 1, 1, 1), (Count(rtf, "zwj"), Count(rtf, "zwnj"), Count(rtf, "rtlmark"), Count(rtf, "ltrmark")));
            Assert.Equal(text, NoteInlines.Text(Read(rtf).Children[0]));
        }

        // ---- Direction and alignment ----

        // Left and right are sides of the page in the file. In a note, Left is where lines start and Right is where they end.
        [Theory]
        [InlineData(null, null, @"\ql")]
        [InlineData("Left", null, @"\ql")]
        [InlineData("Right", null, @"\qr")]
        [InlineData("Center", null, @"\qc")]
        [InlineData("Justify", null, @"\qj")]
        [InlineData(null, "RightToLeft", @"\rtlpar\qr")]
        [InlineData("Left", "RightToLeft", @"\rtlpar\qr")]
        [InlineData("Right", "RightToLeft", @"\rtlpar\ql")]
        [InlineData("Center", "RightToLeft", @"\rtlpar\qc")]
        [InlineData(null, "LeftToRight", @"\ql")]
        public void ALineStandsOnItsOwnSide(string? align, string? direction, string words)
        {
            string rtf = Write(Line("x").With("TextAlignment", align).With("FlowDirection", direction));
            Assert.Contains(@"\pard" + words + @"\", rtf);
            var back = Assert.Single(Read(rtf).Children);
            Assert.Equal((align == "Left" ? null : align, direction == "RightToLeft" ? direction : null), (back["TextAlignment"], back["FlowDirection"]));
        }

        // Files of 2.0.1 and older name no side for a line from right to left, and Word names the one it starts on.
        [Theory]
        [InlineData(@"\rtlpar")]
        [InlineData(@"\rtlpar\qr")]
        [InlineData(@"\qr\rtlpar")]
        public void ALineFromRightToLeftStartsOnTheRight(string words)
        {
            var line = Read(@"{\rtf1\pard" + words + @" x\par}").Children[0];
            Assert.Equal((null, "RightToLeft"), (line["TextAlignment"], line["FlowDirection"]));
        }

        [Fact]
        public void ABlockPassesItsSideAndDirectionOn()
        {
            static NoteNode Turned(NoteNode block) => block.With("FlowDirection", "RightToLeft").With("TextAlignment", "Center");
            Assert.Contains(@"\pard\rtlpar\qc", Write(Turned(NoteNode.Create(NodeKind.Section, Line("x")))));
            Assert.Contains(@"\pard\rtlpar\qc", Write(Turned(NoteNode.Create(NodeKind.List, Item(Line("x"))))));
            Assert.Contains(@"\pard\rtlpar\qc", Write(NoteNode.Create(NodeKind.List, Turned(Item(Line("x"))))));
            Assert.Contains(@"\pard\intbl\itap1\rtlpar\qc", Write(Turned(Table(Row("x")))));
            Assert.Contains(@"\pard\qc", Write(Turned(NoteNode.Create(NodeKind.Section, Line("x").With("FlowDirection", "LeftToRight")))));
        }

        [Fact]
        public void ATableFromRightToLeftIsOneAgain()
        {
            string rtf = Write(Table(Row("first", "second")).With("FlowDirection", "RightToLeft"), Line("between"), Table(Row("a", "b")));
            Assert.Equal(1, Count(rtf, "rtlrow"));
            var back = Read(rtf).Children;
            Assert.Equal(("RightToLeft", null), (back[0]["FlowDirection"], back[2]["FlowDirection"]));
            Assert.Equal(["first", "second"], back[0].Children[0].Children[0].Children.Select(cell => NoteInlines.Text(cell.Children[0])));
        }

        // Word processors keep a second font, size, bold and italic for letters of scripts such as Arabic, Hindi and Thai.
        // Windows puts words in the wrong order when a run in a line from right to left does not say that it is one.
        [Fact]
        public void LettersOfOtherScriptsNameTheirLookAgain()
        {
            string bold = Write(NoteNode.Paragraph(NoteNode.Run("\u05D0").With("FontWeight", "Bold").With("FontStyle", "Italic").With("FontSize", "20")));
            // Never \ai: LibreOffice shows boxes for Arabic in a font whose italic has no Arabic letters, as Segoe UI's.
            Assert.Contains(@"{\i\rtlch\af0\afs30\ab\ltrch\f0\fs30\b \u1488?}", bold);
            Assert.Contains(@"{\i\ltrch\af0\afs30\ab\rtlch\f0\fs30\b x}", Write(NoteNode.Paragraph(NoteNode.Run("x").With("FontWeight", "Bold").With("FontStyle", "Italic").With("FontSize", "20")).With("FlowDirection", "RightToLeft")));
            Assert.Contains(@"{\f0\fs20 x}", Write(NoteNode.Paragraph(NoteNode.Run("x").With("FlowDirection", "LeftToRight")).With("FlowDirection", "RightToLeft")));
        }

        // Half an inch for each level, with the mark in front of it, as word processors do it themselves.
        [Fact]
        public void AListStandsInFromTheEdge()
        {
            string rtf = Write(NoteNode.Create(NodeKind.List, Item(Line("a"), NoteNode.Create(NodeKind.List, Item(Line("b"))))));
            Assert.Contains(@"\ql\li720\fi-360\f0", rtf);
            Assert.Contains(@"\ql\li1440\fi-360\f0", rtf);
        }

        // What was copied out of a line goes into the line it's pasted into. A whole file ends its last line.
        [Fact]
        public void ACopiedPartOfALineBringsNoLineBreak()
        {
            static string End(params NoteNode[] blocks)
            {
                using var file = new MemoryStream();
                NoteRtf.Write(NoteNode.Create(NodeKind.Section, blocks), file, part: true);
                string rtf = Encoding.ASCII.GetString(file.ToArray());
                Assert.Equal(NoteInlines.Text(blocks[^1]), NoteInlines.Text(Read(rtf).Children[^1]));
                return rtf[rtf.LastIndexOf(' ')..];
            }
            Assert.Equal(" brown}}", End(Line("brown")));
            Assert.Equal(" two}}", End(Line("one"), Line("two")));
            Assert.EndsWith("\\par\r\n}", End(NoteNode.Create(NodeKind.List, Item(Line("item")))));   // a list, a rule or a table is always whole
            Assert.EndsWith("\\par\r\n}", End(NoteRule.Default.Create()));
            Assert.EndsWith("\\row\r\n}", End(Table(Row("x"))));
            Assert.EndsWith("x}\\par\r\n}", Write(Line("x")));
        }

        // The mark of an item and the height of an empty line follow the size the line has.
        [Fact]
        public void ALineHasASizeOfItsOwn()
        {
            Assert.Contains(@"\f0\fs60 \par", Write(NoteNode.Paragraph().With("FontSize", "40")));
            Assert.Contains(@"\f0\fs60\ls1", Write(NoteNode.Create(NodeKind.List, Item(Line("x").With("FontSize", "40")))));
        }

        // ---- Room and lines around a paragraph ----

        [Fact]
        public void ALineKeepsTheRoomAroundIt()
        {
            Assert.Contains(@"\ql\li150\ri300\sb60\sa120\f0", Write(Line("x").With("Margin", "10,4,20,8")));
            // From right to left, the first two are the sides of the page and the others where the line starts and ends.
            Assert.Contains(@"\qr\li300\ri150\lin150\rin300\f0", Write(Line("x").With("Margin", "10,0,20,0").With("FlowDirection", "RightToLeft")));
            Assert.Contains(@"\ql\sl450\slmult0\f0", Write(Line("x").With("LineHeight", "30")));
            Assert.Contains(@"\ql\li150\sl450\slmult0\f0", Write(NoteNode.Create(NodeKind.Section, Line("x")).With("LineHeight", "30").With("Margin", "10,0,0,0")));
            foreach (string nothing in new[] { "Auto", "NaN", "0", "-5", "NaN,NaN,NaN,NaN" })
                Assert.Contains(@"\ql\f0", Write(Line("x").With("Margin", nothing).With("LineHeight", nothing).With("BorderThickness", nothing)));
        }

        [Fact]
        public void TheBarOfAQuoteIsBesideEachOfItsLines()
        {
            var quote = NoteNode.Create(NodeKind.Section, Line("one"), Line("two")).With("Margin", "0,0,0,8").With("Padding", "10,0,0,0").With("BorderThickness", "3,0,0,0").With("BorderBrush", "#FF7A8CA3");
            Assert.Equal(2, Regex.Count(Write(quote), Regex.Escape(@"\pard\ql\li195\brdrl\brdrs\brdrw45\brsp150\brdrcf1\f0")));
            Assert.Contains(@"\pard\rtlpar\qr\li0\ri195\lin195\rin0\brdrl\brdrnone\brdrcf1\brdrr\brdrs", Write(quote.With("FlowDirection", "RightToLeft")));
            // A table in it starts beside the bar and has lines of its own.
            Assert.Contains(@"\trleft195\cellx9360" + "\r\n" + @"\pard\intbl\itap1\ql\f0", Write(quote.WithChildren([Table(Row("x"))])));
        }

        [Fact]
        public void ABoxAroundALineHasFourSidesAndIsNoRule()
        {
            var box = NoteNode.Paragraph().With("BorderThickness", "1").With("BorderBrush", "#FF7A8CA3").With("Padding", "4");
            string rtf = Write(box);
            Assert.Equal(4, Regex.Count(rtf, @"\\brdr[tlbr]\\brdrs\\brdrw15\\brsp60\\brdrcf1"));
            Assert.Null(Read(rtf).Children[0]["BorderThickness"]);
        }

        [Theory]
        [InlineData(1, 1, "#FF5A5A5A")]
        [InlineData(2, 2, "#FF7A8CA3")]
        [InlineData(4, 0, "#FFCC0000")]
        public void ARuleComesBackAsItWas(int thickness, int pattern, string color)
        {
            var rule = new NoteRule((RulePattern)pattern, thickness, color);
            string rtf = Write(Line("a"), rule.Create(), Line("b"));
            Assert.Contains(@"\sb120\sa120\brdrl\brdrnone\brdrcf1\brdrb", rtf);   // Windows takes the color from the left side, whatever is there
            Assert.Contains(@"\f0\fs3 \par", rtf);   // Windows takes a line of letters this small for a rule
            Assert.Equal(rule, NoteRule.Read(Read(rtf).Children[1]));
        }

        // Black is what a rule has when nobody chose a color, and it would be gone on a dark page.
        [Fact]
        public void ABlackRuleTakesTheColorRulesHaveHere() =>
            Assert.Equal(NoteRule.Default, NoteRule.Read(Read(@"{\rtf1{\colortbl;\red0\green0\blue0;}\pard\brdrb\brdrs\brdrw15\brdrcf1\par}").Children[0]));

        // ---- Files that are cut off or damaged ----

        [Theory]
        [InlineData(@"{\rtf1 cut \b short")]
        [InlineData(@"{\rtf1 cut {\pict\pngblip 8950")]
        [InlineData(@"{\rtf1 cut\trowd\rtlrow\cellx10\intbl a\cell")]
        [InlineData(@"{\rtf1 cut\row\cell\row\nestcell\ls9\ilvl99 x\par\bin99999999999 ")]
        [InlineData(@"{\rtf1 cut\trowd\cellx10\intbl a\itap2 b\nestcell{\nonesttables\par}{\*\nesttableprops\trowd\cellx5\nestrow}\itap9 c\nestcell\nestrow\cell\row}")]
        [InlineData(@"{\rtf1 cut\par\brdrb\brdrs\brdrw99999\brdrcf77\par\brdrl\brdrcf-1\brdrb\brdrs\par}")]
        public void ADamagedFileGivesWhatCouldBeRead(string rtf)
        {
            var note = Read(rtf);
            Assert.StartsWith("cut", NoteText.Of(note));
            Assert.Equal(NoteText.Of(note), NoteText.Of(NotePackage.Read(NotePackage.Write(note))));
        }

        // ---- Tables ----

        // Every row of the inner table used to end the outer cell, and its second row was gone in LibreOffice.
        [Fact]
        public void ATableInATableIsOneInTheFileToo()
        {
            string rtf = Write(Table(Row(Cell(Line("before"), Table(Row("in a", "in b"), Row("in c", "in d"))), Cell(Line("beside")))));
            Assert.Equal((2, 1, 4, 2), (Count(rtf, "cell"), Count(rtf, "row"), Count(rtf, "nestcell"), Count(rtf, "nestrow")));

            // A program that knows no table in a table, as the app's own reader, gets every word in the cell.
            var cells = Assert.Single(Read(rtf).Children).Children[0].Children[0].Children;
            Assert.Equal(["before", "in a", "in b", "in c", "in d"], cells[0].Children.Select(NoteInlines.Text).Where(t => t.Length > 0));
            Assert.Equal("beside", NoteInlines.Text(Assert.Single(cells[1].Children)));
        }

        /// <summary>Where the cells of each row end.</summary>
        private static int[] Edges(string rtf) => [.. Regex.Matches(rtf, @"\\cellx(\d+)").Select(m => int.Parse(m.Groups[1].Value))];

        [Fact]
        public void ColumnsKeepTheirWidths()
        {
            var table = Table(Row("a", "b", "c"));
            Assert.Equal([3120, 6240, 9360], Edges(Write(table)));
            Assert.Equal([900, 5400, 6900], Edges(Write(NoteTableStyle.WithWidths(table, [60, 300, 100]))));
            // One without a width of its own takes what the others leave.
            Assert.Equal([900, 5130, 9360], Edges(Write(NoteTableStyle.Widened(table, 0, 60))));
            // Not in a list: there it starts further in and still ends at the edge of the page.
            Assert.Equal([3600, 6480, 9360], Edges(Write(NoteNode.Create(NodeKind.List, Item(Line("x"), table)))));
            // In a cell, the columns share the cell.
            Assert.Equal([2232, 4464, 4680, 9360], Edges(Write(Table(Row(Cell(Table(Row("a", "b"))), Cell(Line("c")))))).Order());
        }

        [Fact]
        public void ACellThatCoversMoreRowsThanThereAreEndsWithItsGroup()
        {
            static NoteNode Group(params NoteNode[] rows) => NoteNode.Create(NodeKind.TableRowGroup, rows);
            var tall = Cell(Line("a")).With("RowSpan", "3");
            string rtf = Write(NoteNode.Create(NodeKind.Table, Group(Row(tall, Cell(Line("b"))), Row("c")), Group(Row("d", "e"))));
            Assert.Equal((3, 1, 1, 6), (Count(rtf, "row"), Count(rtf, "clvmgf"), Count(rtf, "clvmrg"), Count(rtf, "cell")));
        }

        [Fact]
        public void TheLinesOfATableGoAlong()
        {
            var table = NoteTableStyle.Apply(Table(Row("a", "b"), Row("c", "d")), new() { Pattern = TableLinePattern.Dashed, Thickness = 2, Spacing = TableSpacing.Roomy }, "#FF7A8CA3");
            string rtf = Write(table);
            Assert.Contains(@"\red122\green140\blue163;", rtf);
            // The note keeps the first line and the left one at the table, and the others at the cells.
            const string line = @"\brdrdash\brdrw30\brdrcf1";
            // Windows gives all lines of a cell the color of its left one, so a cell without one names the color there.
            const string none = @"\clbrdrl\brdrnone\brdrcf1";
            Assert.Contains($@"\clbrdrt{line}\clbrdrl{line}\clbrdrb{line}\clbrdrr{line}\cellx4680\clbrdrt{line}{none}\clbrdrb{line}\clbrdrr{line}\cellx9360", rtf);
            Assert.Contains($@"\clbrdrl{line}\clbrdrb{line}\clbrdrr{line}\cellx4680{none}\clbrdrb{line}\clbrdrr{line}\cellx9360", rtf);
            // 6 pixels beside the text and 8 above and below it.
            Assert.Contains(@"\trgaph90\trpaddl90\trpaddt120\trpaddr90\trpaddb120\trpaddfl3\trpaddft3\trpaddfr3\trpaddfb3", rtf);
        }

        [Fact]
        public void ATableWithoutLinesGetsNone()
        {
            var table = NoteTableStyle.Apply(Table(Row("a")), new() { Lines = TableLines.None }, "#FF7A8CA3");
            Assert.Equal(0, Regex.Count(Write(table), "brdr"));
            Assert.Equal(0, Regex.Count(Write(table.With("BorderBrush", "#00FFFFFF").With("BorderThickness", "1")), "brdr"));
        }

        // A cell that covers several rows ends in the last of them, and its lines have to be there too.
        [Fact]
        public void ACellOverTwoRowsKeepsItsLines()
        {
            var tall = Cell(Line("a")).With("RowSpan", "2").With("BorderThickness", "0,0,1,1").With("BorderBrush", "#FF7A8CA3");
            Assert.Contains(@"\clvmrg\clbrdrl\brdrnone\brdrcf1\clbrdrb\brdrs\brdrw15\brdrcf1\clbrdrr\brdrs\brdrw15\brdrcf1\cellx", Write(Table(Row(tall, Cell(Line("b"))), Row("c"))));
        }

        // Whatever is colored, the cell, its row, the group or the whole table: the color is behind the cell.
        [Fact]
        public void TheColorBehindACellComesFromTheNearestOfThem()
        {
            static NoteNode Dyed(NoteNode node) => node.With("Background", "#FF1F3A5F");
            var row = Row("a");
            string[] all = [Write(Table(Row(Dyed(row.Children[0])))), Write(Table(Dyed(row))), Write(Dyed(Table(row))), Write(NoteNode.Create(NodeKind.Table, Dyed(NoteNode.Create(NodeKind.TableRowGroup, row))))];
            Assert.All(all, rtf => Assert.Contains(@"\clcbpat1", rtf));
        }
    }
}
