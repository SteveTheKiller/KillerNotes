using System.Globalization;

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

        /// <summary>Makes every selected character, or the next one typed, larger or smaller by this much, each from
        /// the size it has. As in WPF's IncreaseFontSize, none gets smaller than one point.</summary>
        internal bool StepFontSize(double by)
        {
            const string size = "FontSize";
            string Stepped(string? now) => Math.Min(1638, Math.Max(0.75, (double.TryParse(now, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double was) ? was : BodySize) + by)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            List<NoteNode> Walk(IEnumerable<NoteNode> nodes, string? around) => [.. nodes.Select(node => node.Kind == NodeKind.Run
                ? node.With(size, Stepped(NoteFormat.Own(node, size) ?? around))
                : NoteInlines.IsSpan(node.Kind) ? node.WithChildren(Walk(node.Children, NoteFormat.Own(node, size) ?? around)) : node)];

            if (!HasSelection) return Remember(size, Stepped(FormatAtStart(size)));
            return ChangeText((block, inlines) => Walk(inlines, Around(block, size)));
        }

        internal bool ToggleBold() => SetFormat("FontWeight", FormatAtStart("FontWeight") == "Bold" ? "Normal" : "Bold");
        internal bool ToggleItalic() => SetFormat("FontStyle", FormatAtStart("FontStyle") == "Italic" ? "Normal" : "Italic");

        /// <summary>Ctrl+= and Ctrl+Shift+=. Stored as RTF and WPF's BaselineAlignment store them, with a size two thirds of
        /// the text's, which every version on every system draws. Off gives the text back the size it had.</summary>
        internal bool ToggleSubscript() => ToggleShift("Subscript");
        internal bool ToggleSuperscript() => ToggleShift("Superscript");

        /// <summary>Typography.Variants, where 2.0.0 kept Ctrl+=. Read as the same thing, and taken off with it.</summary>
        internal const string Variants = "Typography.Variants";

        internal bool IsShifted(string shift) => (FormatAtStart("BaselineAlignment") ?? FormatAtStart(Variants)) == shift;

        private const double Shrink = 2.0 / 3;

        private bool ToggleShift(string shift)
        {
            const string size = "FontSize", baseline = "BaselineAlignment";
            bool on = !IsShifted(shift);
            static string Number(double value) => Math.Round(value, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
            static double? Parse(string? value) => double.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : null;
            // The size the text has without the shift: its own, or what it is in, and a 2.0.0 shift never had a size.
            string? Plain(NoteNode run, string? around) => NoteFormat.Own(run, baseline) is "Subscript" or "Superscript"
                && Parse(NoteFormat.Own(run, size)) is { } small
                ? ((Parse(around) ?? BodySize) is var a && Math.Abs(small / Shrink - a) < 0.01 ? null : Number(Math.Round(small / Shrink, 2)))
                : NoteFormat.Own(run, size);
            NoteNode Change(NoteNode run, string? around)
            {
                string? plain = Plain(run, around);
                run = run.With(Variants, null).With(baseline, on ? shift : null).With(size, plain);
                return on && Parse(plain ?? around ?? BodySize.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } full
                    ? run.With(size, Number(full * Shrink)) : run;
            }
            List<NoteNode> Walk(IEnumerable<NoteNode> nodes, string? around) => [.. nodes.Select(node => node.Kind == NodeKind.Run
                ? Change(node, around)
                : NoteInlines.IsSpan(node.Kind) ? node.WithChildren(Walk(node.Children, NoteFormat.Own(node, size) ?? around)) : node)];

            if (!HasSelection)
            {
                // The shift goes with the size, so that a size already made smaller isn't made smaller again.
                string? around = Around(Blocks[Start.Block], size);
                var typed = Change(NoteNode.Run("").With(baseline, FormatAtStart(baseline)).With(size, FormatAtStart(size)), around);
                _pending[Variants] = null;
                _pending[baseline] = typed[baseline];
                return Remember(size, typed[size] ?? around);
            }
            return ChangeText((block, inlines) => Walk(inlines, Around(block, size)));
        }

        /// <summary>Underline or Strikethrough, each on its own.</summary>
        internal bool ToggleDecoration(string decoration)
        {
            bool on = !(_pending.TryGetValue(DecorationPrefix + decoration, out string? pending)
                ? pending != null : DecorationsAtStart().Contains(decoration));
            if (!HasSelection) return Remember(DecorationPrefix + decoration, on ? "on" : null);
            return ChangeText((_, inlines) => NoteFormat.SetDecoration(inlines, decoration, on));
        }

        private static readonly string[] CharacterFormats =
            ["FontWeight", "FontStyle", "FontSize", "FontFamily", "Foreground", "Background", "BaselineAlignment", Variants];
        private static readonly string[] LineFormats = ["Underline", "Strikethrough"];

        /// <summary>Takes every character format off the selection, or off the next text typed. Links stay.</summary>
        internal bool ClearFormats()
        {
            if (!HasSelection)
            {
                foreach (string property in CharacterFormats) _pending[property] = null;
                foreach (string line in LineFormats) _pending[DecorationPrefix + line] = null;
                _typingRun = null;
                Tell();
                return true;
            }
            return ChangeText((block, inlines) =>
            {
                var plain = CharacterFormats.Aggregate(inlines.ToList(), (now, property) => NoteFormat.Set(now, property, null, Around(block, property)));
                return LineFormats.Aggregate(plain, (now, line) => NoteFormat.SetDecoration(now, line, on: false));
            });
        }

        private bool Remember(string property, string? value)
        {
            _pending[property] = value;
            _typingRun = null;
            Tell();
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

        /// <summary>What all of the selected text shows for a property, as FormatAtStart gives it. False when
        /// parts of it differ.</summary>
        internal bool FormatAcross(string property, out string? value)
        {
            string? first = value = FormatAtStart(property);
            return !HasSelection || Across(block => Around(block, property),
                (around, node) => NoteFormat.Own(node, property) ?? (NoteFormat.Inherits(property) ? around : null))
                .All(shown => (shown ?? NoteFormat.Plain(property)) == (first ?? NoteFormat.Plain(property)));
        }

        /// <summary>Underline and Strikethrough where all of the selected text has them, or where the next text
        /// typed would.</summary>
        internal IReadOnlyList<string> DecorationsAcross()
        {
            if (!HasSelection)
                return [.. new[] { "Underline", "Strikethrough" }.Where(d => _pending.TryGetValue(DecorationPrefix + d, out string? on) ? on != null : DecorationsAtStart().Contains(d))];
            var all = Across<IEnumerable<string>>(_ => [], (around, node) => around.Concat(NoteFormat.DecorationsOf(node))).ToList();
            return all.Count == 0 ? [] : [.. all.Aggregate((a, b) => a.Intersect(b)).Distinct()];
        }

        // What each selected run shows, worked out from the line's own value down through the spans it is in.
        private IEnumerable<T> Across<T>(Func<NoteBlock, T> line, Func<T, NoteNode, T> inside)
        {
            IEnumerable<T> Walk(IEnumerable<NoteNode> nodes, T around)
            {
                foreach (var node in nodes)
                    if (node.Kind == NodeKind.Run) { if (node.Text.Length > 0) yield return inside(around, node); }
                    else if (NoteInlines.IsSpan(node.Kind)) foreach (var shown in Walk(node.Children, inside(around, node))) yield return shown;
            }
            var (start, end) = (Start, End);
            for (int i = start.Block; i <= end.Block; i++)
            {
                var block = Blocks[i];
                if (!block.IsParagraph) continue;
                var selected = NoteInlines.Slice(block.Node.Children, i == start.Block ? start.Offset : 0, i == end.Block ? end.Offset : block.Length);
                foreach (var shown in Walk(selected, line(block))) yield return shown;
            }
        }

        // The run at the start of the selection and the spans around it, outermost first.
        private List<NoteNode> ChainAtStart(NoteBlock block) => ChainAtStart(block, out _);

        private List<NoteNode> ChainAtStart(NoteBlock block, out List<int> starts)
        {
            var chain = new List<NoteNode>();
            starts = [];
            int at = HasSelection && Start.Offset < block.Length ? Start.Offset + 1 : Math.Max(1, Start.Offset), start = 0;
            var nodes = block.IsParagraph ? block.Node.Children : [];
            while (nodes.Count > 0)
            {
                int i = 0;
                for (int length; i < nodes.Count - 1 && (length = NoteInlines.Length(nodes[i])) < at; i++) { at -= length; start += length; }
                chain.Add(nodes[i]);
                starts.Add(start);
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

        private const double IndentStep = 20;   // what WPF's Tab moves a paragraph by

        /// <summary>Moves every selected line in from the side it starts at, or back out. The lines of a list keep
        /// the place the list gives them.</summary>
        internal bool IndentLines(bool back, Func<string, bool> startsRight)
        {
            var note = _note;
            for (int i = Start.Block; i <= LastSelected; i++)
            {
                var (path, line) = (Blocks[i].Path, Blocks[i].Node);
                if (!Blocks[i].IsParagraph || NoteTree.DepthOf(_note, path, NodeKind.ListItem) > NoteTree.DepthOf(_note, path, NodeKind.TableCell)) continue;
                string[] sides = (line["Margin"] ?? "Auto").Split(',');
                if (sides.Length != 4) sides = [sides[0], sides[sides.Length > 1 ? 1 : 0], sides[0], sides[sides.Length > 1 ? 1 : 0]];
                int side = startsRight(NoteInlines.Text(line)) ? 2 : 0;
                double.TryParse(sides[side], NumberStyles.Float, CultureInfo.InvariantCulture, out double now);   // Auto is none
                double next = Math.Max(0, now + (back ? -IndentStep : IndentStep));
                if (next == now) continue;
                sides[side] = next.ToString(CultureInfo.InvariantCulture);
                note = NoteTree.Replace(note, path, path.Length, line.With("Margin", string.Join(",", sides)));
            }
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
                if (address != null || LinkAtCaret() == null) return false;
                var block = Blocks[Caret.Block];
                return Commit(With(block, block.Node.WithChildren(NoteInlines.Join(UnlinkedAt(block.Node.Children, Math.Max(1, Caret.Offset))))), Caret);
            }
            return ChangeText((_, inlines) =>
            {
                var plain = Unlinked(inlines);
                return address == null || plain.Count == 0 ? plain
                    : [NoteNode.Create(NodeKind.Hyperlink, [.. plain]).With("NavigateUri", address)];
            });
        }

        internal NoteNode? LinkAtCaret() => ChainAtStart(Blocks[Start.Block]).FirstOrDefault(n => n.Kind == NodeKind.Hyperlink);

        /// <summary>Selects all of the link at the caret. It goes by the place, because a link that was pasted twice
        /// is the same node twice.</summary>
        internal bool SelectLinkAtCaret()
        {
            int block = Start.Block, from = 0;
            foreach (var node in ChainAtStart(Blocks[block], out var starts))
            {
                if (node.Kind == NodeKind.Hyperlink) { Select(new(block, starts[from]), new(block, starts[from] + NoteInlines.Length(node))); return true; }
                from++;
            }
            return false;
        }

        // Without any link. What was inside stays.
        private static List<NoteNode> Unlinked(IReadOnlyList<NoteNode> nodes)
        {
            var plain = new List<NoteNode>();
            foreach (var node in nodes)
                if (node.Kind == NodeKind.Hyperlink) plain.AddRange(node.Children);
                else if (NoteInlines.IsSpan(node.Kind)) plain.Add(node.WithChildren(Unlinked(node.Children)));
                else plain.Add(node);
            return plain;
        }

        // Without the link ChainAtStart finds at a place. It goes by the place, because a link that was pasted
        // twice is the same node twice.
        private static List<NoteNode> UnlinkedAt(IReadOnlyList<NoteNode> nodes, int at)
        {
            int i = 0;
            for (int length; i < nodes.Count - 1 && (length = NoteInlines.Length(nodes[i])) < at; i++) at -= length;
            if (i >= nodes.Count || !NoteInlines.IsSpan(nodes[i].Kind)) return [.. nodes];
            IReadOnlyList<NoteNode> inside = nodes[i].Kind == NodeKind.Hyperlink ? nodes[i].Children : [nodes[i].WithChildren(UnlinkedAt(nodes[i].Children, at))];
            return [.. nodes.Take(i), .. inside, .. nodes.Skip(i + 1)];
        }
    }
}
