namespace KillerNotes.Documents
{
    // Character and paragraph formatting, and links.
    internal sealed partial class NoteEditor
    {
        /// <summary>Formatting chosen with nothing selected, for the next text typed.</summary>
        private readonly Dictionary<string, string?> _pending = [];

        private const string DecorationPrefix = "decoration ";

        private NoteNode Pending(NoteNode run)
        {
            foreach (var p in _pending)
                run = p.Key.StartsWith(DecorationPrefix, StringComparison.Ordinal)
                    ? NoteFormat.SetDecoration([run], p.Key.Substring(DecorationPrefix.Length), p.Value != null)[0]
                    : run.With(p.Key, p.Value);
            return run;
        }

        /// <summary>Sets a character property over the selection, or for the next text typed when
        /// nothing is selected. Null takes the formatting off.</summary>
        internal bool SetFormat(string property, string? value)
        {
            if (!HasSelection) return Remember(property, value);
            return ChangeText((block, inlines) => NoteFormat.Set(inlines, property, value, Around(block, property)));
        }

        internal bool ToggleBold() => SetFormat("FontWeight", FormatAtStart("FontWeight") == "Bold" ? "Normal" : "Bold");
        internal bool ToggleItalic() => SetFormat("FontStyle", FormatAtStart("FontStyle") == "Italic" ? "Normal" : "Italic");

        /// <summary>Underline or Strikethrough, each on its own.</summary>
        internal bool ToggleDecoration(string decoration)
        {
            bool on = !(_pending.TryGetValue(DecorationPrefix + decoration, out string? pending)
                ? pending != null : DecorationsAtStart().Contains(decoration));
            if (!HasSelection) return Remember(DecorationPrefix + decoration, on ? "on" : null);
            return ChangeText((_, inlines) => NoteFormat.SetDecoration(inlines, decoration, on));
        }

        private bool Remember(string property, string? value)
        {
            _pending[property] = value;
            _typingRun = null;
            Changed?.Invoke();
            return true;
        }

        /// <summary>What the first selected character shows for a property, or what the next one typed
        /// would. Null when nothing in the note sets it.</summary>
        internal string? FormatAtStart(string property)
        {
            if (_pending.TryGetValue(property, out string? pending)) return pending;
            var block = Blocks[Start.Block];
            string? value = Around(block, property);
            foreach (var node in ChainAtStart(block))
                value = NoteFormat.Own(node, property) ?? (NoteFormat.Inherits(property) ? value : null);
            return value;
        }

        internal IReadOnlyList<string> DecorationsAtStart() =>
            [.. ChainAtStart(Blocks[Start.Block]).SelectMany(NoteFormat.DecorationsOf).Distinct()];

        // The run at the start of the selection and the spans around it, outermost first.
        private List<NoteNode> ChainAtStart(NoteBlock block)
        {
            var chain = new List<NoteNode>();
            int at = HasSelection && Start.Offset < block.Length ? Start.Offset + 1 : Math.Max(1, Start.Offset);
            var nodes = block.IsParagraph ? block.Node.Children : [];
            while (nodes.Count > 0)
            {
                int i = 0;
                for (int length; i < nodes.Count - 1 && (length = NoteInlines.Length(nodes[i])) < at; i++) at -= length;
                chain.Add(nodes[i]);
                nodes = NoteInlines.IsSpan(nodes[i].Kind) ? nodes[i].Children : [];
            }
            return chain;
        }

        // What the paragraph and everything outside it pass down to its text.
        private string? Around(NoteBlock block, string property)
        {
            if (!NoteFormat.Inherits(property)) return null;
            string? value = _note[property];
            var node = _note;
            foreach (int step in block.Path)
            {
                node = node.Children[step];
                value = NoteFormat.Own(node, property) ?? value;
            }
            return value;
        }

        /// <summary>Runs a change over the selected part of every selected line.</summary>
        private bool ChangeText(Func<NoteBlock, IReadOnlyList<NoteNode>, List<NoteNode>> change)
        {
            var note = _note;
            var (start, end) = (Start, End);
            for (int i = start.Block; i <= end.Block; i++)
            {
                var block = Blocks[i];
                if (!block.IsParagraph) continue;
                int from = i == start.Block ? start.Offset : 0, to = i == end.Block ? end.Offset : block.Length;
                var inlines = block.Node.Children;
                List<NoteNode> changed;
                if (from == 0 && to == block.Length) changed = NoteInlines.Join(change(block, inlines));   // empty lines too
                else if (from == to) continue;
                else changed = NoteInlines.Join(NoteInlines.Split(inlines, from).Before,
                    change(block, NoteInlines.Slice(inlines, from, to)), NoteInlines.Split(inlines, to).After);
                note = NoteTree.Replace(note, block.Path, block.Path.Length, block.Node.WithChildren(changed));
            }
            return Commit(note, Anchor, Caret);
        }

        /// <summary>Sets a property on every selected paragraph, such as TextAlignment.</summary>
        internal bool SetParagraphFormat(string property, string? value)
        {
            var note = _note;
            for (int i = Start.Block; i <= LastSelected; i++)
                if (Blocks[i].IsParagraph && Blocks[i].Node[property] != value)
                    note = NoteTree.Replace(note, Blocks[i].Path, Blocks[i].Path.Length, Blocks[i].Node.With(property, value));
            return Commit(note, Anchor, Caret);
        }

        /// <summary>The last line the selection holds any of. A selection of whole lines ends at the
        /// start of the line after them, and that one is not part of it.</summary>
        internal int LastSelected => End.Block > Start.Block && End.Offset == 0 ? End.Block - 1 : End.Block;

        // ---- Links ----

        /// <summary>Makes the selected part of one line a link. A null address takes links off the
        /// selected text, or off the link the caret is in.</summary>
        internal bool SetLink(string? address)
        {
            if (!HasSelection)
            {
                if (address != null || LinkAtCaret() is not { } link) return false;
                var block = Blocks[Caret.Block];
                return Commit(With(block, block.Node.WithChildren(NoteInlines.Join(Unlinked(block.Node.Children, link)))), Caret);
            }
            return ChangeText((_, inlines) =>
            {
                var plain = Unlinked(inlines, null);
                return address == null || plain.Count == 0 ? plain
                    : [NoteNode.Create(NodeKind.Hyperlink, [.. plain]).With("NavigateUri", address)];
            });
        }

        internal NoteNode? LinkAtCaret() => ChainAtStart(Blocks[Start.Block]).FirstOrDefault(n => n.Kind == NodeKind.Hyperlink);

        // Without one link, or without any. What was inside stays.
        private static List<NoteNode> Unlinked(IReadOnlyList<NoteNode> nodes, NoteNode? only)
        {
            var plain = new List<NoteNode>();
            foreach (var node in nodes)
                if (node.Kind == NodeKind.Hyperlink && (only == null || ReferenceEquals(node, only))) plain.AddRange(node.Children);
                else if (NoteInlines.IsSpan(node.Kind)) plain.Add(node.WithChildren(Unlinked(node.Children, only)));
                else plain.Add(node);
            return plain;
        }
    }
}
