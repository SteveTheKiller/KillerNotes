namespace KillerNotes.Documents
{
    // Bulleted and numbered lists. Markers are named as WPF names them: Disc, Decimal and so on.
    internal sealed partial class NoteEditor
    {
        /// <summary>Makes the selected lines a list. Lines already in a list of this kind come out of
        /// it, and a list of another kind changes to this one.</summary>
        internal bool ToggleList(string marker)
        {
            var lines = Enumerable.Range(Start.Block, LastSelected - Start.Block + 1).ToList();
            var lists = lines.Select(i => ListAround(Blocks[i])).ToList();
            if (lists.All(depth => depth > 0))
            {
                bool same = lines.Zip(lists, (i, depth) => NoteTree.At(_note, Blocks[i].Path, depth)["MarkerStyle"] ?? "Disc").All(m => m == marker);
                bool changed = false;
                if (same)
                {
                    // Once for each item: a second line of one comes out along with the first.
                    var items = lines.Where((i, k) => k == 0 || !ItemAround(i).SequenceEqual(ItemAround(lines[k - 1]))).ToList();
                    Group(() => { foreach (int i in items) changed |= OutOfList(i); });
                }
                else
                {
                    var note = _note;
                    for (int k = 0; k < lines.Count; k++)
                    {
                        var path = Blocks[lines[k]].Path;
                        var list = NoteTree.At(note, path, lists[k]);
                        if (list["MarkerStyle"] != marker) note = NoteTree.Replace(note, path, lists[k], list.With("MarkerStyle", marker));
                    }
                    changed = Commit(note, Anchor, Caret);
                }
                return changed;
            }

            // Lines that stand together become one list. Lines in a list already stay as they are.
            var result = _note;
            for (int last = lines.Count - 1; last >= 0; last--)
            {
                if (lists[last] > 0) continue;
                var path = Blocks[lines[last]].Path;
                int depth = path.Length - 1, first = last;
                while (first > 0 && lists[first - 1] <= 0 && Blocks[lines[first - 1]].Path is { } above && above.Length == path.Length &&
                       above.Take(depth).SequenceEqual(path.Take(depth)) && above[depth] == path[depth] - (last - first) - 1) first--;
                var items = lines.Skip(first).Take(last - first + 1).Select(i => NoteNode.Create(NodeKind.ListItem, Blocks[i].Node)).ToArray();
                // From the bottom up, so the paths of the lines above stay right.
                for (int i = last; i > first; i--) result = NoteTree.Replace(result, Blocks[lines[i]].Path, depth + 1);
                result = NoteTree.Replace(result, Blocks[lines[first]].Path, depth + 1,
                    NoteNode.Create(NodeKind.List, items).With("MarkerStyle", marker));
                last = first;
            }
            return Commit(result, Anchor, Caret);
        }

        /// <summary>Moves the selected items one level in, under the item above them.</summary>
        internal bool Indent()
        {
            bool changed = false;
            Group(() =>
            {
                foreach (int line in ItemLines()) changed |= Indent(line);
            });
            return changed;
        }

        /// <summary>Moves the selected items one level out, and out of the list at the first level.</summary>
        internal bool Outdent()
        {
            bool changed = false;
            Group(() =>
            {
                // From the bottom up: each one lands right under the same parent, so they keep their order.
                foreach (int line in Enumerable.Reverse(ItemLines())) changed |= Outdent(line);
            });
            return changed;
        }

        // The first line of each selected item. An item whose parent is selected moves with it.
        private List<int> ItemLines()
        {
            var lines = new List<int>();
            var taken = new List<int[]>();
            for (int i = Start.Block; i <= LastSelected; i++)
            {
                var path = Blocks[i].Path;
                int item = NoteTree.DepthOf(_note, path, NodeKind.ListItem);
                if (item <= ListFloor(path) || taken.Any(t => t.Length <= path.Length && t.SequenceEqual(path.Take(t.Length)))) continue;
                taken.Add([.. path.Take(item)]);
                lines.Add(i);
            }
            return lines;
        }

        private bool Indent(int line)
        {
            var path = Blocks[line].Path;
            int item = NoteTree.DepthOf(_note, path, NodeKind.ListItem), at = path[item - 1];
            if (at == 0) return false;   // nothing above to go under
            var list = NoteTree.At(_note, path, item - 1);
            var above = list.Children[at - 1];
            var moved = list.Children[at];
            var lastBlock = above.Children.LastOrDefault();
            above = lastBlock?.Kind == NodeKind.List
                ? above.WithChildren([.. above.Children.Take(above.Children.Count - 1), lastBlock.WithChildren([.. lastBlock.Children, moved])])
                : above.WithChildren([.. above.Children, NoteNode.Create(NodeKind.List, moved).With("MarkerStyle", list["MarkerStyle"] ?? "Disc")]);
            var changed = list.WithChildren([.. list.Children.Take(at - 1), above, .. list.Children.Skip(at + 1)]);
            return Commit(ReplaceAt(path, item - 1, changed), Anchor, Caret);
        }

        private bool Outdent(int line)
        {
            var path = Blocks[line].Path;
            int item = NoteTree.DepthOf(_note, path, NodeKind.ListItem);
            int outer = NoteTree.DepthOf(_note, path, NodeKind.ListItem, below: item);
            if (outer <= ListFloor(path)) return OutOfList(line);

            // The items after it stay where they are on the page, now as its own nested list.
            var list = NoteTree.At(_note, path, item - 1);
            var moved = list.Children[path[item - 1]];
            var after = list.Children.Skip(path[item - 1] + 1).ToArray();
            if (after.Length > 0) moved = moved.WithChildren([.. moved.Children, list.WithChildren(after).With("StartIndex", null)]);
            var parent = NoteTree.At(_note, path, outer);
            int listAt = path[item - 2];
            var rest = parent.Children.Skip(listAt + 1).ToArray();   // whatever the parent had below the list
            if (rest.Length > 0) moved = moved.WithChildren([.. moved.Children, .. rest]);
            var kept = list.Children.Take(path[item - 1]).ToArray();
            parent = parent.WithChildren([.. parent.Children.Take(listAt), .. kept.Length > 0 ? [list.WithChildren(kept)] : Array.Empty<NoteNode>()]);
            NoteNode[] with = parent.Children.Count > 0 ? [parent, moved] : [moved];
            return Commit(NoteTree.Replace(_note, path, outer, with), Anchor, Caret);
        }

        /// <summary>Takes a line, and whatever follows it in its item, out of the list it is in. The
        /// items after it become a list of their own.</summary>
        private bool OutOfList(int line)
        {
            var path = Blocks[line].Path;
            int item = NoteTree.DepthOf(_note, path, NodeKind.ListItem);
            if (item <= ListFloor(path)) return false;
            var list = NoteTree.At(_note, path, item - 1);
            var node = list.Children[path[item - 1]];
            int at = path[item];
            var before = list.Children.Take(path[item - 1]).ToList();
            if (at > 0) before.Add(node.WithChildren([.. node.Children.Take(at)]));
            var after = list.Children.Skip(path[item - 1] + 1).ToArray();
            var with = new List<NoteNode>();
            if (before.Count > 0) with.Add(list.WithChildren(before));
            with.AddRange(node.Children.Skip(at));
            if (after.Length > 0) with.Add(list.WithChildren(after).With("StartIndex", null));
            return Commit(ReplaceAt(path, item - 1, [.. with]), Anchor, Caret);
        }

        // The item's lines move to the end of the item above, where they have no bullet of their own.
        private bool IntoItemAbove(NoteBlock block)
        {
            int item = block.Path.Length - 1, at = block.Path[item - 1];
            var list = NoteTree.At(_note, block.Path, item - 1);
            var above = list.Children[at - 1];
            above = above.WithChildren([.. above.Children, .. list.Children[at].Children]);
            return Commit(ReplaceAt(block.Path, item - 1,
                list.WithChildren([.. list.Children.Take(at - 1), above, .. list.Children.Skip(at + 1)])), Caret);
        }

        private NoteNode ReplaceAt(int[] path, int depth, params NoteNode[] with) => NoteTree.Replace(_note, path, depth, with);

        /// <summary>The depth of the list a line is in, or -1. A list outside the table the line is in
        /// does not count.</summary>
        private int ListAround(NoteBlock block)
        {
            int depth = NoteTree.DepthOf(_note, block.Path, NodeKind.List);
            return depth > ListFloor(block.Path) ? depth : -1;
        }

        private IEnumerable<int> ItemAround(int line) =>
            Blocks[line].Path.Take(NoteTree.DepthOf(_note, Blocks[line].Path, NodeKind.ListItem));

        private int ListFloor(int[] path) => Math.Max(0, NoteTree.DepthOf(_note, path, NodeKind.TableCell));
    }
}
