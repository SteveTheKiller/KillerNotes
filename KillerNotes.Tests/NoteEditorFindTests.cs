using System.Collections.Generic;
using System.Linq;
using KillerNotes.Documents;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>Searching and replacing in the engine's editor, in the cases GlobalReplaceTests has for WPF.</summary>
    public class NoteEditorFindTests
    {
        private static NoteNode Bold(string text) => NoteNode.Run(text).With("FontWeight", "Bold");
        private static NoteEditor Open(params NoteNode[] blocks) => new(NoteNode.Create(NodeKind.Section, blocks));
        private static NoteNode Line(params NoteNode[] inlines) => NoteNode.Paragraph(inlines);

        private static int Replace(NoteEditor editor, string term, string with)
        {
            var hits = new List<(int, int, string)>();
            for (int at = editor.Flat.IndexOf(term, System.StringComparison.Ordinal); at >= 0; at = editor.Flat.IndexOf(term, at + term.Length, System.StringComparison.Ordinal))
                hits.Add((at, term.Length, with));
            return editor.Replace(hits);
        }

        private static NoteNode RunOf(NoteEditor editor, string text) =>
            NoteInlines.Runs(editor.Blocks.SelectMany(b => b.Node.Children)).Single(r => r.Text == text);

        [Fact]
        public void AMatchOverSeveralRunsTakesTheFirstOnesFormatting()
        {
            var editor = Open(Line(NoteNode.Run("before "), Bold("ab"), NoteNode.Run("cd"), NoteNode.Run(" after")));
            Assert.Equal(1, Replace(editor, "abcd", "X"));
            Assert.Equal("before X after\n", editor.Flat);
            Assert.Equal("Bold", RunOf(editor, "X")["FontWeight"]);
        }

        [Fact]
        public void EveryMatchIsReplacedInOneUndoStep()
        {
            var editor = Open(Line(NoteNode.Run("a"), Bold("ba"), NoteNode.Run("b ab")), Line(NoteNode.Run("ab")));
            var was = editor.Note;
            Assert.Equal(4, Replace(editor, "ab", "XYZ"));
            Assert.Equal("XYZXYZ XYZ\nXYZ\n", editor.Flat);
            Assert.True(editor.Undo());
            Assert.Same(was, editor.Note);
            Assert.False(editor.CanUndo);
        }

        [Fact]
        public void NothingCanTakeTheirPlace()
        {
            var editor = Open(Line(NoteNode.Run("ab ab")));
            Replace(editor, "ab", "");
            Assert.Equal(" \n", editor.Flat);
        }

        [Fact]
        public void AMatchCanReachOverALineEnd()
        {
            var editor = Open(Line(NoteNode.Run("left ab")), Line(NoteNode.Run("cd right")));
            Assert.Equal(1, Replace(editor, "ab\ncd", "X"));
            Assert.Equal("left X right\n", editor.Flat);
        }

        [Fact]
        public void ALinkStaysOneLinkAroundTheNewText()
        {
            var link = NoteNode.Create(NodeKind.Hyperlink, NoteNode.Run("see old page")).With("NavigateUri", "https://example.com/");
            var editor = Open(Line(link));
            Replace(editor, "old", "new");
            var after = Assert.Single(editor.Blocks[0].Node.Children);
            Assert.Equal(NodeKind.Hyperlink, after.Kind);
            Assert.Equal("see new page", Assert.Single(after.Children).Text);
            Assert.Equal("https://example.com/", after["NavigateUri"]);
        }

        [Fact]
        public void APictureIsNeverReplaced()
        {
            var editor = Open(Line(NoteNode.Run("ab"), NoteNode.Create(NodeKind.InlineUIContainer), NoteNode.Run("cd")));
            var was = editor.Note;
            Assert.Equal(0, editor.Replace([(1, 3, "X")]));
            Assert.Same(was, editor.Note);
        }

        [Fact]
        public void AReadOnlyNoteIsLeftAlone()
        {
            var editor = Open(Line(NoteNode.Run("ab")));
            editor.IsReadOnly = true;
            Assert.Equal(0, Replace(editor, "ab", "X"));
            Assert.Equal("ab\n", editor.Flat);
        }

        [Fact]
        public void EveryPlaceInTheSearchedTextLeadsBackToItsCharacter()
        {
            foreach (var stored in NoteCorpusCopy())
            {
                var editor = new NoteEditor(NotePackage.Read(stored.Value));
                for (int i = 0; i < editor.Flat.Length; i += 1 + editor.Flat.Length / 200)
                {
                    if (char.IsLowSurrogate(editor.Flat[i])) continue;   // no caret stands inside a character
                    var at = editor.AtFlat(i);
                    string text = editor.Blocks[at.Block].IsParagraph ? NoteInlines.Text(editor.Blocks[at.Block].Node) + "\n" : NoteInlines.Object + "\n";
                    Assert.True(editor.Flat[i] == text[at.Offset], $"{stored.Key} at {i}");
                }
            }
        }

        private static Dictionary<string, byte[]> NoteCorpusCopy()
        {
            var copy = new Dictionary<string, byte[]>();
            Sta.Run(() => { foreach (var note in NoteCorpus.Build()) copy[note.Key] = note.Value; });
            return copy;
        }

        [Fact]
        public void TheSelectedTextIsWhatIsSelected()
        {
            var editor = Open(Line(NoteNode.Run("one two")), Line(NoteNode.Run("three")));
            editor.Select(new(0, 4), new(0, 7));
            Assert.Equal("two", editor.SelectedText);
            editor.Select(new(1, 2), new(0, 4));
            Assert.Equal("two\nth", editor.SelectedText);
        }

        [Fact]
        public void LinesPutBelowLeaveTheCaretAlone()
        {
            var editor = Open(Line(NoteNode.Run("one")));
            editor.MoveTo(new(0, 1));
            Assert.True(editor.Append(["", "two"]));
            Assert.Equal("one\n\ntwo\n", editor.Flat);
            Assert.Equal(new NotePosition(0, 1), editor.Caret);
            Assert.True(editor.Undo());
            Assert.Equal("one\n", editor.Flat);
        }

        [Fact]
        public void AStepTakenBackIsGoneForGood()
        {
            var editor = Open(Line(NoteNode.Run("one")));
            editor.Insert("x");
            Assert.True(editor.TakeBack());
            Assert.Equal("one\n", editor.Flat);
            Assert.False(editor.CanRedo);
        }
    }
}
