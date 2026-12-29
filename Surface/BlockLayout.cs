using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using KillerNotes.Documents;
using KillerNotes.Services;

namespace KillerNotes.Surface
{
    /// <summary>A block the caret can be in, where it was put. Text is null for a picture or anything
    /// else that has a line to itself.</summary>
    internal sealed class PlacedBlock(int block, Rect rect, ParagraphLayout? text, NoteImage? image)
    {
        /// <summary>Counted from the first block of the element this belongs to.</summary>
        internal int Block { get; } = block;
        internal Rect Rect { get; } = rect;
        internal ParagraphLayout? Text { get; } = text;
        internal NoteImage? Image { get; } = image;

        /// <summary>The innermost table cell around it.</summary>
        internal Rect? Cell => _cells.Count > 0 ? _cells[0] : null;

        /// <summary>All the table cells around it, from the innermost out.</summary>
        internal IReadOnlyList<Rect> Cells => _cells;
        private readonly List<Rect> _cells = [];
        internal void PutIn(Rect cell) => _cells.Add(cell);
    }

    /// <summary>The room a picture beside the text takes, in the element it was put in or in one below.</summary>
    internal readonly record struct Beside(Rect Rect, bool Right);

    /// <summary>A picture beside the text. It belongs to a position in a block.</summary>
    internal sealed record PlacedFloat(int Block, int Offset, Rect Rect, NoteImage Image);

    /// <summary>
    /// One of the elements a note is made of, laid out with everything inside it: a paragraph, a whole
    /// list or a whole table. Until it comes near the screen only its height is guessed. Paragraphs
    /// that did not change keep their layout from one edit to the next.
    /// </summary>
    internal sealed class BlockLayout
    {
        internal const double ListIndent = 24;

        private sealed record Known(ParagraphLayout Layout, CharacterLook Around, double Width, NoteLook Note, NoteTint[]? Tints, List<Band>? Bands);
        private static readonly ConditionalWeakTable<NoteNode, Known> Paragraphs = [];

        private readonly List<(Rect Rect, IBrush Brush)> _fills = [];
        private readonly List<(ParagraphLayout Text, Point At)> _markers = [];
        private readonly NoteLook _note;
        private readonly double _enough, _width;
        private readonly List<Beside> _beside = [];
        private double _indent;   // how far in the list is that is being put in place
        private BlockLayout? _was;
        private int _blocks;

        internal NoteNode Node { get; }
        internal double Height { get; }
        internal bool IsGuess { get; }
        internal List<PlacedBlock> Places { get; } = [];

        /// <summary>The widths each table's columns were given here, and whether its first column is on the right.</summary>
        internal Dictionary<NoteNode, (double[] Widths, bool Leftward)> Tables { get; } = new(ReferenceEqualityComparer.Instance);
        /// <summary>The pictures beside the text that belong to this element.</summary>
        internal List<PlacedFloat> Floats { get; } = [];

        /// <summary>Whether there are any, without laying it out.</summary>
        internal bool HasFloats { get; }

        /// <summary>What reaches down into it from the elements above, and from it into the one below. Each is counted
        /// from the top of the element it reaches into.</summary>
        internal Beside[] From { get; } = [];
        internal Beside[] Below { get; } = [];

        /// <summary>The baseline of each line that has a number of its own. A table is one of them.</summary>
        internal List<double> Lines { get; } = [];

        private bool _inTable;

        /// <summary>How many lines of an element have a number, without laying it out.</summary>
        internal static int LinesIn(NoteNode node) => node.Kind != NodeKind.Table && NoteTree.Holds(node.Kind) ? node.Children.Sum(LinesIn) : 1;

        /// <summary>What is above this height is right. Infinity once everything is.</summary>
        internal double Ready { get; } = double.PositiveInfinity;

        private BlockLayout(NoteNode node, double height, NoteLook note) => (Node, Height, IsGuess, _note, HasFloats) = (node, height, true, note, HoldsFloat(node));

