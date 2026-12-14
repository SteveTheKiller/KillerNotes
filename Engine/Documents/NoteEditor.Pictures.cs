namespace KillerNotes.Documents
{
    // Pictures that are already in the note.
    internal sealed partial class NoteEditor
    {
        /// <summary>The picture that starts at a position, or null when something else does.</summary>
        internal NoteNode? PictureAt(NotePosition at) => HolderAt(at) is { } holder ? PictureIn(holder) : null;

        private static NoteNode? PictureIn(NoteNode holder) =>
            holder.Kind == NodeKind.Image ? holder : holder.Descendants().FirstOrDefault(n => n.Kind == NodeKind.Image);

        // A picture, or what it was put in when it was read, such as an InlineUIContainer.
        private NoteNode? HolderAt(NotePosition at)
        {
            if (at.Block < 0 || at.Block >= Blocks.Count || at.Offset < 0) return null;
            var block = Blocks[at.Block];
            if (!block.IsParagraph) return block.Node;
            if (at.Offset >= block.Length) return null;
            var node = NoteInlines.Slice(block.Node.Children, at.Offset, at.Offset + 1).FirstOrDefault(n => NoteInlines.Length(n) > 0);
            while (node != null && NoteInlines.IsSpan(node.Kind)) node = node.Children.FirstOrDefault(n => NoteInlines.Length(n) > 0);
            return node == null || node.Kind == NodeKind.Run ? null : node;
        }

        /// <summary>Puts another picture in the place of the one that starts at a position. What holds it
        /// stays, and so do the caret and the selection.</summary>
        internal bool ReplacePicture(NotePosition at, NoteNode picture)
        {
            if (PictureAt(at) is not { } old) return false;
            var block = Blocks[at.Block];
            if (!block.IsParagraph) return Commit(With(block, Swap(block.Node, old, picture)), Anchor, Caret);
            var (before, rest) = NoteInlines.Split(block.Node.Children, at.Offset);
            var (one, after) = NoteInlines.Split(rest, 1);
            return Commit(With(block, block.Node.WithChildren(NoteInlines.Join(before, [.. one.Select(n => Swap(n, old, picture))], after))), Anchor, Caret);
        }

        private static NoteNode Swap(NoteNode node, NoteNode old, NoteNode with) =>
            ReferenceEquals(node, old) ? with :
            node.Children.Count == 0 ? node :
            node.WithChildren([.. node.Children.Select(child => Swap(child, old, with))]);
    }
}
