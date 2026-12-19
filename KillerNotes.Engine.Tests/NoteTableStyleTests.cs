using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The look of a table, and what is left of it after its rows and columns change. That Windows reads the
    /// same look is in KillerNotes.Tests/TableStyleExchangeTests.cs.</summary>
    public class NoteTableStyleTests
    {
        private static NoteEditor With(TableAppearance? look, int rows = 2, int columns = 2)
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            e.InsertTable(rows, columns, "#FF112233", look, "#FF445566");
            return e;
        }

        private static List<NoteNode> Rows(NoteEditor e) => [.. e.CaretTable!.Children.SelectMany(g => g.Children)];

        private static bool HasShade(NoteNode node) => NoteTableStyle.Shade(node) != null;

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheHeaderRowStaysTheFirstOne(bool below)
        {
            var e = With(new() { HeaderRow = true, Pattern = TableLinePattern.Dotted });
            e.Insert("Name");
            Assert.True(e.InsertRow(below));

            var rows = Rows(e);
            Assert.Equal(3, rows.Count);
            Assert.Equal([true, false, false], rows.Select(HasShade));
            Assert.Equal(["Bold", null, null], rows.Select(r => r.Children[0].Children[0]["FontWeight"]));
            Assert.Equal(TableLinePattern.Dotted, NoteTableStyle.Read(e.CaretTable!).Pattern);
            Assert.Equal("#FF445566", NoteTableStyle.Shade(rows[0]));
        }

        [Fact]
        public void TheHeaderColumnStaysTheFirstOne()
        {
            var e = With(new() { HeaderColumn = true });
            Assert.True(e.InsertColumn(after: false));
            Assert.All(Rows(e), row => Assert.Equal([true, false, false], row.Children.Select(HasShade)));
            Assert.True(e.DeleteColumn());
            Assert.All(Rows(e), row => Assert.Equal([true, false], row.Children.Select(HasShade)));
        }

        [Fact]
        public void APlainTableKeepsItsCellsAsTheyWere()
        {
            var e = With(null);
            var before = Rows(e);
            Assert.True(e.InsertRow(below: true));
            var after = Rows(e);
            Assert.Same(before[0], after[0]);
            Assert.Same(before[1], after[2]);
        }

        [Fact]
        public void ANewLookIsOneStepToUndoAndTheSameLookIsNone()
        {
            var e = With(null);
            var before = e.Note;
            Assert.True(e.SetCaretTable(NoteTableStyle.Apply(e.CaretTable!, new() { Lines = TableLines.Outline })));
            Assert.Equal(TableLines.Outline, NoteTableStyle.Read(e.CaretTable!).Lines);
            e.Undo();
            Assert.Same(before, e.Note);
            Assert.False(e.SetCaretTable(NoteTableStyle.Apply(e.CaretTable!, NoteTableStyle.Read(e.CaretTable!))));
        }

        [Fact]
        public void PastedRowsAreNoHeaders()
        {
            var e = With(new() { HeaderRow = true });
            Assert.True(e.PasteGrid([["a", "b"], ["c", "d"], ["e", "f"]]));
            Assert.Equal([true, false, false], Rows(e).Select(HasShade));
        }

        [Fact]
        public void APastedTableTakesTheLookOfNewOnes()
        {
            var e = new NoteEditor(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph()));
            Assert.True(e.PasteGrid([["a", "b"], ["c", "d"]], "#FF112233", new() { HeaderRow = true, Lines = TableLines.Rows }, "#FF445566"));
            var look = NoteTableStyle.Read(e.Note.Children.Single(n => n.Kind == NodeKind.Table));
            Assert.Equal((TableLines.Rows, true), (look.Lines, look.HeaderRow));
        }
    }
}