        /// <param name="was">What an edit put this in the place of, if anything. It only saves work.</param>
        /// <param name="enough">How far down it has to be right after an edit.</param>
        /// <param name="from">What reaches down into it.</param>
        internal BlockLayout(NoteNode node, CharacterLook around, NoteLook note, double width, BlockLayout? was, double enough, Beside[] from)
        {
            (Node, _note, _was, _width, From) = (node, note, was, width, from);
            HasFloats = was != null && ReferenceEquals(was.Node, node) ? was.HasFloats : HoldsFloat(node);
            // How far the pictures reach down depends on every height in it.
            _enough = HasFloats || from.Length > 0 ? double.PositiveInfinity : enough;
            _beside.AddRange(from);
            Height = Place(node, around, new(0, 0), width);
            Below = [.. _beside.Where(b => b.Rect.Bottom > Height).Select(b => b with { Rect = b.Rect.Translate(new(0, -Height)) })];
            _was = null;
            foreach (var place in Places)
                if (place.Text != null) Ready = Math.Min(Ready, place.Rect.Y + place.Text.Ready);
        }

        internal static BlockLayout Guess(NoteNode node, NoteLook note, double width)
        {
            double line = note.Size * 1.35, letters = Math.Max(1, width / (note.Size * 0.5));
            double Lines(NoteNode n) => n.Kind == NodeKind.Paragraph ? Math.Ceiling(Math.Max(1, NoteInlines.Length(n)) / letters)
                : n.Kind == NodeKind.TableRow ? n.Children.Select(Lines).DefaultIfEmpty(1).Max()
                : NoteTree.Holds(n.Kind) ? n.Children.Sum(Lines) : 1;
            return new(node, Lines(node) * line, note);
        }

        // ---- Pictures beside the text ----

        // One in a table cell stays in its line, because it has no page to stand on there.
        private static bool HoldsFloat(NoteNode node) => node.Kind != NodeKind.Table &&
            (node.Kind == NodeKind.Paragraph ? node.Children.Any(NoteFloat.Is) && !NoteEditor.IsRule(node) : NoteTree.Holds(node.Kind) && node.Children.Any(HoldsFloat));

        /// <summary>Puts the pictures of a line on their side of the page, from the top of the line down, or below another
        /// one that is there already. False when it has none.</summary>
        private bool PlaceFloats(NoteNode line, double top)
        {
            int offset = 0, before = Floats.Count;
            foreach (var node in line.Children)
            {
                if (NoteFloat.Is(node))
                {
                    var image = new NoteImage(node, Math.Max(20, _width - NoteFloat.Gutter * 2), _note);
                    var size = image.Size.Inflate(new Thickness(NoteFloat.Gutter));
                    var margin = CharacterLook.Sides(node["Margin"]);
                    bool right = NoteFloat.IsRight(node);
                    double x = Math.Clamp(right ? _width - margin.Right - size.Width : margin.Left, 0, Math.Max(0, _width - size.Width));
                    var rect = new Rect(new Point(x, top), size);
                    while (_beside.FindIndex(b => b.Rect.Intersects(rect)) is >= 0 and var other) rect = rect.WithY(_beside[other].Rect.Bottom);
                    _beside.Add(new(rect, right));
                    Floats.Add(new(_blocks, offset, rect.Deflate(NoteFloat.Gutter), image));
                }
                offset += NoteInlines.Length(node);
            }
            return Floats.Count > before;
        }

        /// <summary>What stands beside an area from its top down, or null when nothing does.</summary>
        private List<Band>? Bands(double x, double top, double width)
        {
            if (_beside.Count == 0 || _inTable) return null;
            List<Band>? bands = null;
            foreach (var (rect, right) in _beside)
            {
                if (rect.Bottom <= top) continue;
                // The bullets of a list stand between the picture and the text.
                double left = right ? 0 : rect.Right + _indent - x, across = right ? x + width - rect.X : 0;
                if (left > 0 || across > 0) (bands ??= []).Add(new(Math.Max(0, rect.Y - top), rect.Bottom - top, Math.Max(0, left), Math.Max(0, across)));
            }
            return bands;
        }

        /// <summary>Puts something that is one piece beside the pictures when it fits there, and below them otherwise.</summary>
        private double Whole(Point at, double width, double least, Func<Point, double, double> place)
        {
            if (Bands(at.X, at.Y, width) is not { } bands) return place(at, width);
            var (skip, left, right) = Band.Find(bands, 0, _note.Size, width, Math.Min(width, least));
            return skip + place(at + new Point(left, skip), width - left - right);
        }

