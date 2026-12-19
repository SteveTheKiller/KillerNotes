using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using KillerNotes.Documents;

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
        internal Rect? Cell { get; set; }
    }

    /// <summary>
    /// One of the elements a note is made of, laid out with everything inside it: a paragraph, a whole
    /// list or a whole table. Until it comes near the screen only its height is guessed. Paragraphs
    /// that did not change keep their layout from one edit to the next.
    /// </summary>
    internal sealed class BlockLayout
    {
        private const double ListIndent = 24;

        private sealed record Known(ParagraphLayout Layout, CharacterLook Around, double Width, NoteLook Note);
        private static readonly ConditionalWeakTable<NoteNode, Known> Paragraphs = [];

        private readonly List<(Rect Rect, IBrush Brush)> _fills = [];
        private readonly List<(ParagraphLayout Text, Point At)> _markers = [];
        private readonly NoteLook _note;
        private readonly double _enough;
        private BlockLayout? _was;
        private int _blocks;

        internal NoteNode Node { get; }
        internal double Height { get; }
        internal bool IsGuess { get; }
        internal List<PlacedBlock> Places { get; } = [];

        /// <summary>The baseline of each line that has a number of its own. A table is one of them.</summary>
        internal List<double> Lines { get; } = [];

        private bool _inTable;

        /// <summary>How many lines of an element have a number, without laying it out.</summary>
        internal static int LinesIn(NoteNode node) => node.Kind != NodeKind.Table && NoteTree.Holds(node.Kind) ? node.Children.Sum(LinesIn) : 1;

        /// <summary>What is above this height is right. Infinity once everything is.</summary>
        internal double Ready { get; } = double.PositiveInfinity;

        private BlockLayout(NoteNode node, double height, NoteLook note) => (Node, Height, IsGuess, _note) = (node, height, true, note);

        /// <param name="was">What an edit put this in the place of, if anything. It only saves work.</param>
        /// <param name="enough">How far down it has to be right after an edit.</param>
        internal BlockLayout(NoteNode node, CharacterLook around, NoteLook note, double width, BlockLayout? was, double enough)
        {
            (Node, _note, _was, _enough) = (node, note, was, enough);
            Height = Place(node, around, new(0, 0), width);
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

        // ---- Putting things in place. Each of these returns the height it took. ----

        private double Place(NoteNode node, CharacterLook around, Point at, double width) => node.Kind switch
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
            var text = Layout(node, around, width, _enough - at.Y - margin.Top);
            if (!_inTable) Lines.Add(at.Y + margin.Top + text.Baseline);
            Places.Add(new(_blocks++, new(at.X + margin.Left, at.Y + margin.Top, Math.Max(0, width), text.Height), text, null));
            return margin.Top + text.Height + margin.Bottom;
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

        private ParagraphLayout Layout(NoteNode node, CharacterLook around, double width, double enough)
        {
            bool isKnown = Paragraphs.TryGetValue(node, out var known) && known.Width == width && known.Around == around && ReferenceEquals(known.Note, _note);
            if (isKnown && known!.Layout.Ready >= enough) return known.Layout;
            var was = _was != null && _blocks < _was.Places.Count ? _was.Places[_blocks].Text : null;
            var layout = isKnown ? new ParagraphLayout(known!.Layout, enough) : new ParagraphLayout(node, around, _note, width, was, enough);
            Paragraphs.AddOrUpdate(node, new(layout, around, width, _note));
            return layout;
        }

        private double Object(NoteNode node, Point at, double width)
        {
            var image = new NoteImage(node, Math.Max(20, width));
            if (!_inTable) Lines.Add(at.Y + _note.Size);
            Places.Add(new(_blocks++, new(at, image.Size), null, image));
            return image.Size.Height;
        }

        private double List(NoteNode list, CharacterLook look, Point at, double width)
        {
            double height = 0;
            // The markers stand on the side where the text starts.
            bool leftward = ParagraphLayout.Reading(list, look) == FlowDirection.RightToLeft;
            for (int i = 0; i < list.Children.Count; i++)
            {
                int first = Places.Count;
                double top = at.Y + height;
                height += Stack(list.Children[i], look.Inside(list.Children[i]), new(leftward ? at.X : at.X + ListIndent, top), width - ListIndent);
                string marker = ListMarker.For(list, i);
                if (marker.Length == 0 || Places.Count == first) continue;
                var text = new ParagraphLayout(NoteNode.Paragraph(NoteNode.Run(marker)), look, _note, 200);
                var beside = Places[first];
                double y = beside.Text is { } line ? beside.Rect.Y + line.Baseline - text.Baseline : beside.Rect.Y;
                double from = text.Caret(0).X, to = text.Caret(marker.Length).X;
                double x = leftward ? at.X + width - ListIndent + 6 - Math.Min(from, to) : at.X + ListIndent - 6 - Math.Max(from, to);
                _markers.Add((text, new(x, y)));
            }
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
            int fill = _fills.Count;
            foreach (var group in table.Children)
                foreach (var row in group.Children)
                {
                    double done = 0, height = 0;
                    int column = 0;
                    var cells = new List<(NoteNode Node, double X, double Width, int Places, int Fills)>();
                    foreach (var cell in row.Children)
                    {
                        int span = Math.Max(1, (int)(CharacterLook.Number(cell["ColumnSpan"]) ?? 1));
                        double wide = columns.Skip(column).Take(span).Sum();
                        column += span;
                        double x = leftward ? left + all - done - wide : left + done;
                        var inner = CharacterLook.Sides(cell["Padding"]);
                        var border = CharacterLook.Sides(cell["BorderThickness"]);
                        var pad = new Thickness(inner.Left + border.Left, inner.Top + border.Top, inner.Right + border.Right, inner.Bottom + border.Bottom);
                        cells.Add((cell, x, wide, Places.Count, _fills.Count));
                        double tall = Stack(cell, look.Inside(group).Inside(row).Inside(cell), new(x + pad.Left, y + pad.Top), wide - pad.Left - pad.Right);
                        height = Math.Max(height, tall + pad.Top + pad.Bottom);
                        done += wide;
                    }
                    for (int c = cells.Count - 1; c >= 0; c--)
                    {
                        var rect = new Rect(cells[c].X, y, cells[c].Width, height);
                        for (int i = cells[c].Places; i < (c + 1 < cells.Count ? cells[c + 1].Places : Places.Count); i++) Places[i].Cell ??= rect;
                        // Behind whatever the cell holds, such as a table of its own.
                        _fills.InsertRange(cells[c].Fills, Box(cells[c].Node, rect, CharacterLook.Behind(row) ?? CharacterLook.Behind(group)));
                    }
                    y += height;
                }
            _fills.InsertRange(fill, Box(table, new(left - edge.Left, top, all + edge.Left + edge.Right, y + edge.Bottom - top), null));
            return y + edge.Bottom + margin.Bottom - at.Y;
        }

        private static List<(Rect, IBrush)> Box(NoteNode node, Rect r, IBrush? behind)
        {
            var fills = new List<(Rect, IBrush)>();
            if ((CharacterLook.Behind(node) ?? behind) is { } back) fills.Add((r, back));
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
            int count = table.Children.SelectMany(g => g.Children)
                .Select(r => r.Children.Sum(c => Math.Max(1, (int)(CharacterLook.Number(c["ColumnSpan"]) ?? 1)))).DefaultIfEmpty(1).Max();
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
            foreach (var (rect, brush) in _fills) context.FillRectangle(brush, rect.Translate(at));
        }

        internal void DrawText(DrawingContext context, Point at, double from, double to)
        {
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
