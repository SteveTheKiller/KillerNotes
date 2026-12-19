using System.Linq;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Pasting rows and cells, into the table the caret is in or as a new one.</summary>
    public class NoteEditorGridTests
    {
        private static NoteEditor Open(params NoteNode[] blocks) => new(NoteNode.Create(NodeKind.Section, blocks));
        private static NoteNode Line(string text) => NoteNode.Paragraph(NoteNode.Run(text));

        private static string Show(NoteNode note) => string.Join(" ", note.Children.Select(block => block.Kind == NodeKind.Table
            ? "[" + string.Join("/", block.Children.SelectMany(g => g.Children).Select(row => string.Join(",", row.Children.Select(cell =>
                string.Join("+", cell.Children.Select(NoteInlines.Text)))))) + "]"
            : "(" + NoteInlines.Text(block) + ")"));

        [Fact]
        public void OutsideATableItBecomesOneUnderTheLine()
        {
            var editor = Open(Line("above"), Line("below"));

            Assert.True(editor.PasteGrid([["a", "b"], ["c", "d"]]));

            Assert.Equal("(above) [a,b/c,d] (below)", Show(editor.Note));
            Assert.Equal(new NotePosition(4, 1), editor.Caret);
            editor.Undo();
            Assert.Equal("(above) (below)", Show(editor.Note));
            Assert.False(editor.CanUndo);
        }

        [Fact]
        public void AnEmptyLineTakesTheTableAboveIt()
        {
            var editor = Open(Line("above"), NoteNode.Paragraph());
            editor.MoveTo(new(1, 0));

            editor.PasteGrid([["a", "b"]]);

            Assert.Equal("(above) [a,b] ()", Show(editor.Note));
        }

        [Fact]
        public void InATableItFillsFromTheCaretsCellAndTheTableGrows()
        {
            var editor = Open(Line("above"));
            editor.InsertTable(2, 2);
            editor.MoveTo(new(4, 0));   // the last cell

            editor.PasteGrid([["a", "b\nc"], ["d", "e"]]);

            Assert.Equal("(above) [,,/,a,b+c/,d,e] ()", Show(editor.Note));
            Assert.All(editor.Note.Descendants().Where(n => n.Kind == NodeKind.TableCell), cell => Assert.Equal("0,0,1,1", cell["BorderThickness"]));
            editor.Undo();
            Assert.Equal("(above) [,/,] ()", Show(editor.Note));
        }

        [Fact]
        public void AReadOnlyNoteTakesNone()
        {
            var editor = Open(Line("above"));
            editor.IsReadOnly = true;

            Assert.False(editor.PasteGrid([["a", "b"]]));
            Assert.Equal("(above)", Show(editor.Note));
        }
    }
}