        private static double LeastFor(NoteNode table) => Math.Max(160, NoteTableStyle.Widths(table).Sum(w => w ?? NoteTableStyle.MinColumn));

        // ---- Putting things in place. Each of these returns the height it took. ----

        private double Place(NoteNode node, CharacterLook around, Point at, double width) => _beside.Count == 0 || _inTable ? Put(node, around, at, width) : node.Kind switch
        {
            NodeKind.Table => Whole(at, width, LeastFor(node), (to, room) => Put(node, around, to, room)),
            NodeKind.Section when node.Attributes.Count > 0 => Whole(at, width, 160, (to, room) => Put(node, around, to, room)),
            NodeKind.Paragraph when NoteEditor.IsRule(node) => Whole(at, width, 40, (to, room) => Put(node, around, to, room)),
            NodeKind.Paragraph or NodeKind.List => Put(node, around, at, width),
            _ when NoteTree.Holds(node.Kind) => Put(node, around, at, width),
            _ => Whole(at, width, new NoteImage(node, Math.Max(20, width), _note).Size.Width, (to, room) => Put(node, around, to, room)),
        };

        private double Put(NoteNode node, CharacterLook around, Point at, double width) => node.Kind switch
        {
            NodeKind.Paragraph => Paragraph(node, around, at, width),
            NodeKind.List => List(node, around.Inside(node), at, width),
            NodeKind.Table when !_inTable => NumberedTable(node, around.Inside(node), at, width),
            NodeKind.Table => Table(node, around.Inside(node), at, width),
            NodeKind.Section => Section(node, around, at, width),
            _ when NoteTree.Holds(node.Kind) => Stack(node, around.Inside(node), at, width),
            _ => Object(node, at, width),
        };

        private double Stack(NoteNode node, CharacterLook look, Point at, double width)
        {
            double height = 0;
            foreach (var child in node.Children) height += Place(child, look, at + new Point(0, height), width);
            return height;
        }

        /// <summary>A quote or a block of code: what is in it, in a box that can have edges and a ground.</summary>
        private double Section(NoteNode node, CharacterLook around, Point at, double width)
        {
            if (node.Attributes.Count == 0) return Stack(node, around, at, width);
            var (margin, edge, inner) = (CharacterLook.Sides(node["Margin"]), CharacterLook.Sides(node["BorderThickness"]), CharacterLook.Sides(node["Padding"]));
            // The box has the ground, so the letters in it need none of their own.
            var look = around.Inside(node.With("Background", null));
            var box = node;
            if (ParagraphLayout.Reading(node, look) == FlowDirection.RightToLeft)
            {
                (edge, inner) = (new(edge.Right, edge.Top, edge.Left, edge.Bottom), new(inner.Right, inner.Top, inner.Left, inner.Bottom));
                margin = new(margin.Right, margin.Top, margin.Left, margin.Bottom);   // mirrored whole, as WPF does
                box = node.With("BorderThickness", FormattableString.Invariant($"{edge.Left},{edge.Top},{edge.Right},{edge.Bottom}"));
            }
            double left = margin.Left + edge.Left + inner.Left, top = margin.Top + edge.Top + inner.Top;
            int fill = _fills.Count;
            double tall = Stack(node, look, at + new Point(left, top), width - left - inner.Right - edge.Right - margin.Right);
            var rect = new Rect(at.X + margin.Left, at.Y + margin.Top, Math.Max(0, width - margin.Left - margin.Right), edge.Top + inner.Top + tall + inner.Bottom + edge.Bottom);
            _fills.InsertRange(fill, Box(box, rect, null));
            return margin.Top + rect.Height + margin.Bottom;
        }

