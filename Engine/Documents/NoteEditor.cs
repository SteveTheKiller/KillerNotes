namespace KillerNotes.Documents
{
    /// <summary>
    /// Editing a rich note: a document, a selection and an undo history, with no drawing and no
    /// keyboard. Every system's editor calls the same commands here, so a note behaves the same in
    /// all of them. Commands return false when there was nothing to do.
    /// </summary>
    internal sealed partial class NoteEditor
    {
        private readonly record struct State(NoteNode Note, NotePosition Anchor, NotePosition Caret);

        private const int UndoLimit = 500;

        private readonly List<State> _undo = [];
        private readonly Stack<State> _redo = new();
        private List<NoteBlock>? _blocks;
        private NoteNode _note;
        private string? _typingRun;   // the kind of typing the last undo step can still take in
        private int _group;
        private bool _groupSaved, _groupChanged;
        private State _groupStart;

        internal NoteEditor(NoteNode note)
        {
            _note = note;
            if (Blocks.Count == 0) SetNote(note.WithChildren([NoteNode.Paragraph()]));
        }

        /// <summary>Raised after the note, the selection or both have changed, and once for a whole Group.</summary>
        internal event Action? Changed;

        private void Tell()
        {
            if (_group > 0) _groupChanged = true; else Changed?.Invoke();
        }

        internal NoteNode Note => _note;
        internal IReadOnlyList<NoteBlock> Blocks => _blocks ??= NoteTree.BlocksOf(_note);

        // ---- Selection ----

        internal NotePosition Anchor { get; private set; }
        internal NotePosition Caret { get; private set; }
        internal NotePosition Start => Anchor < Caret ? Anchor : Caret;
        internal NotePosition End => Anchor < Caret ? Caret : Anchor;
        internal bool HasSelection => Anchor != Caret;
        internal NotePosition EndOfNote => new(Blocks.Count - 1, Blocks[Blocks.Count - 1].Length);

        internal void MoveTo(NotePosition caret) => Select(caret, caret);
        internal void SelectAll() => Select(default, EndOfNote);

        internal void Select(NotePosition anchor, NotePosition caret)
        {
            if (anchor == caret) anchor = caret = PastRules(caret);
            (Anchor, Caret) = (Inside(anchor), Inside(caret));
            _typingRun = null;
            _pending.Clear();
            Tell();
        }

        private NotePosition Inside(NotePosition p)
        {
            if (p.Block < 0) return default;
            if (p.Block >= Blocks.Count) return EndOfNote;
            var block = Blocks[p.Block];
            int offset = Math.Max(0, Math.Min(p.Offset, block.Length));
            // Never between the two halves of one character.
            if (block.IsParagraph && offset > 0 && offset < block.Length)
            {
                string text = NoteInlines.Text(block.Node);
                if (char.IsLowSurrogate(text[offset]) && char.IsHighSurrogate(text[offset - 1])) offset--;
            }
            return new(p.Block, offset);
        }

        // ---- Undo ----

        internal bool CanUndo => _undo.Count > 0 && !IsReadOnly;
        internal bool CanRedo => _redo.Count > 0 && !IsReadOnly;

        /// <summary>Commands still move the selection, and none of them changes the note.</summary>
        internal bool IsReadOnly { get; set; }

        internal bool Undo()
        {
            if (!CanUndo) return false;
            _redo.Push(Now());
            Show(_undo[_undo.Count - 1]);
            _undo.RemoveAt(_undo.Count - 1);
            return true;
        }

        internal bool Redo()
        {
            if (!CanRedo) return false;
            _undo.Add(Now());
            Show(_redo.Pop());
            return true;
        }

        /// <summary>Undoes the last step for good, for a change that turned out not to be possible. Redo
        /// does not bring it back.</summary>
        internal bool TakeBack()
        {
            if (!Undo()) return false;
            _redo.Pop();
            return true;
        }

        /// <summary>Puts lines of their own below everything in the note. The caret stays where it is.</summary>
        internal bool Append(IReadOnlyList<string> lines) => lines.Count > 0 && Commit(
            _note.WithChildren([.. _note.Children, .. lines.Select(l => l.Length == 0 ? NoteNode.Paragraph() : NoteNode.Paragraph(NoteNode.Run(l)))]), Anchor, Caret);

        /// <summary>Makes everything the action does one undo step.</summary>
        internal void Group(Action edits)
        {
            if (_group++ == 0) (_groupSaved, _groupChanged, _groupStart) = (false, false, Now());
            try { edits(); }
            finally
            {
                if (--_group == 0)
                {
                    _typingRun = null;
                    if (_groupChanged) Changed?.Invoke();
                }
            }
        }

        private State Now() => new(_note, Anchor, Caret);

        private void Show(State state)
        {
            SetNote(state.Note);
            (Anchor, Caret) = (state.Anchor, state.Caret);
            _typingRun = null;
            _pending.Clear();
            Tell();
        }

        private void SetNote(NoteNode note)
        {
            _note = note;
            _blocks = null;
        }

        /// <summary>Takes an edited note in. Typing joins the undo step before it as long as nothing
        /// else happened in between.</summary>
        private bool Commit(NoteNode note, NotePosition anchor, NotePosition caret, string? typing = null)
        {
            if (ReferenceEquals(note, _note) || IsReadOnly) return false;
            bool joins = _group > 0 ? _groupSaved : typing != null && typing == _typingRun;
            if (!joins)
            {
                // A group may have moved the selection about before its first change.
                _undo.Add(_group > 0 ? _groupStart : Now());
                if (_undo.Count > UndoLimit) _undo.RemoveAt(0);
            }
            _groupSaved = true;
            _redo.Clear();
            SetNote(note);
            if (anchor == caret) anchor = caret = PastRules(caret);
            (Anchor, Caret) = (Inside(anchor), Inside(caret));
            _typingRun = typing;
            _pending.Clear();
            Tell();
            return true;
        }

        private bool Commit(NoteNode note, NotePosition caret, string? typing = null) => Commit(note, caret, caret, typing);

        private NoteNode With(NoteBlock block, params NoteNode[] blocks) => NoteTree.Replace(_note, block.Path, block.Path.Length, blocks);

        // ---- Typing ----

        /// <summary>Types text over the selection. Line ends in it start new lines.</summary>
        internal bool Insert(string text)
        {
            if (text.Length == 0) return DeleteSelection();
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length == 1 && !HasSelection) return InsertInLine(text, typing: true);
            Group(() =>
            {
                var pending = new Dictionary<string, string?>(_pending);
                DeleteSelection();
                foreach (var p in pending) _pending[p.Key] = p.Value;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0) BreakParagraph();
                    if (lines[i].Length > 0) InsertInLine(lines[i], typing: false);
                }
            });
            return true;
        }

        // A picture on a line of its own, or a rule, which only has the caret when there is nothing else in the note.
        private static bool HoldsNoText(NoteBlock block) => !block.IsParagraph || IsRule(block.Node);

        private bool IsBefore(NoteBlock block) => Caret.Offset == 0 && !block.IsParagraph;

        private bool InsertInLine(string text, bool typing)
        {
            var block = Blocks[Caret.Block];
            if (HoldsNoText(block))
            {
                // Text beside one gets a line of its own.
                var line = NoteNode.Paragraph(NoteNode.Run(text));
                bool before = IsBefore(block);
                return Commit(before ? With(block, line, block.Node) : With(block, block.Node, line),
                    new(Caret.Block + (before ? 0 : 1), text.Length));
            }
            var inlines = block.Node.Children;
            List<NoteNode> changed;
            if (_pending.Count > 0)
            {
                var run = NoteInlines.Runs(NoteInlines.Insert(inlines, Caret.Offset, "\u0001")).First(r => r.Text.IndexOf('\u0001') >= 0).WithText(text);
                changed = NoteInlines.InsertRun(inlines, Caret.Offset, Pending(run));
            }
            else changed = NoteInlines.Insert(inlines, Caret.Offset, text);
            return Commit(With(block, block.Node.WithChildren(changed)), new(Caret.Block, Caret.Offset + text.Length), typing ? "type" : null);
        }

        /// <summary>Enter. A list item becomes two, and an empty item leaves the list.</summary>
        internal bool BreakParagraph()
        {
            if (HasSelection)
            {
                Group(() => { DeleteSelection(); BreakParagraph(); });
                return true;
            }
            var block = Blocks[Caret.Block];
            if (HoldsNoText(block))
            {
                var line = NoteNode.Paragraph();
                return IsBefore(block)
                    ? Commit(With(block, line, block.Node), new(Caret.Block + 1, 0))
                    : Commit(With(block, block.Node, line), new(Caret.Block + 1, 0));
            }
            bool inItem = ParentOf(block).Kind == NodeKind.ListItem;
            if (inItem && block.Length == 0 && ParentOf(block).Children.Count == 1) return Outdent();

            var (before, after) = NoteInlines.Split(block.Node.Children, Caret.Offset);
            // The line left empty keeps the format that was being typed.
            var run = NoteInlines.Runs(before).LastOrDefault() ?? NoteInlines.Runs(after).FirstOrDefault();
            if (after.Count == 0 && run != null) after.Add(run.WithText(""));
            if (before.Count == 0 && run != null) before.Add(run.WithText(""));
            var first = block.Node.WithChildren(before);
            var second = block.Node.WithChildren(after);
            NoteNode note;
            if (!inItem) note = With(block, first, second);
            else
            {
                int depth = block.Path.Length - 1, at = block.Path[depth];
                var item = ParentOf(block);
                note = NoteTree.Replace(_note, block.Path, depth,
                    item.WithChildren([.. item.Children.Take(at), first]),
                    item.WithChildren([second, .. item.Children.Skip(at + 1)]));
            }
            return Commit(note, new(Caret.Block + 1, 0));
        }

        /// <summary>Shift+Enter: a new line in the same paragraph.</summary>
        internal bool BreakLine() => InsertInline(NoteNode.Create(NodeKind.LineBreak));

        /// <summary>Puts something that is not text into the line, such as a picture.</summary>
        internal bool InsertInline(NoteNode inline)
        {
            if (HasSelection)
            {
                Group(() => { DeleteSelection(); InsertInline(inline); });
                return true;
            }
            var block = Blocks[Caret.Block];
            if (HoldsNoText(block))
            {
                var line = NoteNode.Paragraph(inline);
                bool first = IsBefore(block);
                return Commit(first ? With(block, line, block.Node) : With(block, block.Node, line), new(Caret.Block + (first ? 0 : 1), 1));
            }
            var (before, after) = NoteInlines.Split(block.Node.Children, Caret.Offset);
            return Commit(With(block, block.Node.WithChildren(NoteInlines.Join(before, [inline], after))), new(Caret.Block, Caret.Offset + 1));
        }

        // ---- Deleting ----

        /// <summary>Nothing is selected afterwards, even when there was nothing in the selection to
        /// delete, such as the gap between a line and the table cell below it.</summary>
        internal bool DeleteSelection()
        {
            if (!HasSelection) return false;
            if (CellBlock is { } cells) return WholeTable(cells) ? DeleteTableOf(cells) : DeleteCells(cells);
            if (Delete(Start, End)) return true;
            MoveTo(Start);
            return false;
        }

        /// <summary>For keyboards that replace a word by deleting it and then typing: what is typed next
        /// belongs to the same undo step.</summary>
        internal bool DeleteToReplace() => HasSelection && (CellBlock is { } cells
            ? WholeTable(cells) ? DeleteTableOf(cells, "type") : DeleteCells(cells, "type")
            : Delete(Start, End, "type"));

        private bool Delete(NotePosition from, NotePosition to, string? typing = null, bool keepLastFormat = false)
        {
            var first = Blocks[from.Block];
            var last = Blocks[to.Block];
            var note = NoteTree.Cut(_note, Blocks, from, to);
            bool join = from.Block != to.Block && first.IsParagraph && last.IsParagraph && NoteTree.SameCell(_note, first, last) &&
                // With everything gone there is nothing left to join.
                !(from.Offset == 0 && to.Offset == last.Length && NoteTree.BlocksOf(note).Count <= from.Block);
            if (join)
            {
                var blocks = NoteTree.BlocksOf(note);
                // What is left of the first line and the last one are neighbors now.
                if (from.Block + 1 < blocks.Count) note = JoinLines(note, blocks[from.Block], blocks[from.Block + 1], keepLastFormat);
            }
            return Commit(note, from, typing);
        }

        /// <summary>Two lines become one, in the place of the first.</summary>
        private static NoteNode JoinLines(NoteNode note, NoteBlock first, NoteBlock last, bool keepLastFormat)
        {
            // An empty line disappears into the one below it, which keeps its own alignment and spacing. A rule
            // never passes on its look, which no text could be read in.
            var format = IsRule(last.Node) ? IsRule(first.Node) ? NoteNode.Paragraph() : first.Node
                : IsRule(first.Node) || (keepLastFormat && first.Length == 0) ? last.Node : first.Node;
            var joined = format.WithChildren(NoteInlines.Join(first.Node.Children, last.Node.Children));

            // Anything under the same list item as the second line comes along, such as a nested list.
            int depth = last.Path.Length - 1;
            var parent = NoteTree.At(note, last.Path, depth);
            bool sameParent = first.Path.Length == last.Path.Length && first.Path.Take(depth).SequenceEqual(last.Path.Take(depth));
            NoteNode[] carried = [];
            if (!sameParent && parent.Kind == NodeKind.ListItem && last.Path[depth] == 0)
            {
                carried = [.. parent.Children.Skip(1)];
                note = NoteTree.Replace(note, last.Path, depth);
            }
            else note = NoteTree.Replace(note, last.Path, last.Path.Length);
            note = NoteTree.Replace(note, first.Path, first.Path.Length, [joined, .. carried]);

            // A line that stood between two lists of one kind no longer does, so they close up.
            if (!sameParent && first.Path.Length > last.Path.Length && first.Path.Take(depth).SequenceEqual(last.Path.Take(depth)))
            {
                var around = NoteTree.At(note, first.Path, depth);
                int at = first.Path[depth];
                var list = around.Children[at];
                if (at + 1 == last.Path[depth] && at + 1 < around.Children.Count && around.Children[at + 1] is { Kind: NodeKind.List } next &&
                    list.Kind == NodeKind.List && list["MarkerStyle"] == next["MarkerStyle"])
                {
                    int[] second = [.. first.Path.Take(depth), at + 1];
                    note = NoteTree.Replace(note, second, depth + 1);
                    note = NoteTree.Replace(note, first.Path, depth + 1, list.WithChildren([.. list.Children, .. next.Children]));
                }
            }
            return note;
        }

        internal bool Backspace()
        {
            if (HasSelection) return DeleteSelection();
            PastFloats(-1);
            var block = Blocks[Caret.Block];
            if (Caret.Offset > 0)
            {
                if (!block.IsParagraph) return Commit(With(block, NoteNode.Paragraph()), new(Caret.Block, 0));
                int from = TextSteps.Backspace(NoteInlines.Text(block.Node), Caret.Offset);
                return Delete(new(Caret.Block, from), Caret, "backspace");
            }
            if (block.IsParagraph && ParentOf(block).Kind == NodeKind.ListItem)
            {
                int at = block.Path[block.Path.Length - 1], item = block.Path[block.Path.Length - 2];
                // The bullet goes first and the line stays under the item above; the next one takes
                // the line out of the list.
                return at == 0 && item > 0 ? IntoItemAbove(block) : OutOfList(Caret.Block);
            }
            if (Caret.Block == 0) return false;
            var above = Blocks[Caret.Block - 1];
            if (!NoteTree.SameCell(_note, above, block)) return false;
            if (!above.IsParagraph) return Commit(With(above), new(Caret.Block - 1, 0));
            if (!block.IsParagraph)
            {
                if (above.Length > 0) return Move(new(Caret.Block - 1, above.Length));
                return Commit(With(above), new(Caret.Block - 1, 0));
            }
            return Delete(new(Caret.Block - 1, above.Length), Caret, keepLastFormat: true);
        }

        internal bool DeleteForward()
        {
            if (HasSelection) return DeleteSelection();
            PastFloats(1);
            var block = Blocks[Caret.Block];
            if (Caret.Offset < block.Length)
            {
                if (!block.IsParagraph) return Commit(With(block, NoteNode.Paragraph()), new(Caret.Block, 0));
                return Delete(Caret, new(Caret.Block, TextSteps.Next(NoteInlines.Text(block.Node), Caret.Offset)), "delete");
            }
            if (Caret.Block + 1 >= Blocks.Count) return false;
            var below = Blocks[Caret.Block + 1];
            if (!NoteTree.SameCell(_note, block, below)) return false;
            if (!below.IsParagraph) return Commit(With(below), Caret);
            if (!block.IsParagraph) return below.Length == 0 ? Commit(With(below), Caret) : Move(new(Caret.Block + 1, 0));
            return Delete(Caret, new(Caret.Block + 1, 0), keepLastFormat: true);
        }

        private bool Move(NotePosition caret)
        {
            MoveTo(caret);
            return true;
        }

        private NoteNode ParentOf(NoteBlock block) => NoteTree.At(_note, block.Path, block.Path.Length - 1);
    }
}
