using System.Globalization;

namespace KillerNotes.Documents
{
    // Whole lines: headings, checkboxes and horizontal rules, in the forms the Windows app stores
    // and recognizes (Services/Headings.cs, Services/Checklist.cs, Shell/Editor.Rules.cs).
    internal sealed partial class NoteEditor
    {
        /// <summary>The body size of a note that does not say what it was saved with.</summary>
        internal const double BodySize = 13;

        internal const int HeadingLevels = 3;
        private static readonly double[] HeadingScale = [1.85, 1.55, 1.32];

        private double Body => double.TryParse(_note["FontSize"], NumberStyles.Float, CultureInfo.InvariantCulture, out double size) && size > 0 ? size : BodySize;

        // ---- Headings ----

        /// <summary>1 to 3 for a line that is bold throughout in the size of a heading, else 0.</summary>
        internal int HeadingAt(int block)
        {
            if (!Blocks[block].IsParagraph || NoteInlines.Text(Blocks[block].Node).Trim().Length == 0) return 0;
            int level = 0;
            foreach (var run in NoteInlines.Runs(Blocks[block].Node.Children).Where(r => r.Text.Length > 0))
            {
                int own = 0;
                if (NoteFormat.Own(run, "FontWeight") == "Bold" &&
                    double.TryParse(run["FontSize"], NumberStyles.Float, CultureInfo.InvariantCulture, out double size))
                    own = Array.FindIndex(HeadingScale, s => Math.Abs(size - Body * s) <= 0.6) + 1;
                if (own == 0 || (level != 0 && own != level)) return 0;
                level = own;
            }
            return level;
        }

        /// <summary>Makes the selected lines headings of a level, or plain text for 0.</summary>
        internal bool SetHeading(int level)
        {
            var note = _note;
            string? size = level == 0 ? null : (Body * HeadingScale[level - 1]).ToString("0.##", CultureInfo.InvariantCulture);
            var (anchor, caret) = (Anchor, Caret);
            int last = LastSelected;
            Group(() =>
            {
                for (int i = Start.Block, end = last; i <= end; i++)
                {
                    if (!Blocks[i].IsParagraph || IsRule(Blocks[i].Node)) continue;
                    (Anchor, Caret) = (new(i, 0), new(i, Blocks[i].Length));
                    _pending.Clear();
                    SetFormat("FontSize", size);
                    SetFormat("FontWeight", level == 0 ? null : "Bold");
                }
                // An empty line has nothing to format yet. What is typed on it next will be.
                if (anchor == caret && Blocks[caret.Block].Length == 0) return;
                (Anchor, Caret) = (anchor, caret);
                Changed?.Invoke();
            });
            return !ReferenceEquals(note, _note) || _pending.Count > 0;
        }

        // ---- Checkboxes ----

        internal const char EmptyBox = '☐', CheckedBox = '☑';

        private static bool HasBox(string line) => line.Length > 0 && line[0] is EmptyBox or CheckedBox;

        /// <summary>Puts a checkbox in front of every selected line, or takes them off when all have one.</summary>
        internal bool ToggleChecklist()
        {
            var lines = Enumerable.Range(Start.Block, LastSelected - Start.Block + 1).Where(i => Blocks[i].IsParagraph && !IsRule(Blocks[i].Node)).ToList();
            if (lines.Count == 0) return false;
            bool remove = lines.All(i => HasBox(NoteInlines.Text(Blocks[i].Node)));
            var note = _note;
            var (anchor, caret) = (Anchor, Caret);
            foreach (int i in lines)
            {
                string text = NoteInlines.Text(Blocks[i].Node);
                if (HasBox(text) != remove) continue;
                int taken = remove ? (text.Length > 1 && text[1] == ' ' ? 2 : 1) : 0;
                var children = remove ? NoteInlines.Split(Blocks[i].Node.Children, taken).After : NoteInlines.Insert(Blocks[i].Node.Children, 0, EmptyBox + " ");
                note = NoteTree.Replace(note, Blocks[i].Path, Blocks[i].Path.Length, Blocks[i].Node.WithChildren(children));
                int moved = remove ? -taken : 2;
                if (anchor.Block == i) anchor = new(i, Math.Max(0, anchor.Offset + moved));
                if (caret.Block == i) caret = new(i, Math.Max(0, caret.Offset + moved));
            }
            return Commit(note, anchor, caret);
        }

