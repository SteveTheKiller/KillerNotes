using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    /// <summary>The colors and font a note is drawn with where it says nothing itself.</summary>
    internal sealed record NoteLook(FontFamily Family, double Size, IBrush Text, IBrush Link, IBrush Selection, IBrush Faint)
    {
        internal CharacterLook Plain => new(Family, Size, FontWeight.Normal, FontStyle.Normal, Text, FlowDirection.LeftToRight);
    }

    /// <summary>The character formatting that passes down from an element to what is inside it.</summary>
    internal sealed record CharacterLook(FontFamily Family, double Size, FontWeight Weight, FontStyle Style, IBrush Text, FlowDirection Direction)
    {
        internal CharacterLook Inside(NoteNode node)
        {
            if (node.Attributes.Count == 0 && node.Kind is not (NodeKind.Bold or NodeKind.Italic)) return this;
            var look = this;
            if (NoteFormat.Own(node, "FontFamily") is { Length: > 0 } family) look = look with { Family = new FontFamily(family) };
            if (Number(node["FontSize"]) is > 0 and < 1000 and var size) look = look with { Size = size };
            if (NoteFormat.Own(node, "FontWeight") is { } weight) look = look with { Weight = Enum.TryParse(weight, out FontWeight w) ? w : FontWeight.Normal };
            if (NoteFormat.Own(node, "FontStyle") is { } style) look = look with { Style = Enum.TryParse(style, out FontStyle s) ? s : FontStyle.Normal };
            if (Brush(node["Foreground"]) is { } text) look = look with { Text = text };
            if (node["FlowDirection"] is { } direction)
                look = look with { Direction = direction == "RightToLeft" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            return look;
        }

        internal static double? Number(string? value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : null;

        internal static IBrush? Brush(string? value) => value != null && Color.TryParse(value, out var color) ? new SolidColorBrush(color).ToImmutable() : null;

        /// <summary>One number for every side, or two, or four.</summary>
        internal static Thickness Sides(string? value)
        {
            var sides = (value ?? "").Split(',').Select(s => Number(s) ?? 0).ToArray();
            return sides.Length switch { 1 => new(sides[0]), 2 => new(sides[0], sides[1]), 4 => new(sides[0], sides[1], sides[2], sides[3]), _ => default };
        }
    }

    /// <summary>
    /// One paragraph set in lines. A position in it is the same number the engine uses: a character is
    /// one wide, and so is a line break or a picture.
    /// </summary>
    internal sealed class ParagraphLayout
    {
        private readonly TextLayout _layout;
        private readonly string _text;   // as the engine counts it

        internal int Length => _text.Length;
        internal double Height => Math.Ceiling(_layout.Height);   // whole pixels, so that lines stand evenly
        internal double Baseline => _layout.Baseline;

        internal ParagraphLayout(NoteNode paragraph, CharacterLook around, NoteLook note, double width)
        {
            _text = NoteInlines.Text(paragraph);
            var look = around.Inside(paragraph);
            var source = new Source();
            source.Add(paragraph, look, note);
            var alignment = paragraph["TextAlignment"] switch
            {
                "Center" => TextAlignment.Center,
                "Right" => TextAlignment.Right,
                "Justify" => TextAlignment.Justify,
                _ => TextAlignment.Start,
            };
            // An empty line is as high as the text that would be typed on it.
            var empty = NoteInlines.Runs(paragraph).FirstOrDefault() is { } run && _text.Length == 0 ? look.Inside(run) : look;
            _layout = new TextLayout(source, new GenericTextParagraphProperties(look.Direction, alignment, true, false,
                Source.Properties(empty, null, null, BaselineAlignment.Baseline), TextWrapping.Wrap, double.NaN, 0, 0), maxWidth: Math.Max(20, width));
        }

        // ---- Places ----

        internal Rect Caret(int offset)
        {
            var place = _layout.HitTestTextPosition(Math.Clamp(offset, 0, Length));
            return new(place.X, place.Y, 1, place.Height);
        }

        /// <summary>The offset nearest to a point, never inside a character made of several parts.</summary>
        internal int Offset(Point point)
        {
            double top = 0;
            TextLine line = _layout.TextLines[0];
            for (int i = 0; i < _layout.TextLines.Count; i++)
            {
                line = _layout.TextLines[i];
                if (point.Y < top + line.Height) break;
                top += line.Height;
            }
            var hit = line.GetCharacterHitFromDistance(point.X);
            int offset = hit.FirstCharacterIndex + hit.TrailingLength;
            // Past the end of a row that is not the last one, the place meant is before whatever ended it.
            int end = line.FirstTextSourceIndex + line.Length;
            if (end < Length || line.NewLineLength > 0)
                if (offset >= end && end > line.FirstTextSourceIndex && (line.NewLineLength > 0 || char.IsWhiteSpace(_text[end - 1]))) offset = end - 1;
            offset = Math.Clamp(offset, 0, Length);
            return offset == 0 ? 0 : TextSteps.Next(_text, TextSteps.Previous(_text, offset));
        }

        internal (int Start, int End) RowAt(int offset)
        {
            var line = _layout.TextLines[_layout.GetLineIndexFromCharacterIndex(offset, false)];
            int end = line.FirstTextSourceIndex + line.Length;
            if (line.NewLineLength > 0 || (end < Length && end > line.FirstTextSourceIndex && char.IsWhiteSpace(_text[end - 1]))) end--;
            return (line.FirstTextSourceIndex, Math.Min(end, Length));
        }

        internal IEnumerable<Rect> Range(int start, int end) => end > start ? _layout.HitTestTextRange(start, end - start) : [];

        /// <summary>Draws the rows that show between two heights.</summary>
        internal void Draw(DrawingContext context, Point at, double from, double to)
        {
            double y = at.Y;
            foreach (var line in _layout.TextLines)
            {
                if (y > to) return;
                if (y + line.Height >= from) line.Draw(context, new(at.X, y));   // it adds its own indent
                y += line.Height;
            }
        }

        // ---- The text as Avalonia asks for it ----

        private sealed class Source : ITextSource
        {
            private readonly List<(int Start, TextRun Run)> _runs = [];
            private int _length;

            internal static TextRunProperties Properties(CharacterLook look, TextDecorationCollection? decorations, IBrush? background, BaselineAlignment baseline) =>
                new GenericTextRunProperties(new Typeface(look.Family, look.Style, look.Weight), look.Size, decorations, look.Text, background, baseline);

            internal void Add(NoteNode parent, CharacterLook look, NoteLook note, List<string>? decorations = null, IBrush? background = null)
            {
                foreach (var node in parent.Children)
                {
                    var inside = look.Inside(node);
                    var lines = NoteFormat.DecorationsOf(node) is { Count: > 0 } own ? [.. decorations ?? [], .. own] : decorations;
                    var behind = CharacterLook.Brush(node["Background"]) ?? background;
                    if (node.Kind == NodeKind.Run)
                    {
                        if (node.Text.Length > 0)
                            Add(new TextCharacters(node.Text, Properties(inside, Decorations(lines), behind, Enum.TryParse(node["BaselineAlignment"], out BaselineAlignment b) ? b : default)));
                    }
                    else if (node.Kind == NodeKind.Hyperlink)
                        Add(node, inside with { Text = CharacterLook.Brush(node["Foreground"]) ?? note.Link }, note, [.. lines ?? [], "Underline"], behind);
                    else if (NoteInlines.IsSpan(node.Kind)) Add(node, inside, note, lines, behind);
                    else if (node.Kind == NodeKind.LineBreak) Add(new TextCharacters("\n", Properties(inside, null, null, default)));
                    else Add(new PictureRun(node, note, Properties(inside, null, null, default)));
                }
            }

            private void Add(TextRun run)
            {
                _runs.Add((_length, run));
                _length += run.Length;
            }

            private static TextDecorationCollection? Decorations(List<string>? names)
            {
                if (names == null) return null;
                var all = new TextDecorationCollection();
                foreach (string name in names.Distinct())
                    if (Enum.TryParse(name == "OverLine" ? "Overline" : name, out TextDecorationLocation location)) all.Add(new TextDecoration { Location = location });
                return all;
            }

            public TextRun? GetTextRun(int index)
            {
                if (index >= _length) return new TextEndOfParagraph();
                int low = 0, high = _runs.Count - 1;
                while (low < high)
                {
                    int middle = (low + high + 1) / 2;
                    if (_runs[middle].Start <= index) low = middle; else high = middle - 1;
                }
                var (start, run) = _runs[low];
                return index == start ? run : new TextCharacters(run.Text.Slice(index - start), run.Properties!);
            }
        }
    }

    /// <summary>A picture in a note, or a gray box in place of something that cannot be drawn yet.</summary>
    internal sealed class NoteImage
    {
        private static readonly ConditionalWeakTable<NotePicture, Bitmap> Decoded = [];
        private readonly Bitmap? _bitmap;

        internal Size Size { get; }

        internal NoteImage(NoteNode holder)
        {
            var image = holder.Kind == NodeKind.Image ? holder : holder.Descendants().FirstOrDefault(n => n.Kind == NodeKind.Image);
            if (image?.Picture is { } picture && !Decoded.TryGetValue(picture, out _bitmap))
            {
                try { Decoded.Add(picture, _bitmap = new Bitmap(new MemoryStream(picture.Bytes))); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { }
            }
            var own = _bitmap?.Size ?? new Size(64, 24);
            double? width = CharacterLook.Number(image?["Width"]), height = CharacterLook.Number(image?["Height"]);
            double ratio = own.Width > 0 ? own.Height / own.Width : 1;
            double w = width ?? (height is { } h && ratio > 0 ? h / ratio : own.Width);
            Size = new(Math.Clamp(w, 1, 8000), Math.Clamp(height ?? w * ratio, 1, 8000));
        }

        internal void Draw(DrawingContext context, Rect at, IBrush faint)
        {
            if (_bitmap != null) context.DrawImage(_bitmap, at);
            else context.DrawRectangle(null, new Pen(faint), at.Deflate(0.5));
        }
    }

    internal sealed class PictureRun(NoteNode node, NoteLook note, TextRunProperties properties) : DrawableTextRun
    {
        private readonly NoteImage _image = new(node);

        public override TextRunProperties Properties => properties;
        public override Size Size => _image.Size;
        public override double Baseline => _image.Size.Height;
        public override void Draw(DrawingContext context, Point origin) => _image.Draw(context, new(origin, Size), note.Faint);
    }
}
