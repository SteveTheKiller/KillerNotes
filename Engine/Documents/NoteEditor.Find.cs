using System.Text;

namespace KillerNotes.Documents
{
    // The note as one string to search in, and replacing what was found there.
    internal sealed partial class NoteEditor
    {
        private string? _flat;
        private int[] _flatStarts = [];   // where each block starts in it
        private NoteNode? _flatOf;

        /// <summary>The note's characters with a line end after each block, so that nothing is found across two
        /// lines by accident. Whatever is not text is NoteInlines.Object.</summary>
        internal string Flat
        {
            get
            {
                if (_flat != null && ReferenceEquals(_flatOf, _note)) return _flat;
                var text = new StringBuilder();
                _flatStarts = new int[Blocks.Count];
                for (int i = 0; i < Blocks.Count; i++)
                {
                    _flatStarts[i] = text.Length;
                    if (Blocks[i].IsParagraph) text.Append(NoteInlines.Text(Blocks[i].Node)); else text.Append(NoteInlines.Object);
                    text.Append('\n');
                }
                _flatOf = _note;
                return _flat = text.ToString();
            }
        }

        /// <summary>The position in the note of a place in Flat.</summary>
        internal NotePosition AtFlat(int offset)
        {
            _ = Flat;
            int at = Array.BinarySearch(_flatStarts, offset);
            int block = Math.Max(0, at >= 0 ? at : ~at - 1);
            return Inside(new(block, offset - _flatStarts[block]));
        }

        /// <summary>The selected characters, as they are in Flat.</summary>
        internal string SelectedText
        {
            get
            {
                string flat = Flat;
                int from = _flatStarts[Start.Block] + Start.Offset;
                return flat.Substring(from, _flatStarts[End.Block] + End.Offset - from);
            }
        }

        /// <summary>Replaces places in Flat, given in order and not overlapping, as one undo step. New text takes
        /// the formatting of the first character it replaces. Returns how many were replaced: one that holds
        /// a picture is left alone.</summary>
        internal int Replace(IReadOnlyList<(int Start, int Length, string Text)> edits)
        {
            string flat = Flat;
            int done = 0;
            // Every place is worked out first, and the last one changed first, so that each is still right in its turn.
            var places = edits.Select(e => (From: AtFlat(e.Start), To: AtFlat(e.Start + e.Length))).ToList();
            Group(() =>
            {
                for (int i = edits.Count - 1; i >= 0; i--)
                    if (flat.IndexOf(NoteInlines.Object, edits[i].Start, edits[i].Length) < 0 && Replace(places[i].From, places[i].To, edits[i].Text)) done++;
            });
            return done;
        }

        private bool Replace(NotePosition from, NotePosition to, string text)
        {
            if (from.Block != to.Block || text.IndexOfAny(['\r', '\n']) >= 0)
            {
                var was = _note;
                (Anchor, Caret) = (from, to);
                Insert(text);
                return !ReferenceEquals(was, _note);
            }
            var block = Blocks[from.Block];
            if (!block.IsParagraph) return false;
            var inlines = block.Node.Children;
            var changed = NoteInlines.Join(NoteInlines.Split(inlines, from.Offset).Before,
                Retype(NoteInlines.Slice(inlines, from.Offset, to.Offset), text), NoteInlines.Split(inlines, to.Offset).After);
            return Commit(With(block, block.Node.WithChildren(changed)), new(from.Block, from.Offset + text.Length));
        }

        // The first run with other text, and the spans around it.
        private static List<NoteNode> Retype(IReadOnlyList<NoteNode> nodes, string text)
        {
            if (nodes.FirstOrDefault(n => NoteInlines.Length(n) > 0) is not { } first) return [NoteNode.Run(text)];
            return [first.Kind == NodeKind.Run ? first.WithText(text) : first.WithChildren(Retype(first.Children, text))];
        }
    }
}
