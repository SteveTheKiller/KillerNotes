namespace KillerNotes.Documents
{
    /// <summary>
    /// A note's caret is stored as the Windows app counts it: WPF's text symbols from the start of the
    /// document, where a character is one, and so are the start and the end of every element and the
    /// control inside a container. This turns such a count into a position here and back, so a note opens
    /// where it was left, whichever app it was left in.
    /// </summary>
    internal static class NoteSymbols
    {
        /// <summary>How many symbols come before a position.</summary>
        internal static int Of(NoteNode note, NotePosition at)
        {
            int found = 0;
            Walk(note, (position, symbol) =>
            {
                if (position > at) return false;
                found = symbol;
                return true;
            });
            return found;
        }

        /// <summary>The last position that a count of symbols has reached.</summary>
        internal static NotePosition At(NoteNode note, int symbols)
        {
            NotePosition found = default;
            Walk(note, (position, symbol) =>
            {
                if (symbol > symbols) return false;
                found = position;
                return true;
            });
            return found;
        }

        // Tells every position of the note in order, with the symbols before it, until the visitor says no.
        private static void Walk(NoteNode note, Func<NotePosition, int, bool> visit)
        {
            int symbol = 0, block = 0;
            bool Blocks(NoteNode parent)
            {
                foreach (var child in parent.Children)
                {
                    if (NoteTree.Holds(child.Kind))
                    {
                        symbol++;
                        if (!Blocks(child)) return false;
                        symbol++;
                        continue;
                    }
                    int offset = 0;
                    if (child.Kind == NodeKind.Paragraph)
                    {
                        symbol++;
                        if (!visit(new(block, 0), symbol) || !Inlines(child, ref offset)) return false;
                        symbol++;
                    }
                    else
                    {
                        if (!visit(new(block, 0), symbol)) return false;
                        symbol += Size(child);
                        if (!visit(new(block, 1), symbol)) return false;
                    }
                    block++;
                }
                return true;
            }
            bool Inlines(NoteNode parent, ref int offset)
            {
                foreach (var child in parent.Children)
                {
                    if (child.Kind == NodeKind.Run)
                    {
                        symbol++;
                        for (int i = 0; i <= child.Text.Length; i++)
                        {
                            if (!visit(new(block, offset + i), symbol)) return false;
                            if (i < child.Text.Length) symbol++;
                        }
                        offset += child.Text.Length;
                        symbol++;
                    }
                    else if (NoteInlines.IsSpan(child.Kind))
                    {
                        symbol++;
                        if (!Inlines(child, ref offset)) return false;
                        symbol++;
                    }
                    else
                    {
                        symbol += Size(child);
                        if (!visit(new(block, ++offset), symbol)) return false;
                    }
                }
                return true;
            }
            Blocks(note);
        }

        // Everything inside an element the caret cannot go into, such as a floated picture's own paragraphs.
        private static int Size(NoteNode node) => node.Kind switch
        {
            NodeKind.Run => node.Text.Length + 2,
            NodeKind.Image or NodeKind.Unknown => 1,   // a control, which is one symbol in its container
            _ => 2 + node.Children.Sum(Size),
        };
    }
}
