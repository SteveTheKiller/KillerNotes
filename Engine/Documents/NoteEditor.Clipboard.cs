namespace KillerNotes.Documents
{
    // Copying part of a note and putting it somewhere else, formatting and all.
    internal sealed partial class NoteEditor
    {
        /// <summary>The selection as a note of its own. Text from inside one line or one table cell
        /// comes without the list or table around it.</summary>
        internal NoteNode Copy()
        {
            if (CellBlock is { } cells) return CopyCells(cells);
            var first = Blocks[Start.Block];
            if (Start.Block == End.Block && first.IsParagraph)
                return _note.WithChildren([first.Node.WithChildren(NoteInlines.Slice(first.Node.Children, Start.Offset, End.Offset))]);
            var copy = NoteTree.Extract(_note, Blocks, Start, End);
            int cell = NoteTree.DepthOf(_note, first.Path, NodeKind.TableCell);
            if (cell < 0 || !NoteTree.SameCell(_note, first, Blocks[End.Block])) return copy;
            var inside = copy;
            for (int depth = 0; depth < cell; depth++) inside = inside.Children[0];   // nothing else was taken on the way down
            return copy.WithChildren(inside.Children);
        }

        /// <summary>Puts a note in place of the selection. One line goes into the line the caret is on;
        /// more than one splits it, and the first and last join the two halves.</summary>
        internal bool Paste(NoteNode note)
        {
            note = NoteTree.WithoutEmpty(note);
            if (note.Children.Count == 0) return false;
            if (HasSelection)
            {
                Group(() => { DeleteSelection(); Paste(note); });
                return true;
            }
            var block = Blocks[Caret.Block];
            var pasted = note.Children.ToList();
            if (HoldsNoText(block))
            {
                bool before = IsBefore(block);
                var with = before ? pasted.Concat([block.Node]) : new[] { block.Node }.Concat(pasted);
                return CommitPaste(With(block, [.. with]), note, Caret.Block + (before ? 0 : 1));
            }

            var (left, right) = NoteInlines.Split(block.Node.Children, Caret.Offset);
            // A rule takes no text, so it is put between lines like a list or a table.
            bool TakesText(NoteNode pastedLine) => pastedLine.Kind == NodeKind.Paragraph && !IsRule(pastedLine);
            if (pasted.Count == 1 && TakesText(pasted[0]))
            {
                // An empty line takes the pasted one whole, with its alignment and spacing.
                var line = block.Length == 0 ? pasted[0] : block.Node.WithChildren(NoteInlines.Join(left, pasted[0].Children, right));
                return Commit(With(block, line), new(Caret.Block, Caret.Offset + NoteInlines.Length(pasted[0])));
            }

            int first = Caret.Block;
            var caret = NoteTree.BlocksOf(note);
            var end = new NotePosition(caret.Count - 1, caret[caret.Count - 1].Length);
            if (NoteInlines.Length(left) > 0)
            {
                if (TakesText(pasted[0]))
                {
                    if (end.Block == 0) end = new(0, end.Offset + NoteInlines.Length(left));
                    pasted[0] = block.Node.WithChildren(NoteInlines.Join(left, pasted[0].Children));
                }
                else
                {
                    pasted.Insert(0, block.Node.WithChildren(left));
                    first++;
                }
            }
            if (NoteInlines.Length(right) > 0)
            {
                int last = pasted.Count - 1;
                if (TakesText(pasted[last])) pasted[last] = pasted[last].WithChildren(NoteInlines.Join(pasted[last].Children, right));
                else pasted.Add(block.Node.WithChildren(right));
            }
            return Commit(WithLineAtEnd(With(block, [.. pasted])), new(first + end.Block, end.Offset));
        }

        private bool CommitPaste(NoteNode changed, NoteNode note, int first)
        {
            var blocks = NoteTree.BlocksOf(note);
            return Commit(WithLineAtEnd(changed), new(first + blocks.Count - 1, blocks[blocks.Count - 1].Length));
        }
    }
}
