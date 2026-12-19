using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Pictures that stand beside the text, as the Windows app stores them.</summary>
    public class NoteFloatTests
    {
        private static NoteNode Picture(string name = "one") => NoteNode.Image(new NotePicture([1, 2, 3], "png")).With("Width", "100").With("ToolTip", name);
        private static NoteNode Line(params object[] parts) => NoteNode.Paragraph([.. parts.Select(p => p as NoteNode ?? NoteNode.Run((string)p))]);
        private static NoteEditor Open(params NoteNode[] blocks) => new(NoteNode.Create(NodeKind.Section, blocks));
        private static NoteNode InLine => NoteNode.Create(NodeKind.InlineUIContainer, Picture());
        private static NoteNode Beside => NoteFloat.Placed(NoteFloat.Around(Picture()), right: true, 0, 100);
        private static NoteNode Floater(NoteEditor e) => e.Note.Descendants().Single(n => n.Kind == NodeKind.Floater);

        [Fact]
        public void AFloaterFromWindowsIsWrittenBackAsItWasRead()
        {
            const string floater = "<Floater Padding=\"6,6,6,6\" Margin=\"0,0,24,0\" BorderThickness=\"0,0,0,0\" Width=\"112\" HorizontalAlignment=\"Right\">" +
                "<BlockUIContainer><Image Width=\"100\" /></BlockUIContainer></Floater>";
            var e = new NoteEditor(NotePackage.Read(Packages.With("<Section xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                "<Paragraph><Run>first</Run></Paragraph><Paragraph><Run>second</Run>" + floater + "</Paragraph></Section>")));
            e.Insert("more ");
            e.MoveTo(new(1, 3));
            e.Insert("x");
            string xaml = Packages.Text(NotePackage.Write(e.Note));
            Assert.Contains("secxond", xaml);
            Assert.Contains(floater.Replace(" /", "/"), xaml.Replace(" /", "/"));
        }

        [Fact]
        public void APictureGoesFromItsLineToBesideAnother()
        {
            var e = Open(Line("ab", InLine, "cd"), Line("second"));
            e.MoveTo(new(0, 4));
            var moved = e.Floated(new(0, 2), 1, right: true, 24, 100)!;
            Assert.True(e.Take(moved));

            Assert.Equal("<P>abcd</P><P>second</P>", Notes.Show(e.Note).Replace("<X/>", ""));
            Assert.Equal(("112", "Right", "0,0,24,0", "6"), (Floater(e)["Width"], Floater(e)["HorizontalAlignment"], Floater(e)["Margin"], Floater(e)["Padding"]));
            Assert.Equal(new NotePosition(1, 6), moved.Picture);
            Assert.Equal("one", e.PictureAt(moved.Picture)!["ToolTip"]);
            Assert.Equal(new NotePosition(0, 3), e.Caret);   // still before the same letter

            e.Undo();
            Assert.DoesNotContain(e.Note.Descendants(), n => n.Kind == NodeKind.Floater);
        }

        [Fact]
        public void BelowTheLastLineTheNoteGetsLinesDownToIt()
        {
            var e = Open(Line("only", InLine));
            e.Take(e.Floated(new(0, 4), 3, right: false, 0, 100)!);
            Assert.Equal(4, e.Blocks.Count);
            Assert.Equal(new NotePosition(3, 0), new NotePosition(e.Blocks.ToList().FindIndex(b => b.Node.Children.Any(NoteFloat.Is)), 0));
        }

        [Fact]
        public void ItNeverStandsInACellOrBesideARule()
        {
            var e = new NoteEditor(Notes.From("<P>above</P><T><R><C><P>cell</P></C></R></T><P>below</P>"));
            e.MoveTo(new(2, 5));
            e.InsertInline(Picture());
            var moved = e.Floated(new(2, 5), 1, right: true, 0, 100)!;
            Assert.Equal(0, moved.Picture.Block);

            var table = new NoteEditor(Notes.From("<T><R><C><P>cell</P></C></R></T><P>below</P>"));
            table.MoveTo(new(1, 5));
            table.InsertInline(Picture());
            Assert.Null(table.Floated(new(1, 5), 0, right: true, 0, 100));
        }

        [Fact]
        public void DroppedInACellItIsInTheLineThereAndTheColumnFitsIt()
        {
            var e = new NoteEditor(Notes.From("<P>a</P><T><R><C><P>one</P></C><C><P>two</P></C></R></T><P>b</P>"));
            e.MoveTo(new(0, 1));
            e.InsertInline(Beside);
            var moved = e.PutInCell(new(0, 1), 2, 100)!;
            Assert.True(e.Take(moved));
            Assert.Equal("<P>a</P><T><R><C><P>one</P></C><C><P>two<X/></P></C></R></T><P>b</P>", Notes.Show(e.Note));
            Assert.Equal([null, 112.0], NoteTableStyle.Widths(e.Note.Children[1]));
            Assert.Null(e.PutInCell(moved.Picture, 0, 100));
        }

        [Fact]
        public void BackspaceAndDeleteGoPastIt()
        {
            var e = Open(Line("ab", Beside), Line("c"));
            e.MoveTo(new(0, 3));
            e.Backspace();
            Assert.Equal("a", NoteText.Of(e.Note).Split('\n')[0].Trim('\r', '￼'));
            Assert.Single(e.Note.Descendants(), n => n.Kind == NodeKind.Floater);
            e.DeleteForward();   // from before the picture, at what looks like the end of the line
            Assert.Single(e.Blocks);
            Assert.Single(e.Note.Descendants(), n => n.Kind == NodeKind.Floater);
        }

        [Fact]
        public void ANewSizeKeepsThePictureOnThePage()
        {
            var e = Open(Line("ab", NoteFloat.Placed(NoteFloat.Around(Picture().With("Height", "50")), right: true, 300, 100)));
            Assert.True(e.SizePicture(new(0, 2), 200, 400));
            Assert.Equal(("212", "0,0,188,0"), (Floater(e)["Width"], Floater(e)["Margin"]));
            Assert.Equal(("200", null), (e.PictureAt(new(0, 2))!["Width"], e.PictureAt(new(0, 2))!["Height"]));

            var line = Open(Line("ab", InLine));
            Assert.True(line.SizePicture(new(0, 2), 60, 400));
            Assert.Equal("60", line.PictureAt(new(0, 2))!["Width"]);
            line.Undo();
            Assert.Equal("100", line.PictureAt(new(0, 2))!["Width"]);
        }
    }
}