        private double Paragraph(NoteNode node, CharacterLook around, Point at, double width)
        {
            var margin = CharacterLook.Sides(node["Margin"]);
            width -= margin.Left + margin.Right;
            if (NoteEditor.IsRule(node))
            {
                var style = NoteRule.Read(node);
                double line = Math.Max(1, CharacterLook.Sides(node["BorderThickness"]).Bottom);
                var area = new Rect(at.X + margin.Left, at.Y + margin.Top, Math.Max(0, width), line + 2);
                _fills.Add((new(area.X, area.Bottom - line, area.Width, line), Ink(style) ?? _note.Faint));
                if (!_inTable) Lines.Add(area.Bottom + _note.Size * 0.3);
                Places.Add(new(_blocks++, area, Layout(node, around, width, double.PositiveInfinity), null));
                return margin.Top + area.Height + margin.Bottom;
            }
            // A paragraph is a box too, as on Windows: its ground and edges reach across, and its padding keeps the text in.
            var (edge, inner, box) = (CharacterLook.Sides(node["BorderThickness"]), CharacterLook.Sides(node["Padding"]), node);
            if ((edge != default || inner != default || margin.Left != margin.Right) && ParagraphLayout.ReadingOf(node, around) == FlowDirection.RightToLeft)
            {
                (edge, inner) = (new(edge.Right, edge.Top, edge.Left, edge.Bottom), new(inner.Right, inner.Top, inner.Left, inner.Bottom));
                margin = new(margin.Right, margin.Top, margin.Left, margin.Bottom);   // mirrored whole, as WPF does
                box = node.With("BorderThickness", FormattableString.Invariant($"{edge.Left},{edge.Top},{edge.Right},{edge.Bottom}"));
            }
            double left = margin.Left + edge.Left + inner.Left, top = margin.Top + edge.Top + inner.Top;
            double inside = Math.Max(0, width - edge.Left - inner.Left - inner.Right - edge.Right);
            bool floats = !_inTable && HasFloats && PlaceFloats(node, at.Y + top);
            var bands = Bands(at.X + left, at.Y + top, inside) ?? (floats ? [] : null);
            var text = Layout(node, around, inside, _enough - at.Y - top, bands);
            if (!_inTable) Lines.Add(at.Y + top + text.Baseline);
            Places.Add(new(_blocks++, new(at.X + left, at.Y + top, inside, text.Height), text, null));
            var rect = new Rect(at.X + margin.Left, at.Y + margin.Top, Math.Max(0, width), edge.Top + inner.Top + text.Height + inner.Bottom + edge.Bottom);
            _fills.AddRange(Box(box, rect, null));
            return margin.Top + rect.Height + margin.Bottom;
        }

