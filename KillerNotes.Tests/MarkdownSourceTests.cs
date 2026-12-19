using System.Linq;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>The markdown tools of the shared editor. MarkdownAuthoringTests has the same for the RichTextBox.</summary>
    public class MarkdownSourceTests
    {
        private static NoteEditor Open(string source) => new(MarkdownNote.ToNote(source));
        private static string Source(NoteEditor editor) => MarkdownNote.TextOf(editor.Note);

        [Fact]
        public void EachSelectedLineGetsItsOwnSigns()
        {
            var editor = Open("one\n\ntwo");
            editor.SelectAll();
            MarkdownSource.ToggleInline(editor, "**");
            Assert.Equal("**one**\n\n**two**", Source(editor));
            MarkdownSource.ToggleInline(editor, "**");
            Assert.Equal("one\n\ntwo", Source(editor));
            editor.Undo();
            editor.Undo();
            Assert.Equal("one\n\ntwo", Source(editor));
            Assert.False(editor.CanUndo);
        }

        [Fact]
        public void WithNothingSelectedTheCaretIsBetweenTheSigns()
        {
            var editor = Open("ab");
            editor.MoveTo(new(0, 1));
            MarkdownSource.ToggleInline(editor, "~~");
            Assert.Equal("a~~~~b", Source(editor));
            Assert.Equal(new NotePosition(0, 3), editor.Caret);
        }

        [Theory]
        [InlineData("plain", "`plain`")]
        [InlineData("a`b", "``a`b``")]
        [InlineData("`a", "`` `a ``")]
        public void CodeGetsAFenceThatItDoesNotHold(string text, string code)
        {
            var editor = Open(text);
            editor.SelectAll();
            MarkdownSource.ToggleInline(editor, "`");
            Assert.Equal(code, Source(editor));
            MarkdownSource.ToggleInline(editor, "`");
            Assert.Equal(text, Source(editor));
        }

        [Fact]
        public void AListIsNumberedFromOneAndKeepsItsIndent()
        {
            var editor = Open("one\n  - two\nthree");
            editor.SelectAll();
            MarkdownSource.ToggleList(editor, numbered: true);
            Assert.Equal("1. one\n  2. two\n3. three", Source(editor));
            editor.SelectAll();
            MarkdownSource.ToggleList(editor, numbered: true);
            Assert.Equal("one\n  two\nthree", Source(editor));
        }

        [Theory]
        [InlineData("", "---\n\n")]
        [InlineData("text", "text\n\n---\n\n")]
        [InlineData("text\n", "text\n\n---\n\n")]
        public void ABlockHasAnEmptyLineOnBothSides(string before, string after)
        {
            var editor = Open(before);
            editor.MoveTo(editor.EndOfNote);
            MarkdownSource.InsertBlock(editor, "---");
            Assert.Equal(after, Source(editor));
            Assert.Equal(editor.EndOfNote, editor.Caret);
        }

        [Fact]
        public void ALinkIsFoundFromAnywhereInIt()
        {
            var editor = Open("see [the (good) one](https://a.example/b_(c)) now");
            foreach (int offset in new[] { 4, 10, 30 })
            {
                editor.MoveTo(new(0, offset));
                var link = MarkdownSource.LinkAt(editor);
                Assert.Equal((4, "the (good) one", "https://a.example/b_(c)"), (link!.Start, link.Label, link.Address));
            }
            editor.MoveTo(new(0, 2));
            Assert.Null(MarkdownSource.LinkAt(editor));
        }

        [Theory]
        [InlineData("☐ milk", false, "☐ milk|☐ ")]
        [InlineData("☑ milk", false, "☑ milk|☐ ")]
        [InlineData("- [x] milk", true, "- [x] milk|- [ ] ")]
        [InlineData("☐ ", false, "")]
        [InlineData("- [ ] ", true, "")]
        public void EnterGoesOnWithAChecklistOrEndsIt(string line, bool markdown, string lines)
        {
            var editor = Open(line);
            editor.MoveTo(editor.EndOfNote);
            Assert.True(MarkdownSource.ContinueChecklist(editor, markdown));
            Assert.Equal(lines, string.Join("|", editor.Blocks.Select(b => NoteInlines.Text(b.Node))));
            Assert.Equal(editor.EndOfNote, editor.Caret);
            editor.Undo();
            Assert.Equal(line, Source(editor));
        }

        [Fact]
        public void EnterInAnOrdinaryLineIsLeftToTheEditor()
        {
            var editor = Open("- milk");
            Assert.False(MarkdownSource.ContinueChecklist(editor, markdown: true));
            Assert.Equal("- milk", Source(editor));
        }

        [Fact]
        public void NothingChangesInANoteThatIsReadOnly()
        {
            var editor = Open("one");
            editor.SelectAll();
            editor.IsReadOnly = true;
            MarkdownSource.ToggleInline(editor, "**");
            MarkdownSource.ToggleList(editor, numbered: false);
            MarkdownSource.InsertBlock(editor, "---");
            Assert.Equal("one", Source(editor));
            Assert.Equal(new NotePosition(0, 3), editor.Caret);
        }
    }
}
