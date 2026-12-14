using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Finding a picture in a note and putting another in its place.</summary>
    public class NotePictureTests
    {
        private static NoteNode Picture(string name) => NoteNode.Image(new NotePicture([1, 2, 3], "png")).With("ToolTip", name);

        private static NoteEditor Open(params NoteNode[] blocks) => new(NoteNode.Create(NodeKind.Section, blocks));

        private static string[] Names(NoteEditor e) => [.. e.Note.Descendants().Where(n => n.Kind == NodeKind.Image).Select(n => n["ToolTip"]!)];

        [Fact]
        public void APictureInALineIsFoundWhereItStands()
        {
            var e = Open(NoteNode.Paragraph(NoteNode.Run("ab"), NoteNode.Create(NodeKind.InlineUIContainer, Picture("one")), NoteNode.Run("cd")));
            Assert.Equal("one", e.PictureAt(new(0, 2))!["ToolTip"]);
            Assert.Null(e.PictureAt(new(0, 1)));
            Assert.Null(e.PictureAt(new(0, 3)));
            Assert.Null(e.PictureAt(new(0, 5)));
        }

        [Fact]
        public void APictureInsideALinkIsFoundToo()
        {
            var e = Open(NoteNode.Paragraph(NoteNode.Create(NodeKind.Hyperlink, NoteNode.Run("a"), Picture("one"))));
            Assert.Equal("one", e.PictureAt(new(0, 1))!["ToolTip"]);
        }

        [Fact]
        public void APictureOnALineOfItsOwnIsFound()
        {
            var e = Open(NoteNode.Paragraph(NoteNode.Run("ab")), NoteNode.Create(NodeKind.BlockUIContainer, Picture("one")));
            Assert.Equal("one", e.PictureAt(new(1, 0))!["ToolTip"]);
        }

        [Fact]
        public void OnlyTheOneMeantIsReplacedAndUndoBringsItBack()
        {
            var same = Picture("one");   // a pasted copy can be the very same node
            var e = Open(NoteNode.Paragraph(same, NoteNode.Run("x"), same), NoteNode.Create(NodeKind.BlockUIContainer, same));
            e.MoveTo(new(0, 3));

            Assert.True(e.ReplacePicture(new(0, 2), Picture("two")));
            Assert.Equal(["one", "two", "one"], Names(e));
            Assert.Equal(new NotePosition(0, 3), e.Caret);

            Assert.True(e.ReplacePicture(new(1, 0), Picture("three")));
            Assert.Equal(["one", "two", "three"], Names(e));
            Assert.Equal(NodeKind.BlockUIContainer, e.Note.Children[1].Kind);

            e.Undo();
            e.Undo();
            Assert.Equal(["one", "one", "one"], Names(e));
        }

        [Fact]
        public void TheHolderOfAPictureStaysWhenItIsReplaced()
        {
            var e = Open(NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer, Picture("one")).With("BaselineAlignment", "Center")));
            e.ReplacePicture(new(0, 0), Picture("two"));
            Assert.Equal("Center", e.Note.Children[0].Children[0]["BaselineAlignment"]);
        }

        [Fact]
        public void ThereIsNothingToReplaceInTextOrInANoteThatCannotBeChanged()
        {
            var e = Open(NoteNode.Paragraph(NoteNode.Run("ab"), Picture("one")));
            Assert.False(e.ReplacePicture(new(0, 0), Picture("two")));
            e.IsReadOnly = true;
            Assert.False(e.ReplacePicture(new(0, 2), Picture("two")));
            Assert.Equal(["one"], Names(e));
        }
    }
}