        // Dots and dashes are a gradient with no blend in it, repeated along the line.
        private static IBrush? Ink(NoteRule style)
        {
            if (CharacterLook.Brush(style.Color) is not ISolidColorBrush ink || style.Pattern == RulePattern.Solid) return CharacterLook.Brush(style.Color);
            double gap = style.Dash / style.Period;
            var none = Color.FromArgb(0, ink.Color.R, ink.Color.G, ink.Color.B);
            return new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Absolute), EndPoint = new(style.Period, 0, RelativeUnit.Absolute), SpreadMethod = GradientSpreadMethod.Repeat,
                GradientStops = [new(ink.Color, 0), new(ink.Color, gap), new(none, gap), new(none, 1)],
            }.ToImmutable();
        }

        private ParagraphLayout Layout(NoteNode node, CharacterLook around, double width, double enough, List<Band>? bands = null)
        {
            NoteTint[]? tints = null;
            _note.Tints?.TryGetValue(node, out tints);
            bool isKnown = Paragraphs.TryGetValue(node, out var known) && known.Width == width && known.Around == around && ReferenceEquals(known.Note, _note) && ReferenceEquals(known.Tints, tints) &&
                (known.Bands == null ? bands == null : bands != null && known.Bands.SequenceEqual(bands));
            if (isKnown && known!.Layout.Ready >= enough) return known.Layout;
            var was = _was != null && _blocks < _was.Places.Count ? _was.Places[_blocks].Text : null;
            var layout = isKnown ? new ParagraphLayout(known!.Layout, enough) : new ParagraphLayout(node, around, _note, width, was, enough, bands);
            Paragraphs.AddOrUpdate(node, new(layout, around, width, _note, tints, bands));
            return layout;
        }

        private double Object(NoteNode node, Point at, double width)
        {
            var image = new NoteImage(node, Math.Max(20, width), _note);
            if (!_inTable) Lines.Add(at.Y + _note.Size);
            Places.Add(new(_blocks++, new(at, image.Size), null, image));
            return image.Size.Height;
        }

        private double List(NoteNode list, CharacterLook look, Point at, double width)
        {
            double height = 0;
            // The markers stand on the side where the text starts.
            bool leftward = ParagraphLayout.Reading(list, look) == FlowDirection.RightToLeft;
            double outside = _indent;
            _indent = leftward ? 0 : ListIndent;
            for (int i = 0; i < list.Children.Count; i++)
            {
                int first = Places.Count;
                double top = at.Y + height;
                height += Stack(list.Children[i], look.Inside(list.Children[i]), new(leftward ? at.X : at.X + ListIndent, top), width - ListIndent);
                string marker = ListMarker.For(list, i);
                if (marker.Length == 0 || Places.Count == first) continue;
                // A number has no letters of its own to say which way it reads.
                var text = new ParagraphLayout(NoteNode.Paragraph(NoteNode.Run(marker)), look with { Direction = leftward ? FlowDirection.RightToLeft : FlowDirection.LeftToRight }, _note, 200);
                var beside = Places[first];
                double y = beside.Text is { } line ? beside.Rect.Y + line.Baseline - text.Baseline : beside.Rect.Y;
                double from = text.Caret(0).X, to = text.Caret(marker.Length).X;
                double x = leftward ? at.X + width - ListIndent + 6 - Math.Min(from, to) : at.X + ListIndent - 6 - Math.Max(from, to) + (beside.Text?.Indent ?? beside.Rect.X - at.X - ListIndent);
                _markers.Add((text, new(x, y)));
            }
            _indent = outside;
            return height;
        }

        // Cells stand beside each other, so a number for each of them would be several in one place.
        private double NumberedTable(NoteNode table, CharacterLook look, Point at, double width)
        {
            int first = Places.Count;
            _inTable = true;
            double height = Table(table, look, at, width);
            _inTable = false;
            Lines.Add(Places.Count > first && Places[first] is { Text: { } text } place ? place.Rect.Y + text.Baseline : at.Y + _note.Size);
            return height;
        }

        private double Table(NoteNode table, CharacterLook look, Point at, double width)
        {
            var margin = CharacterLook.Sides(table["Margin"]);
            var edge = CharacterLook.Sides(table["BorderThickness"]);
            double left = at.X + margin.Left + edge.Left, top = at.Y + margin.Top, y = top + edge.Top;
            var columns = Columns(table, width - margin.Left - margin.Right - edge.Left - edge.Right);
            // The first column is on the side where the text starts.
            bool leftward = ParagraphLayout.Reading(table, look) == FlowDirection.RightToLeft;
            double all = columns.Sum();
            if (leftward) left = Math.Max(left, at.X + width - margin.Right - edge.Right - all);
            Tables[table] = (columns, leftward);
            int fill = _fills.Count;
            // A cell that spans rows, as WPF has it: it keeps its columns in the rows below, within its group.
            var firsts = NoteTableStyle.FirstColumns(table);
            for (int g = 0; g < table.Children.Count; g++)
            {
                var group = table.Children[g];
                var held = new List<Spanning>();
                for (int r = 0; r < group.Children.Count; r++)
                {
                    var row = group.Children[r];
                    double height = 0;
                    var cells = new List<(NoteNode Node, double X, double Width, int Places, int End, int Fills)>();
                    for (int c = 0; c < row.Children.Count; c++)
                    {
                        var cell = row.Children[c];
                        int column = firsts[g][r][c];
                        int span = NoteTableStyle.Span(cell), down = Math.Min(NoteTableStyle.RowSpan(cell), group.Children.Count - r);
                        double wide = columns.Skip(column).Take(span).Sum(), start = columns.Take(column).Sum();
                        double x = leftward ? left + all - start - wide : left + start;
                        var inner = CharacterLook.Sides(cell["Padding"]);
                        var border = CharacterLook.Sides(cell["BorderThickness"]);
                        var pad = new Thickness(inner.Left + border.Left, inner.Top + border.Top, inner.Right + border.Right, inner.Bottom + border.Bottom);
                        int places = Places.Count, fills = _fills.Count;
                        double tall = Stack(cell, look.Inside(group).Inside(row).Inside(cell), new(x + pad.Left, y + pad.Top), wide - pad.Left - pad.Right) + pad.Top + pad.Bottom;
                        if (down > 1) held.Add(new(cell, column, span, down, x, wide, y, tall, places, Places.Count, fills, Ground(cell) ?? Ground(row) ?? Ground(group)));
                        else
                        {
                            cells.Add((cell, x, wide, places, Places.Count, fills));
                            height = Math.Max(height, tall);
                        }
                    }
                    // A cell that ends its span in this row makes the row tall enough for what it holds.
                    foreach (var ends in held.Where(h => h.Left == 1)) height = Math.Max(height, ends.Tall - ends.Above);
                    for (int c = cells.Count - 1; c >= 0; c--)
                    {
                        var rect = new Rect(cells[c].X, y, cells[c].Width, height);
                        for (int i = cells[c].Places; i < cells[c].End; i++) Places[i].PutIn(rect);
                        // Behind whatever the cell holds, such as a table of its own.
                        Fill(cells[c].Fills, Grid(cells[c].Node, rect, Ground(cells[c].Node) ?? Ground(row) ?? Ground(group)), held);
                    }
                    foreach (var h in held) { h.Above += height; h.Left--; }
                    foreach (var ends in held.Where(h => h.Left == 0).OrderByDescending(h => h.Fills).ToList())
                    {
                        held.Remove(ends);
                        var rect = new Rect(ends.X, ends.Top, ends.Width, ends.Above);
                        for (int i = ends.Places; i < ends.End; i++) Places[i].PutIn(rect);
                        Fill(ends.Fills, Grid(ends.Node, rect, ends.Ground), held);
                    }
                    y += height;
                }
            }
            _fills.InsertRange(fill, Grid(table, new(left - edge.Left, top, all + edge.Left + edge.Right, y + edge.Bottom - top), Ground(table)));
            return y + edge.Bottom + margin.Bottom - at.Y;
        }

        /// <summary>A cell that spans rows, waiting for its last one. Left counts the rows still to come, this one included,
        /// and Above the height of those already done.</summary>
        private sealed class Spanning(NoteNode node, int column, int span, int left, double x, double width, double top, double tall, int places, int end, int fills, IBrush? ground)
        {
            internal NoteNode Node { get; } = node;
            internal int Column { get; } = column;
            internal int Span { get; } = span;
            internal int Left { get; set; } = left;
            internal double X { get; } = x;
            internal double Width { get; } = width;
            internal double Top { get; } = top;
            internal double Tall { get; } = tall;
            internal double Above { get; set; }
            internal int Places { get; } = places;
            internal int End { get; } = end;
            internal int Fills { get; set; } = fills;
            internal IBrush? Ground { get; } = ground;
        }


        // Fills go in behind what a cell holds; a cell still waiting to be filled moves along with what it held.
        private void Fill(int at, List<(Rect, IBrush)> fills, List<Spanning> waiting)
        {
            _fills.InsertRange(at, fills);
            foreach (var w in waiting) if (w.Fills >= at) w.Fills += fills.Count;
        }

        private IBrush? Ground(NoteNode node) => NoteTableStyle.Shade(node) == null ? CharacterLook.Behind(node, _note)
            : _note.Header ?? new SolidColorBrush((_note.Text as ISolidColorBrush)?.Color ?? Colors.Gray, 0.12).ToImmutable();

        /// <summary>A table or a cell of one: its ground and its lines, which can be dotted or dashed.</summary>
        private List<(Rect, IBrush)> Grid(NoteNode node, Rect r, IBrush? ground)
        {
            var fills = new List<(Rect, IBrush)>();
            if (ground != null) fills.Add((r, ground));
            if ((_note.Lines ?? CharacterLook.Line(NoteTableStyle.LineColor(node), _note)) is not { } line) return fills;
            var edge = CharacterLook.Sides(node["BorderThickness"]);
            var pattern = NoteTableStyle.Pattern(node);
            void Line(Rect place, bool upright)
            {
                double thick = upright ? place.Width : place.Height;
                if (thick <= 0) return;
                if (pattern == TableLinePattern.Solid || line is not ISolidColorBrush { Color: var ink }) { fills.Add((place, line)); return; }
                // The Windows app fills these with the squares of a checkerboard, so in a thick line the dots alternate.
                double run = pattern == TableLinePattern.Dotted ? 1 : 4;
                for (int i = 0; i * run < thick; i++)
                {
                    double part = Math.Min(run, thick - i * run);
                    fills.Add((upright ? new(place.X + i * run, place.Y, part, place.Height) : new(place.X, place.Y + i * run, place.Width, part), Broken(ink, run, upright, later: i % 2 == 1)));
                }
            }
            Line(new(r.X, r.Y, edge.Left, r.Height), true);
            Line(new(r.X, r.Y, r.Width, edge.Top), false);
            Line(new(r.Right - edge.Right, r.Y, edge.Right, r.Height), true);
            Line(new(r.X, r.Bottom - edge.Bottom, r.Width, edge.Bottom), false);
            return fills;
        }

        private static IBrush Broken(Color ink, double run, bool upright, bool later)
        {
            var none = Color.FromArgb(0, ink.R, ink.G, ink.B);
            var (first, second) = later ? (none, ink) : (ink, none);
            return new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Absolute), EndPoint = upright ? new(0, run * 2, RelativeUnit.Absolute) : new(run * 2, 0, RelativeUnit.Absolute),
                SpreadMethod = GradientSpreadMethod.Repeat, GradientStops = [new(first, 0), new(first, 0.5), new(second, 0.5), new(second, 1)],
            }.ToImmutable();
        }

        private List<(Rect, IBrush)> Box(NoteNode node, Rect r, IBrush? behind)
        {
            var fills = new List<(Rect, IBrush)>();
            if ((CharacterLook.Behind(node, _note) ?? behind) is { } back) fills.Add((r, back));
            if (CharacterLook.Brush(node["BorderBrush"]) is not { } line) return fills;
            var edge = CharacterLook.Sides(node["BorderThickness"]);
            if (edge.Left > 0) fills.Add((new(r.X, r.Y, edge.Left, r.Height), line));
            if (edge.Top > 0) fills.Add((new(r.X, r.Y, r.Width, edge.Top), line));
            if (edge.Right > 0) fills.Add((new(r.Right - edge.Right, r.Y, edge.Right, r.Height), line));
            if (edge.Bottom > 0) fills.Add((new(r.X, r.Bottom - edge.Bottom, r.Width, edge.Bottom), line));
            return fills;
        }

        /// <summary>Columns with a width get it, and the rest share what is left.</summary>
        private static double[] Columns(NoteNode table, double width)
        {
            int count = NoteTableStyle.ColumnCount(table);
            var named = table.Property("Columns")?.Element.Elements().Select(c => (string?)c.Attribute("Width")).ToList() ?? [];
            var columns = new double[Math.Max(1, count)];
            var shares = new double[columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                string? value = i < named.Count ? named[i] : null;
                if (CharacterLook.Number(value) is >= 0 and var fixedWidth) columns[i] = fixedWidth;
                else shares[i] = value is { Length: > 1 } && value[^1] == '*' ? CharacterLook.Number(value[..^1]) ?? 1 : 1;
            }
            double rest = Math.Max(0, width - columns.Sum()), all = shares.Sum();
            for (int i = 0; i < columns.Length; i++)
                if (shares[i] > 0) columns[i] = Math.Max(24, rest * shares[i] / all);
            return columns;
        }

        // ---- Drawing ----

        internal void DrawBehind(DrawingContext context, Point at)
        {
            // The dots of a line are counted from where the note starts and not from the window, so they scroll with it.
            using var _ = context.PushTransform(Matrix.CreateTranslation(at.X, at.Y));
            foreach (var (rect, brush) in _fills) context.FillRectangle(brush, rect);
        }

        internal void DrawText(DrawingContext context, Point at, double from, double to)
        {
            foreach (var beside in Floats)
                if (at.Y + beside.Rect.Bottom >= from && at.Y + beside.Rect.Y <= to) beside.Image.Draw(context, beside.Rect.Translate(at), _note.Faint);
            foreach (var (text, place) in _markers)
                if (at.Y + place.Y + text.Height >= from && at.Y + place.Y <= to) text.Draw(context, at + place, from, to);
            foreach (var place in Places)
            {
                var rect = place.Rect.Translate(at);
                if (rect.Bottom < from || rect.Y > to) continue;
                if (place.Text != null) place.Text.Draw(context, rect.Position, from, to);
                else place.Image!.Draw(context, rect, _note.Faint);
            }
        }
    }
}
