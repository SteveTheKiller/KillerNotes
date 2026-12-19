namespace KillerNotes.Documents
{
    /// <summary>A place in a note: which line block, counted through the whole note, and how many
    /// positions into it (NoteInlines).</summary>
    internal readonly record struct NotePosition(int Block, int Offset) : IComparable<NotePosition>
    {
        public int CompareTo(NotePosition other) => Block != other.Block ? Block.CompareTo(other.Block) : Offset.CompareTo(other.Offset);
        public static bool operator <(NotePosition a, NotePosition b) => a.CompareTo(b) < 0;
        public static bool operator >(NotePosition a, NotePosition b) => a.CompareTo(b) > 0;
        public static bool operator <=(NotePosition a, NotePosition b) => a.CompareTo(b) <= 0;
        public static bool operator >=(NotePosition a, NotePosition b) => a.CompareTo(b) >= 0;
    }

    /// <summary>A block the caret can be in: a paragraph, or a picture or unknown element standing on
    /// its own line, which is one position wide. Path is the child number at each level from the root.</summary>
    internal sealed record NoteBlock(NoteNode Node, int[] Path)
    {
        public bool IsParagraph => Node.Kind == NodeKind.Paragraph;
        public int Length => NoteInlines.Length(Node);
    }

    /// <summary>Finding blocks in a note and putting changed ones back.</summary>
    internal static class NoteTree
    {
        internal static bool Holds(NodeKind kind) => kind is NodeKind.Section or NodeKind.List or NodeKind.ListItem or
            NodeKind.Table or NodeKind.TableRowGroup or NodeKind.TableRow or NodeKind.TableCell;

        /// <summary>Every block the caret can be in, in reading order.</summary>
        internal static List<NoteBlock> BlocksOf(NoteNode root)
        {
            var blocks = new List<NoteBlock>();
            void Walk(NoteNode parent, int[] path)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                {
                    var child = parent.Children[i];
                    int[] at = [.. path, i];
                    if (Holds(child.Kind)) Walk(child, at); else blocks.Add(new NoteBlock(child, at));
                }
            }
            Walk(root, []);
            return blocks;
        }

        /// <summary>The note without the sections, lists and tables that have no place for the caret, which no command
        /// could reach. An empty table cell gets a line, so that the grid stays.</summary>
        internal static NoteNode WithoutEmpty(NoteNode node)
        {
            if (!Holds(node.Kind)) return node;
            var children = new List<NoteNode>();
            bool changed = false;
            foreach (var child in node.Children)
            {
                var kept = WithoutEmpty(child);
                if (kept.Kind == NodeKind.TableCell && kept.Children.Count == 0) kept = kept.WithChildren([NoteNode.Paragraph()]);
                changed |= !ReferenceEquals(kept, child);
                // A row can be empty when every cell in it is covered from above.
                if (kept.Kind is NodeKind.Section or NodeKind.List or NodeKind.ListItem or NodeKind.Table && !HasLine(kept)) changed = true;
                else children.Add(kept);
            }
            return changed ? node.WithChildren(children) : node;
        }

        private static bool HasLine(NoteNode node) => !Holds(node.Kind) || node.Children.Any(HasLine);

        internal static NoteNode At(NoteNode root, int[] path, int depth)
        {
            for (int i = 0; i < depth; i++) root = root.Children[path[i]];
            return root;
        }

        /// <summary>How deep the nearest element of a kind is around a block, or -1. The depth is the
        /// number of path steps that lead to it.</summary>
        internal static int DepthOf(NoteNode root, int[] path, NodeKind kind, int below = int.MaxValue)
        {
            int found = -1;
            for (int depth = 1; depth < path.Length && depth < below; depth++)
            {
                root = root.Children[path[depth - 1]];
                if (root.Kind == kind) found = depth;
            }
            return found;
        }

        /// <summary>Swaps the element that depth steps of the path lead to for others, or for none.
        /// Whatever that leaves empty goes too, except a table cell, which keeps an empty line.</summary>
        internal static NoteNode Replace(NoteNode root, int[] path, int depth, params NoteNode[] with) =>
            Replace(root, path, 0, depth, with)!;

        private static NoteNode? Replace(NoteNode node, int[] path, int at, int depth, NoteNode[] with)
        {
            var children = node.Children.ToList();
            int index = path[at];
            if (at == depth - 1)
            {
                children.RemoveAt(index);
                children.InsertRange(index, with);
            }
            else if (Replace(children[index], path, at + 1, depth, with) is { } changed) children[index] = changed;
            else children.RemoveAt(index);
            return children.Count > 0 ? node.WithChildren(children) : Emptied(node, root: at == 0);
        }

        private static NoteNode? Emptied(NoteNode node, bool root) =>
            root || node.Kind == NodeKind.TableCell ? node.WithChildren([NoteNode.Paragraph()]) : null;

        /// <summary>The number of the first caret block at or after the start of an element.</summary>
        internal static int FirstBlock(IReadOnlyList<NoteBlock> blocks, int[] path, int depth)
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                int order = 0;
                for (int d = 0; d < depth && d < blocks[i].Path.Length && order == 0; d++) order = blocks[i].Path[d].CompareTo(path[d]);
                if (order >= 0) return i;
            }
            return Math.Max(0, blocks.Count - 1);
        }

        /// <summary>True when two blocks are in the same table cell, or both outside every table.</summary>
        internal static bool SameCell(NoteNode root, NoteBlock a, NoteBlock b)
        {
            int depth = DepthOf(root, a.Path, NodeKind.TableCell);
            return depth == DepthOf(root, b.Path, NodeKind.TableCell) && (depth < 0 || a.Path.Take(depth).SequenceEqual(b.Path.Take(depth)));
        }

        // ---- Taking out a range ----

        /// <summary>The note without what lies between two positions. Table cells the range touches
        /// are emptied and the grid stays, unless the range covers the whole table.</summary>
        internal static NoteNode Cut(NoteNode root, IReadOnlyList<NoteBlock> blocks, NotePosition from, NotePosition to) =>
            Keep(root, blocks, from, to, inside: false) ?? root.WithChildren([NoteNode.Paragraph()]);

        /// <summary>Only what lies between two positions, with the lists and tables around it.</summary>
        internal static NoteNode Extract(NoteNode root, IReadOnlyList<NoteBlock> blocks, NotePosition from, NotePosition to) =>
            Keep(root, blocks, from, to, inside: true) ?? root.WithChildren([NoteNode.Paragraph()]);

        private static NoteNode? Keep(NoteNode root, IReadOnlyList<NoteBlock> blocks, NotePosition from, NotePosition to, bool inside)
        {
            int number = 0;
            NoteNode? Walk(NoteNode node, bool top)
            {
                if (!Holds(node.Kind)) return Block(node, number++);
                int first = number;
                var children = new List<NoteNode>();
                bool changed = false;
                foreach (var child in node.Children)
                {
                    var kept = Walk(child, top: false);
                    changed |= !ReferenceEquals(kept, child);
                    if (kept != null) children.Add(kept);
                }
                int last = number - 1;
                if (!changed) return node;
                if (!inside && last >= first)
                {
                    if (node.Kind == NodeKind.Table && Covers(first, last)) return null;
                    // Rows and cells only go with their table.
                    if (node.Kind == NodeKind.TableCell && children.Count == 0) return node.WithChildren([NoteNode.Paragraph()]);
                }
                return children.Count > 0 || top ? node.WithChildren(children.Count > 0 ? children : [NoteNode.Paragraph()]) : null;
            }

            // A table of one line only goes when the range reaches past it, so deleting all the text
            // of a single cell leaves the cell.
            bool Covers(int first, int last) =>
                from <= new NotePosition(first, 0) && to >= new NotePosition(last, blocks[last].Length) &&
                (last > first || from.Block < first || to.Block > last);

            NoteNode? Block(NoteNode node, int at)
            {
                if (at < from.Block || at > to.Block) return inside ? null : node;
                int length = blocks[at].Length, start = at == from.Block ? from.Offset : 0, end = at == to.Block ? to.Offset : length;
                if (node.Kind != NodeKind.Paragraph) return (start == 0 && end == length) == inside ? node : null;
                if (inside) return start == 0 && end == length ? node : node.WithChildren(NoteInlines.Slice(node.Children, start, end));
                if (at > from.Block && at < to.Block) return null;
                if (start == end) return node;
                var left = NoteInlines.Split(node.Children, start).Before;
                var right = NoteInlines.Split(node.Children, end).After;
                var rest = NoteInlines.Join(left, right);
                // An emptied line keeps the format of its first character for whatever is typed next.
                if (rest.Count == 0 && NoteInlines.Runs(node).FirstOrDefault() is { } run) rest.Add(run.WithText(""));
                return node.WithChildren(rest);
            }

            return Walk(root, top: true);
        }
    }
}
