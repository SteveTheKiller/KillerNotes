using System.Linq;
using System.Windows.Documents;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Headings, checkboxes and rules made by the shared editor, as the Windows app sees
    /// them once the note is stored.</summary>
    public class NoteLineTests
    {
        private static NoteEditor Editor(params string[] lines) =>
            new(NoteNode.Create(NodeKind.Section, [.. lines.Select(l => NoteNode.Paragraph(NoteNode.Run(l)))]));

        private static Paragraph[] InWindows(NoteEditor editor)
        {
            var document = NoteCorpus.Load(NotePackage.Write(editor.Note));
            document.FontSize = Headings.DefaultBase;
            return [.. document.Blocks.SelectMany(b => b is Section s ? s.Blocks.ToArray() : [b]).OfType<Paragraph>()];
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void AHeadingIsOneInWindowsToo(int level) => Sta.Run(() =>
        {
            var editor = Editor("Title", "text");
            editor.MoveTo(new(0, 2));
            Assert.True(editor.SetHeading(level));
            Assert.Equal(level, editor.HeadingAt(0));
            Assert.Equal(0, editor.HeadingAt(1));
            Assert.Equal(new NotePosition(0, 2), editor.Caret);
            Assert.Equal([level, 0], InWindows(editor).Select(p => Headings.LevelOf(p, Headings.DefaultBase)));

            Assert.True(editor.SetHeading(0));
            Assert.Equal(0, editor.HeadingAt(0));
            Assert.Equal([0, 0], InWindows(editor).Select(p => Headings.LevelOf(p, Headings.DefaultBase)));
        });

        [Fact]
        public void AHeadingIsOneUndoStep()
        {
            var editor = Editor("Title");
            var before = editor.Note;
            editor.SetHeading(1);
            Assert.True(editor.Undo());
            Assert.Same(before, editor.Note);
        }

        [Fact]
        public void TypingOnAnEmptyHeadingLineIsAHeading()
        {
            var editor = Editor("");
            editor.SetHeading(2);
            editor.Insert("Later");
            Assert.Equal(2, editor.HeadingAt(0));
        }

        [Fact]
        public void ARuleIsOneInWindowsToo() => Sta.Run(() =>
        {
            var editor = Editor("above");
            Assert.True(editor.InsertRule());
            Assert.Equal(new NotePosition(2, 0), editor.Caret);
            Assert.Equal([false, true, false], InWindows(editor).Select(MainWindow.IsRule));
        });

        [Fact]
        public void TheCaretNeverRestsOnARule()
        {
            var editor = Editor("above");
            editor.InsertRule();
            editor.MoveTo(new(1, 0));
            Assert.Equal(new NotePosition(0, 5), editor.Caret);
            editor.MoveTo(new(1, 0));
            Assert.Equal(new NotePosition(2, 0), editor.Caret);
        }

        [Fact]
        public void CheckboxesAreTheOnesWindowsTicks()
        {
            var editor = Editor("milk", "eggs");
            editor.SelectAll();
            Assert.True(editor.ToggleChecklist());
            Assert.Equal([Checklist.State.Unchecked, Checklist.State.Unchecked], Lines(editor).Select(l => Checklist.Of(l, false)));
            Assert.True(editor.FlipBox(1));
            Assert.Equal([Checklist.State.Unchecked, Checklist.State.Checked], Lines(editor).Select(l => Checklist.Of(l, false)));
            Assert.Equal(Checklist.Checked + " eggs", Lines(editor)[1]);
            editor.SelectAll();
            Assert.True(editor.ToggleChecklist());
            Assert.Equal(["milk", "eggs"], Lines(editor));
        }

        private static string[] Lines(NoteEditor editor) => [.. editor.Blocks.Select(b => NoteInlines.Text(b.Node))];
    }
}