        /// <summary>Ticks the checkbox a line starts with, or clears it. The caret stays where it is.</summary>
        internal bool FlipBox(int block)
        {
            if (!Blocks[block].IsParagraph || !HasBox(NoteInlines.Text(Blocks[block].Node))) return false;
            var node = Blocks[block].Node;
            bool ticked = NoteInlines.Text(node)[0] == CheckedBox;
            var (box, rest) = NoteInlines.Split(node.Children, 1);
            var run = NoteInlines.Runs(box).First(r => r.Text.Length > 0);
            var flipped = run.WithText((ticked ? EmptyBox : CheckedBox).ToString());
            return Commit(With(Blocks[block], node.WithChildren(NoteInlines.Join([flipped], rest))), Anchor, Caret);
        }

        // ---- Horizontal rules ----

        /// <summary>An empty line with a border at the bottom and text too small to see.</summary>
        internal static bool IsRule(NoteNode node)
        {
            if (node.Kind != NodeKind.Paragraph || node["BorderThickness"] is not { } edge || NoteInlines.Length(node) > 0) return false;
            string bottom = edge.Split(',').Last().Trim();
            return bottom != "0" && double.TryParse(node["FontSize"], NumberStyles.Float, CultureInfo.InvariantCulture, out double size) && size <= 2;
        }

        /// <summary>A horizontal rule under the line the caret is on, with the caret on the line below it.</summary>
        internal bool InsertRule(NoteRule? style = null)
        {
            var rule = (style ?? NoteRule.Default).Create();
            // Beside the list or the table the caret is in, and not inside it.
            int[] top = [Blocks[Caret.Block].Path[0]];
            var node = NoteTree.At(_note, top, 1);
            bool last = top[0] == _note.Children.Count - 1;
            var note = NoteTree.Replace(_note, top, 1, last ? [node, rule, NoteNode.Paragraph().With("Margin", "0,0,0,0")] : [node, rule]);
            int under = NoteTree.BlocksOf(note).FindIndex(b => b.Path[0] == top[0] + 2);
            return Commit(note, new(under, 0));
        }

        private IEnumerable<NoteBlock> RulesSelected => Blocks.Skip(Start.Block).Take(End.Block - Start.Block + 1).Where(b => IsRule(b.Node));

        /// <summary>The styles of the rules in the selection, in order.</summary>
        internal IReadOnlyList<NoteRule> SelectedRules => [.. RulesSelected.Select(b => NoteRule.Read(b.Node))];

        /// <summary>Gives every rule in the selection a style, and returns how many there are.</summary>
        internal int StyleRules(NoteRule style)
        {
            var (note, rules) = (_note, RulesSelected.ToList());
            foreach (var rule in rules) note = NoteTree.Replace(note, rule.Path, rule.Path.Length, style.Apply(rule.Node));
            return Commit(note, Anchor, Caret) ? rules.Count : 0;
        }

        /// <summary>Nothing can be typed on a rule, so a caret that comes to one goes on past it.</summary>
        private NotePosition PastRules(NotePosition to)
        {
            if (to.Block >= Blocks.Count || to.Block < 0 || !IsRule(Blocks[to.Block].Node)) return to;
            int way = to < Caret ? -1 : 1;
            foreach (int step in (int[])[way, -way])
                for (int i = to.Block; i >= 0 && i < Blocks.Count; i += step)
                    if (!IsRule(Blocks[i].Node)) return new(i, step < 0 ? Blocks[i].Length : 0);
            return to;
        }
    }
}
