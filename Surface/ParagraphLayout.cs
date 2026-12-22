using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    /// <summary>The colors and font a note is drawn with where it says nothing itself.</summary>
    /// <param name="StoredFamily">The body font the note was saved with. It is drawn in Family.</param>
    /// <param name="StoredSize">The body size it was saved with. Every size is drawn in proportion to Size.</param>
    internal sealed record NoteLook(FontFamily Family, double Size, IBrush Text, IBrush Link, IBrush Selection, IBrush Faint,
        string StoredFamily = NoteLook.FirstFamily, double StoredSize = NoteLook.FirstSize)
    {
        // What notes were saved with before they said so themselves.
        internal const string FirstFamily = "Segoe UI";
        internal const double FirstSize = NoteEditor.BodySize;

        /// <summary>The way of the app, for lines that do not say which way they read.</summary>
        internal FlowDirection Direction { get; init; }

        /// <summary>The colors drawn over lines and not stored (NoteSurface.Tint).</summary>
        internal ConditionalWeakTable<NoteNode, NoteTint[]>? Tints { get; init; }

        /// <summary>What the app draws itself in place of a picture (NoteSurface.DrawPicture).</summary>
        internal Func<NoteNode, IDrawnPicture?>? Drawn { get; init; }

        /// <summary>The color of every table line (NoteSurface.TableLines).</summary>
        internal IBrush? Lines { get; init; }

        /// <summary>The ground of a table's header (NoteSurface.TableHeader).</summary>
        internal IBrush? Header { get; init; }

        /// <summary>The note's colors are the theme's as it is now (NoteSurface.LiveColors).</summary>
        internal bool Live { get; init; }

        internal CharacterLook Plain => new(this, Family, Size, FontWeight.Normal, FontStyle.Normal, Text, Direction);

        /// <summary>This look for a note, which says on its outermost element what it was saved with.</summary>
        internal NoteLook For(NoteNode note) => this with
        {
            StoredFamily = note["FontFamily"] is { Length: > 0 } family ? family : FirstFamily,
            StoredSize = CharacterLook.Number(note["FontSize"]) is > 0 and < 1000 and var size ? size : FirstSize,
        };
    }

    /// <summary>The character formatting that passes down from an element to what is inside it.</summary>
    /// <param name="Ink">The text color as stored, when it is only the one of a theme.</param>
    /// <param name="Ground">The color somebody put behind the text.</param>
    internal sealed record CharacterLook(NoteLook Note, FontFamily Family, double Size, FontWeight Weight, FontStyle Style, IBrush Text, FlowDirection Direction,
        Color? Ink = null, Color? Ground = null, string? Variant = null)
    {
        internal CharacterLook Inside(NoteNode node)
        {
            if (node.Attributes.Count == 0 && node.Kind is not (NodeKind.Bold or NodeKind.Italic)) return this;
            var look = this;
            if (NoteFormat.Own(node, "FontFamily") is { Length: > 0 } family)
                look = look with { Family = string.Equals(family, Note.StoredFamily, StringComparison.OrdinalIgnoreCase) ? Note.Family : new FontFamily(Available(family)) };
            if (Number(node["FontSize"]) is > 0 and < 1000 and var size) look = look with { Size = size * Note.Size / Note.StoredSize };
            if (NoteFormat.Own(node, "FontWeight") is { } weight) look = look with { Weight = Enum.TryParse(weight, out FontWeight w) && (int)w is >= 1 and <= 999 ? w : FontWeight.Normal };
            if (NoteFormat.Own(node, "FontStyle") is { } style) look = look with { Style = Enum.TryParse(style, out FontStyle s) ? s : FontStyle.Normal };
            if (Parse(node["Foreground"]) is { } text)
                look = IsOfATheme(text) ? look with { Text = Note.Text, Ink = text } : look with { Text = new SolidColorBrush(text).ToImmutable(), Ink = null };
            if (Parse(node["Background"]) is { } ground && Drawn(ground, Note)) look = look with { Ground = ground };
            // The highlighter puts black on yellow, and that black has to stay.
            if (look is { Ink: { } ink, Ground: { } behind } && Luminance(behind) >= 0.5 && Luminance(ink) < 0.5)
                look = look with { Text = new SolidColorBrush(ink).ToImmutable() };
            // 2.0.0 kept Ctrl+= as WPF's Typography.Variants; it is drawn as 2.0.1 stores it (below).
            if (NoteFormat.Own(node, NoteEditor.Variants) is { } variant)
                look = look with { Variant = variant is "Subscript" or "Superscript" ? variant : null };
            if (node["FlowDirection"] is { } direction)
                look = look with { Direction = direction == "RightToLeft" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            return look;
        }

        internal static double? Number(string? value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : null;

        internal static IBrush? Brush(string? value) => Parse(value) is { } color ? new SolidColorBrush(color).ToImmutable() : null;

        /// <summary>A color that is only the text of the theme it was saved in gives the text of this one.</summary>
        internal static IBrush? Line(string? value, NoteLook note) => Parse(value) is { } color && IsOfATheme(color) ? note.Text : Brush(value);

        /// <summary>The color behind something, unless it is only the background of the theme it was saved in.</summary>
        internal static IBrush? Behind(NoteNode node, NoteLook note) => Parse(node["Background"]) is { } color && Drawn(color, note) ? new SolidColorBrush(color).ToImmutable() : null;

        // A live color is the theme's own, so even one that looks like a page is meant.
        private static bool Drawn(Color ground, NoteLook note) => note.Live ? ground.A != 0 : !IsOfATheme(ground);

        private static Color? Parse(string? value) => value != null && Color.TryParse(value, out var color) ? color : null;

        // The mono font of the Windows app, with what other systems call theirs.
        private static string Available(string family) => family.Equals("Consolas", StringComparison.OrdinalIgnoreCase) ? "Consolas, monospace" : family;

        /// <summary>Black, white and the grays near them are the text and the page of some theme. A gray
        /// in between belongs to none, so somebody picked it. The Windows app draws the same line.</summary>
        private static bool IsOfATheme(Color c)
        {
            if (c.A == 0) return true;
            int spread = Math.Max(Math.Abs(c.R - c.G), Math.Max(Math.Abs(c.G - c.B), Math.Abs(c.R - c.B)));
            return spread <= 24 && Luminance(c) is < 0.2 or >= 0.6;
        }

        private static double Luminance(Color c)
        {
            static double Linear(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        /// <summary>One number for every side, or two, or four.</summary>
        internal static Thickness Sides(string? value)
        {
            var sides = (value ?? "").Split(',').Select(s => Number(s) ?? 0).ToArray();
            return sides.Length switch { 1 => new(sides[0]), 2 => new(sides[0], sides[1]), 4 => new(sides[0], sides[1], sides[2], sides[3]), _ => default };
        }
    }

    /// <summary>A stretch of a paragraph that has something standing beside it, and how far that reaches in from either
    /// side. Heights are counted from the top of the paragraph.</summary>
    internal readonly record struct Band(double Top, double Bottom, double Left, double Right)
    {
        /// <summary>Less room than this beside a picture is left empty, and the text goes on below it.</summary>
        internal const double Least = 72;

        /// <summary>The first place from a height down with enough room: how far down it is, and what is taken there.</summary>
        internal static (double Skip, double Left, double Right) Find(IReadOnlyList<Band> bands, double top, double tall, double width, double least)
        {
            for (double at = top; ;)
            {
                double left = 0, right = 0, end = double.PositiveInfinity;
                foreach (var band in bands)
                {
                    if (band.Bottom <= at || band.Top >= at + tall) continue;
                    (left, right, end) = (Math.Max(left, band.Left), Math.Max(right, band.Right), Math.Min(end, band.Bottom));
                }
                if (double.IsInfinity(end) || width - left - right >= least) return (at - top, left, right);
                at = end;
            }
        }
    }

    /// <summary>
    /// One paragraph set in lines. A position in it is the same number the engine uses: a character is
    /// one wide, and so is a line break or a picture.
    /// </summary>
    /// <remarks>
    /// Avalonia shapes all of a paragraph before it wraps the first row, which takes too long for every
    /// key in a very long one. Those are wrapped in parts, and after an edit only the rows around it are
    /// wrapped again.
    ///
    /// A key can push a word down from every row after it, up to the end of the paragraph. So the caller
    /// says how far down the rows have to be right. Below that they may stay as they were, with a row
    /// in between that ends early to meet them. Ready says where that is, and laying it out again with
    /// more asked for moves it down until it is gone.
    /// </remarks>
    internal sealed class ParagraphLayout
    {
        /// <summary>A row of text. Its line counts from the start of the part it was wrapped in. An early
        /// one ends where the old rows go on, and not where it is full.</summary>
        private readonly record struct Row(TextLine Line, int Base, bool Early = false)
        {
            internal int Start => Base + Line.FirstTextSourceIndex;
            internal int End => Start + Line.Length;   // the last one counts the end of the paragraph too

            /// <summary>How far it is moved in by a picture beside it.</summary>
            internal double X { get; init; }

            /// <summary>What is left empty above it.</summary>
            internal double Gap { get; init; }
        }

        private const int Long = 4000, Part = 2000, Margin = 32;

        private List<Row> _rows;
        private double[] _tops;            // where each row starts, and where the last one ends
        private int _early;                // the first row that ends early, or the number of rows
        private readonly string _text;     // as the engine counts it
        private readonly Source _source;
        private readonly bool _inParts;
        private readonly TextParagraphProperties _properties;

        // The same for every line after the paragraph's first, which a part or an edit can start with: no first-line indent.
        private readonly TextParagraphProperties _later;

        private TextParagraphProperties For(int at) => at == 0 ? _properties : _later;
        // The first line's settings for the room it has: beside a picture the indent is held to half of that room.
        private readonly Func<double, TextParagraphProperties> _indented;
        private readonly (double Width, NoteLook Note, CharacterLook Look, TextAlignment Alignment) _setting;

        internal int Length => _text.Length;
        internal double Height => Math.Ceiling(_tops[^1]);   // whole pixels, so that lines stand evenly
        internal double Baseline => _tops[0] + _rows[0].Line.Baseline;

        internal bool IsRightToLeft => _properties.FlowDirection == FlowDirection.RightToLeft;

        /// <summary>How far in its first row starts.</summary>
        internal double Indent => _rows[0].X;

        /// <summary>The width of its longest row.</summary>
        internal double Longest => _rows.Max(row => row.Line.WidthIncludingTrailingWhitespace);

        /// <summary>The rows above this height are right. Infinity once all of them are.</summary>
        internal double Ready => _early < _rows.Count ? _tops[_early] : double.PositiveInfinity;

        /// <param name="was">The layout before an edit, if there was one. It only saves work.</param>
        /// <param name="enough">How far down the rows after an edit have to be right.</param>
        /// <param name="bands">What stands beside it, which the rows have to go around. With null, a picture that belongs
        /// beside the text is drawn in its line.</param>
        internal ParagraphLayout(NoteNode paragraph, CharacterLook around, NoteLook note, double width, ParagraphLayout? was = null, double enough = double.PositiveInfinity,
            IReadOnlyList<Band>? bands = null)
        {
            _text = NoteInlines.Text(paragraph);
            var look = around.Inside(paragraph);
            look = look with { Direction = Reading(paragraph, _text, look) };
            width = Math.Max(20, width);
            var source = _source = new Source { Widest = width, Floats = bands != null };
            source.Add(paragraph, look, note);
            if (note.Tints?.TryGetValue(paragraph, out var tints) == true) source.Tint(tints);
            var alignment = paragraph["TextAlignment"] switch
            {
                "Center" => TextAlignment.Center,
                "Right" => TextAlignment.Right,
                "Justify" => TextAlignment.Justify,
                _ => TextAlignment.Start,
            };
            // An empty line is as high as the text that would be typed on it.
            var empty = NoteInlines.Runs(paragraph).FirstOrDefault() is { } run && _text.Length == 0 ? look.Inside(run) : look;
            _indented = room => new GenericTextParagraphProperties(look.Direction, alignment, true, false,
                Source.Properties(empty, null, null, BaselineAlignment.Baseline), TextWrapping.Wrap, double.NaN, FirstIndent(paragraph, room), 0);
            _properties = _indented(width);
            _later = new GenericTextParagraphProperties(look.Direction, alignment, true, false,
                Source.Properties(empty, null, null, BaselineAlignment.Baseline), TextWrapping.Wrap, double.NaN, 0, 0);
            _setting = (width, note, look, alignment);
            if (bands is { Count: > 0 }) { SetRows(WrapBeside(bands)); return; }

            // Right to left text depends on what is far before it, and justified rows on being the last.
            _inParts = Length > Long && look.Direction == FlowDirection.LeftToRight && alignment != TextAlignment.Justify && !HasRightToLeft(_text);
            if (!_inParts) SetRows([.. new TextLayout(source, _properties, maxWidth: width).TextLines.Select(line => new Row(line, 0))]);
            else if (was is { _inParts: true } && was._setting == _setting)
            {
                var (head, tail) = source.Same(_text, was._source, was._text);
                SetRows(WrapInParts(was, head, tail, enough));
                Finish(enough);
            }
            else SetRows(WrapInParts(null, 0, 0, enough));
        }

        /// <summary>The same paragraph, with its rows right down to a height.</summary>
        internal ParagraphLayout(ParagraphLayout was, double enough)
        {
            (_text, _source, _inParts, _properties, _later, _indented, _setting) = (was._text, was._source, was._inParts, was._properties, was._later, was._indented, was._setting);
            (_rows, _tops, _early) = (was._rows, was._tops, was._early);
            Finish(enough);
        }

        private void Finish(double enough)
        {
            while (Ready < enough) SetRows(WrapInParts(this, int.MaxValue, Length, enough));
        }

        [MemberNotNull(nameof(_rows), nameof(_tops))]
        private void SetRows(List<Row> rows)
        {
            _rows = rows;
            _tops = new double[rows.Count + 1];
            _tops[0] = rows[0].Gap;
            for (int i = 0; i < rows.Count; i++) _tops[i + 1] = _tops[i] + rows[i].Line.Height + (i + 1 < rows.Count ? rows[i + 1].Gap : 0);
            _early = rows.FindIndex(row => row.Early) is >= 0 and var early ? early : rows.Count;
        }

        // ---- Wrapping ----

        /// <summary>The way a list or a table reads, which is the way of its first line.</summary>
        internal static FlowDirection Reading(NoteNode holder, CharacterLook look) =>
            holder.Descendants().FirstOrDefault(n => n.Kind == NodeKind.Paragraph) is { } first
                ? Reading(first, NoteInlines.Text(first), look.Inside(first)) : look.Direction;

        // How far in the first line starts, as WPF's TextIndent: never past the line it is on.
        private static double FirstIndent(NoteNode paragraph, double width) =>
            CharacterLook.Number(paragraph["TextIndent"]) is > 0 and var indent ? Math.Min(indent, width / 2) : 0;

        /// <summary>The way one paragraph reads, by its own setting or else its first letter, as its text is laid out.</summary>
        internal static FlowDirection ReadingOf(NoteNode paragraph, CharacterLook around) =>
            Reading(paragraph, NoteInlines.Text(paragraph), around.Inside(paragraph));

        /// <summary>The first letter of a line decides which way it reads, as it does in the Windows app,
        /// and code reads left to right. A line without letters goes the way around it.</summary>
        private static FlowDirection Reading(NoteNode paragraph, string text, CharacterLook look)
        {
            if (text.Length > 0 && IsCode(paragraph, look)) return FlowDirection.LeftToRight;
            return Reading(text) ?? look.Direction;
        }

        /// <summary>The way the first letter reads, or null when there is none.</summary>
        internal static FlowDirection? Reading(string text)
        {
            for (int i = 0; i < text.Length; i++)
                if (char.IsLetter(text[i])) return HasRightToLeft(text.AsSpan(i, 1)) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            return null;
        }

        // Somebody who reads every note in Consolas does not write code in all of them.
        private static bool IsCode(NoteNode parent, CharacterLook look)
        {
            foreach (var node in parent.Children)
            {
                var inside = look.Inside(node);
                if (node.Kind == NodeKind.Run ? node.Text.Length > 0 && (inside.Family == look.Note.Family || !inside.Family.Name.Contains("Consolas", StringComparison.OrdinalIgnoreCase))
                    : !IsCode(node, inside)) return false;
            }
            return true;
        }

        private static bool HasRightToLeft(ReadOnlySpan<char> text) =>
            text.IndexOfAnyInRange('֐', 'ࣿ') >= 0 || text.IndexOfAnyInRange('יִ', '﷿') >= 0 || text.IndexOfAnyInRange('ﹰ', '﻾') >= 0 ||
            text.IndexOfAny('‏', '‫', '‮') >= 0 || text.IndexOfAny('‪', '‭', '‬') >= 0 || text.IndexOfAnyInRange('⁦', '⁩') >= 0 ||
            text.IndexOfAnyInRange('\uD802', '\uD803') >= 0 || text.IndexOfAnyInRange('\uD83A', '\uD83B') >= 0;

        /// <summary>Each row gets the room there is beside what stands at its height.</summary>
        private List<Row> WrapBeside(IReadOnlyList<Band> bands)
        {
            var rows = new List<Row>();
            double width = _setting.Width, top = 0;
            // A row with nothing in it is as high as any other, and says how high to expect them.
            var empty = new TextLayout(new Source(), _properties, maxWidth: width).TextLines[0];
            double tall = empty.Height;
            TextLine? line = null;
            for (int at = 0; at < Length;)
            {
                double least = Math.Min(width, Band.Least), high = tall;
                while (true)
                {
                    var (skip, left, right) = Band.Find(bands, top, high, width, least);
                    double room = width - left - right;
                    var settings = at == 0 && room < width ? _indented(room) : For(at);
                    if (TextFormatter.Current.FormatLine(_source, at, room, settings, line?.TextLineBreak) is not { Length: > 0 } wrapped) return rows;
                    // Something that cannot be wrapped, such as a wide picture, goes below as well.
                    if (left + right > 0 && wrapped.Width > room + 0.5 && least < width) { least = Math.Min(width, wrapped.Width); continue; }
                    // A row with something tall in it can reach down to one that starts below.
                    if (wrapped.Height > high) { high = wrapped.Height; continue; }
                    rows.Add(new(wrapped, 0) { X = left, Gap = skip });
                    top += skip + wrapped.Height;
                    at += wrapped.Length;
                    line = wrapped;
                    break;
                }
            }
            if (rows.Count == 0 || rows[^1].Line.NewLineLength > 0)
            {
                var (skip, left, _) = Band.Find(bands, top, tall, width, Math.Min(width, Band.Least));
                rows.Add(new(empty, Length) { X = left, Gap = skip });
            }
            return rows;
        }

        /// <param name="head">How much of the start is as it was.</param>
        /// <param name="tail">How much of the end is as it was.</param>
        private List<Row> WrapInParts(ParagraphLayout? was, int head, int tail, double enough)
        {
            var rows = new List<Row>();
            int at = 0, moved = 0, same = int.MaxValue, next = 0;
            double top = 0;
            if (was != null)
            {
                // Where a row ends depends on the word after it, so the row before the edit is not safe.
                int keep = 0;
                while (keep + 1 < was._rows.Count && keep < was._early && was._rows[keep + 1].End < head) keep++;
                rows.AddRange(was._rows.Take(keep));
                top = was._tops[keep];
                if (keep > 0) at = was._rows[keep - 1].End;
                (moved, same, next) = (Length - was.Length, Length - tail, keep);
            }
            for (int size = Part; at < Length;)
            {
                int from = at, to = Math.Min(Length, from + size);
                var part = _source.Part(from, to, last: to == Length);
                TextLine? line = null;
                while (at < to && TextFormatter.Current.FormatLine(part, at - from, _setting.Width, For(at), line?.TextLineBreak) is { } wrapped)
                {
                    var row = new Row(wrapped, from);
                    // Cut off by the end of the part, and not by the width. Spaces all stay on the row they
                    // begin on, so it takes something after them to tell where that row ends.
                    if (to < Length && (row.End > to - (wrapped.NewLineLength > 0 ? 1 : Margin) ||
                        (wrapped.NewLineLength == 0 && _text.AsSpan(row.End, to - row.End).IsWhiteSpace()))) break;
                    rows.Add(row);
                    line = wrapped;
                    at = row.End;
                    top += wrapped.Height;
                    if (at < same || at >= Length) continue;
                    // The rest of the text is as it was. Once a row starts where one did, so are its rows.
                    while (next < was!._rows.Count && was._rows[next].Start < at - moved) next++;
                    if (next == was._rows.Count) continue;
                    if (was._rows[next].Start != at - moved)
                    {
                        if (top < enough) continue;
                        // Early rows of last time are taken up in the new ones, so that they never pile up.
                        int meet = next;
                        while (meet < was._rows.Count && was._rows[meet].Early) meet++;
                        if (meet == was._rows.Count || Early(at, was._rows[meet].Start + moved) is not { } early) continue;
                        rows.AddRange(early);
                        next = meet;
                    }
                    rows.AddRange(was._rows.Skip(next).Select(r => r with { Base = r.Base + moved }));
                    return rows;
                }
                size = at == from ? size * 2 : Part;
            }
            if (rows[^1].Line.NewLineLength > 0)
                rows.Add(new(new TextLayout(new Source(), _later, maxWidth: _setting.Width).TextLines[0], Length));
            return rows;
        }

        /// <summary>Rows for the text up to where the old ones go on. Null if they do not end just there.</summary>
        private List<Row>? Early(int from, int to)
        {
            var rows = new List<Row>();
            var part = _source.Part(from, to, last: false);
            int at = from;
            for (TextLine? line = null; at < to; at = rows[^1].End)
            {
                line = TextFormatter.Current.FormatLine(part, at - from, _setting.Width, For(at), line?.TextLineBreak);
                if (line is not { Length: > 0 }) return null;
                rows.Add(new(line, from, true));
            }
            return at == to ? rows : null;
        }

        // ---- Places ----

        private int RowOf(int offset)
        {
            int low = 0, high = _rows.Count - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (_rows[middle].End > offset) high = middle; else low = middle + 1;
            }
            return low;
        }

        internal Rect Caret(int offset)
        {
            offset = Math.Clamp(offset, 0, Length);
            int at = RowOf(offset);
            var row = _rows[at];
            return new(row.X + row.Line.GetDistanceFromCharacterHit(new(offset - row.Base)), _tops[at], 1, row.Line.Height);
        }

        /// <summary>The offset nearest to a point, never inside a character made of several parts.</summary>
        internal int Offset(Point point)
        {
            int at = 0;
            while (at < _rows.Count - 1 && point.Y >= _tops[at + 1]) at++;
            var (row, line) = (_rows[at], _rows[at].Line);
            var hit = line.GetCharacterHitFromDistance(point.X - row.X);
            int offset = row.Base + hit.FirstCharacterIndex + hit.TrailingLength;
            // Past the end of a row that is not the last one, the place meant is before whatever ended it.
            int end = row.End;
            if (end < Length || line.NewLineLength > 0)
                if (offset >= end && end > row.Start && (line.NewLineLength > 0 || char.IsWhiteSpace(_text[end - 1]))) offset = end - 1;
            offset = Math.Clamp(offset, 0, Length);
            return offset == 0 ? 0 : TextSteps.Next(_text, TextSteps.Previous(_text, offset));
        }

        /// <summary>The picture in the line at an offset and where it is drawn, or null.</summary>
        internal (NoteImage Image, Rect Rect)? ImageAt(int offset)
        {
            if (_source.ImageAt(offset) is not { } image) return null;
            int at = RowOf(offset);
            // It stands on the line of the letters, and a row is a little higher than that.
            return (image, new(new Point(Range(offset, offset + 1).First().X, _tops[at] + _rows[at].Line.Baseline - image.Size.Height), image.Size));
        }

        /// <summary>The height of the line the letters stand on, in the row of a position.</summary>
        internal double BaselineAt(int offset)
        {
            int row = RowOf(offset);
            return _tops[row] + _rows[row].Line.Baseline;
        }

        internal (int Start, int End) RowAt(int offset)
        {
            var row = _rows[RowOf(offset)];
            int end = row.End;
            if (row.Line.NewLineLength > 0 || (end < Length && end > row.Start && char.IsWhiteSpace(_text[end - 1]))) end--;
            return (row.Start, Math.Min(end, Length));
        }

        internal IEnumerable<Rect> Range(int start, int end)
        {
            if (end <= start) yield break;
            for (int i = RowOf(start); i < _rows.Count && _rows[i].Start < end; i++)
            {
                var row = _rows[i];
                int from = Math.Max(start, row.Start);
                Rect? last = null;
                foreach (var bounds in row.Line.GetTextBounds(from - row.Base, Math.Min(end, row.End) - from))
                {
                    var rect = bounds.Rectangle.WithY(_tops[i]).Translate(new(row.X, 0));
                    // One piece where they touch, so that a see-through color shows no seam.
                    if (last is { } before && Math.Abs(before.Right - rect.X) < 0.01) { last = before.WithWidth(before.Width + rect.Width); continue; }
                    if (last != null) yield return last.Value;
                    last = rect;
                }
                if (last != null) yield return last.Value;
            }
        }

        /// <summary>
        /// The letters between two places drawn again in one color on a solid band, as Windows 98 showed a selection
        /// (Shell/EditorSelectionText.cs on Windows). Only text is covered: a picture in the line keeps the see-through
        /// selection under it, so it still shows.
        /// </summary>
        internal void DrawChosen(DrawingContext context, Point at, int start, int end, IBrush band, IBrush ink)
        {
            if (end <= start) return;
            for (int i = RowOf(start); i < _rows.Count && _rows[i].Start < end; i++)
            {
                var (row, line) = (_rows[i], _rows[i].Line);
                var origin = new Point(at.X + row.X, at.Y + _tops[i]);
                // Where each whole run starts, which the glyphs are placed from.
                var starts = new Dictionary<TextRun, double>(ReferenceEqualityComparer.Instance);
                foreach (var bounds in line.GetTextBounds(line.FirstTextSourceIndex, line.Length))
                    foreach (var part in bounds.TextRunBounds)
                        if (part.TextRun is { } run && !starts.ContainsKey(run)) starts[run] = part.Rectangle.X;
                int from = Math.Max(start, row.Start);
                foreach (var bounds in line.GetTextBounds(from - row.Base, Math.Min(end, row.End) - from))
                    foreach (var part in bounds.TextRunBounds)
                    {
                        if (part.TextRun is not ShapedTextRun shaped || !starts.TryGetValue(shaped, out double left)) continue;
                        var rect = new Rect(origin.X + part.Rectangle.X, origin.Y, part.Rectangle.Width, bounds.Rectangle.Height);
                        context.FillRectangle(band, rect);
                        using var _ = context.PushClip(rect);
                        using var __ = context.PushTransform(Matrix.CreateTranslation(origin.X + left, origin.Y + line.Baseline - shaped.Baseline));
                        context.DrawGlyphRun(ink, shaped.GlyphRun);
                    }
            }
        }

        /// <summary>Draws the rows that show between two heights.</summary>
        internal void Draw(DrawingContext context, Point at, double from, double to)
        {
            for (int i = 0; i < _rows.Count && at.Y + _tops[i] <= to; i++)
                if (at.Y + _tops[i + 1] >= from) _rows[i].Line.Draw(context, new(at.X + _rows[i].X, at.Y + _tops[i]));   // it adds its own indent
        }

        // ---- The text as Avalonia asks for it ----

        private sealed class Source : ITextSource
        {
            /// <summary>Everything that decides how a run of text looks, to compare it with another.</summary>
            private sealed record Style(CharacterLook Look, string Decorations, string Behind, BaselineAlignment Baseline);

            private readonly List<(int Start, TextRun Run, object Style)> _runs = [];
            private int _length;
            private bool _cut;   // the paragraph goes on after this

            internal double Widest { get; init; } = double.PositiveInfinity;

            /// <summary>Pictures that belong beside the text are drawn there, and take no room in it.</summary>
            internal bool Floats { get; init; }

            internal static TextRunProperties Properties(CharacterLook look, TextDecorationCollection? decorations, IBrush? background, BaselineAlignment baseline, Typeface? font = null) =>
                new GenericTextRunProperties(font ?? new Typeface(look.Family, look.Style, look.Weight),look.Size, decorations, look.Text, background, baseline);

            internal void Add(NoteNode parent, CharacterLook look, NoteLook note, List<string>? decorations = null, IBrush? background = null)
            {
                foreach (var node in parent.Children)
                {
                    var inside = look.Inside(node);
                    var lines = NoteFormat.DecorationsOf(node) is { Count: > 0 } own ? [.. decorations ?? [], .. own] : decorations;
                    var behind = CharacterLook.Behind(node, note) ?? background;
                    if (node.Kind == NodeKind.Run)
                    {
                        if (node.Text.Length == 0) continue;
                        // What a failed parse leaves is Top, which places every run by the height of its own ink.
                        if (!Enum.TryParse(node["BaselineAlignment"], out BaselineAlignment baseline)) baseline = BaselineAlignment.Baseline;
                        // A 2.0.0 note keeps Ctrl+= as Typography.Variants, which few fonts have letters for. It is
                        // drawn as 2.0.1 stores it: two thirds the size, lowered or raised.
                        if (inside.Variant is { } variant && node["BaselineAlignment"] is null)
                            (inside, baseline) = (inside with { Size = inside.Size * 2 / 3 }, variant == "Subscript" ? BaselineAlignment.Subscript : BaselineAlignment.Superscript);
                        if (baseline is BaselineAlignment.Subscript or BaselineAlignment.Superscript)
                        {
                            AddShifted(node.Text, inside, Decorations(lines), behind, baseline == BaselineAlignment.Subscript);
                            continue;
                        }
                        var (properties, style) = (Properties(inside, Decorations(lines), behind, baseline), new Style(inside, string.Join(",", lines ?? []), behind?.ToString() ?? "", baseline));
                        int other = _last is { } last && last != (inside.Weight, inside.Style) ? StartInAnotherFont(node.Text, properties.Typeface, out var font) : Nothing(out font);
                        _last = (inside.Weight, inside.Style);
                        if (other > 0) Add(new TextCharacters(node.Text[..other], Properties(inside, Decorations(lines), behind, baseline, font)), style);
                        if (other < node.Text.Length) Add(new TextCharacters(node.Text[other..], properties), style);
                    }
                    else if (node.Kind == NodeKind.Hyperlink)
                        Add(node, inside with { Text = note.Link }, note, [.. lines ?? [], "Underline"], behind);
                    else if (NoteInlines.IsSpan(node.Kind)) Add(node, inside, note, lines, behind);
                    else if (node.Kind == NodeKind.LineBreak) Add(new TextCharacters("\n", Properties(inside, null, null, BaselineAlignment.Baseline)), ("line break", inside));
                    // A space with no width, so that the row does not end here and is as high as its text.
                    else if (Floats && parent.Kind == NodeKind.Paragraph && NoteFloat.Is(node)) Add(new TextCharacters("\u200B", Properties(look, null, null, BaselineAlignment.Baseline)), ("beside", look));
                    else Add(new PictureRun(node, Widest, note, Properties(inside, null, null, BaselineAlignment.Baseline)), node);
                }
            }

            private (FontWeight, FontStyle)? _last;

            private static int Nothing(out Typeface font)
            {
                font = default;
                return 0;
            }

            /// <summary>How much of the start of a text has letters its font lacks, and the font that has them.
            /// Avalonia would go on with the one it found for the text before, and with that one's weight, so
            /// that a bold word in a plain line of Hebrew or Japanese was not bold.</summary>
            private static int StartInAnotherFont(string text, Typeface own, out Typeface font)
            {
                if (!FontManager.Current.TryGetGlyphTypeface(own, out var glyphs)) return Nothing(out font);
                // Spaces at the start do not count as letters of its own font there either.
                int spaces = text.Length - text.AsSpan().TrimStart().Length, length = spaces;
                foreach (var letter in text.AsSpan(spaces).EnumerateRunes())
                {
                    if (Rune.IsWhiteSpace(letter) || glyphs.CharacterToGlyphMap.ContainsGlyph(letter.Value)) break;
                    length += letter.Utf16SequenceLength;
                }
                return length > spaces && FontManager.Current.TryMatchCharacter(Rune.GetRuneAt(text, spaces).Value, own.Style, own.Weight, own.Stretch, own.FontFamily, null, out font) ? length : Nothing(out font);
            }

            // Subscript and superscript, one letter at a time so the caret and the selection go between them as between
            // any letters. A letter outside the basic plane is two characters.
            private void AddShifted(string text, CharacterLook look, TextDecorationCollection? decorations, IBrush? behind, bool down)
            {
                var small = Properties(look, decorations, behind, BaselineAlignment.Baseline);
                for (int at = 0; at < text.Length; at += char.IsHighSurrogate(text[at]) && at + 1 < text.Length ? 2 : 1)
                {
                    int length = char.IsHighSurrogate(text[at]) && at + 1 < text.Length ? 2 : 1;
                    Add(new ShiftedRun(text.Substring(at, length), small, down), ("shifted", look, down));
                }
            }

            private void Add(TextRun run, object style)
            {
                _runs.Add((_length, run, style));
                _length += run.Length;
            }

            /// <summary>Cuts the runs where a color begins or ends.</summary>
            internal void Tint(IReadOnlyList<NoteTint> tints)
            {
                var runs = _runs.ToArray();
                _runs.Clear();
                _length = 0;
                int next = 0;
                foreach (var (start, run, style) in runs)
                {
                    if (run is ShiftedRun shifted)
                    {
                        while (next < tints.Count && tints[next].Start + tints[next].Length <= start) next++;
                        bool tinted = next < tints.Count && tints[next].Start <= start;
                        Add(tinted ? shifted.In(tints[next].Brush) : run, tinted ? (style, tints[next].Brush) : style);
                        continue;
                    }
                    if (run is not TextCharacters) { Add(run, style); continue; }
                    for (int at = 0; at < run.Length;)
                    {
                        while (next < tints.Count && tints[next].Start + tints[next].Length <= start + at) next++;
                        bool isIn = next < tints.Count && tints[next].Start <= start + at;
                        int until = next == tints.Count ? run.Length : (isIn ? tints[next].Start + tints[next].Length : tints[next].Start) - start;
                        int end = Math.Min(run.Length, until);
                        var p = run.Properties!;
                        Add(new TextCharacters(run.Text[at..end].ToString(), isIn ? new GenericTextRunProperties(p.Typeface, p.FontRenderingEmSize, p.TextDecorations, tints[next].Brush, p.BackgroundBrush, p.BaselineAlignment) : p),
                            isIn ? (style, tints[next].Brush) : style);
                        at = end;
                    }
                }
            }

            /// <summary>A piece of it that counts from zero. The text is copied, because a row keeps the text
            /// it was wrapped from, and that must not be the whole paragraph as it once was.</summary>
            internal Source Part(int from, int to, bool last)
            {
                var part = new Source { _cut = !last };
                for (int i = RunAt(from); i < _runs.Count && _runs[i].Start < to; i++)
                {
                    var (start, run, style) = _runs[i];
                    int first = Math.Max(from - start, 0), end = Math.Min(to - start, run.Length);
                    part.Add(run is TextCharacters ? new TextCharacters(run.Text.Slice(first, end - first).ToString(), run.Properties!) : run, style);
                }
                return part;
            }

            /// <summary>How much of the start and of the end is the same in another one, text and looks.</summary>
            internal (int Head, int Tail) Same(string text, Source other, string otherText)
            {
                int most = Math.Min(_length, other._length);
                int same = text.AsSpan().CommonPrefixLength(otherText), head = 0;
                for (int i = 0, j = 0; head < same && _runs[i].Style.Equals(other._runs[j].Style);)
                {
                    int a = _runs[i].Start + _runs[i].Run.Length, b = other._runs[j].Start + other._runs[j].Run.Length;
                    head = Math.Min(a, b);
                    if (a == head) i++;
                    if (b == head) j++;
                }
                head = Math.Min(head, same);

                same = 0;
                while (same < most - head && text[_length - 1 - same] == otherText[other._length - 1 - same]) same++;
                int tail = 0;
                for (int i = _runs.Count - 1, j = other._runs.Count - 1; tail < same && _runs[i].Style.Equals(other._runs[j].Style);)
                {
                    int a = _length - _runs[i].Start, b = other._length - other._runs[j].Start;
                    tail = Math.Min(a, b);
                    if (a == tail) i--;
                    if (b == tail) j--;
                }
                return (head, Math.Min(tail, same));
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
                if (index >= _length) return _cut ? null : new TextEndOfParagraph();
                var (start, run, _) = _runs[RunAt(index)];
                return index == start ? run : new TextCharacters(run.Text.Slice(index - start), run.Properties!);
            }

            internal NoteImage? ImageAt(int index) => index < _length ? (_runs[RunAt(index)].Run as PictureRun)?.Image : null;

            private int RunAt(int index)
            {
                int low = 0, high = _runs.Count - 1;
                while (low < high)
                {
                    int middle = (low + high + 1) / 2;
                    if (_runs[middle].Start <= index) low = middle; else high = middle - 1;
                }
                return low;
            }
        }
    }

    /// <summary>Something the app draws in place of a picture, such as a recording's player. Its size never changes.</summary>
    internal interface IDrawnPicture
    {
        Size Size { get; }

        /// <summary>Draws it at its own size from 0, 0.</summary>
        void Draw(DrawingContext context);
    }

    /// <summary>A picture in a note, or a gray box in place of something that cannot be drawn yet.</summary>
    internal sealed class NoteImage
    {
        // A photo takes fifty megabytes unpacked, so no more of it is kept than a sharp screen shows. The size
        // is the one the whole picture has.
        private sealed record Unpacked(Bitmap Bitmap, Size Size, int Pixels);

        private const double Sharp = 3, SharpEnough = 2;   // pixels for each unit it is drawn wide

        private static readonly ConditionalWeakTable<NotePicture, Unpacked> Decoded = [];
        private readonly Bitmap? _bitmap;
        private readonly IDrawnPicture? _drawn;

        internal Size Size { get; }

        /// <summary>How wide it can be without being blown up.</summary>
        internal double Pixels { get; } = double.PositiveInfinity;

        /// <summary>How wide it is in memory.</summary>
        internal int DecodedWidth => _bitmap?.PixelSize.Width ?? 0;

        /// <summary>Where it is drawn while somebody pulls at its corner, counted from its own place. Nothing around it
        /// moves until that is over.</summary>
        internal Rect? Pulled { get; set; }

        /// <param name="widest">The room there is. A wider picture is drawn smaller, and the note keeps its size.</param>
        internal NoteImage(NoteNode holder, double widest, NoteLook note)
        {
            var image = holder.Kind == NodeKind.Image ? holder : holder.Descendants().FirstOrDefault(n => n.Kind == NodeKind.Image);
            if (image != null && (_drawn = note.Drawn?.Invoke(image)) is { Size: var full })
            {
                Size = full * Math.Min(1, Math.Max(1, widest) / full.Width);
                return;
            }
            Unpacked? known = null;
            bool whole = false;
            if (image?.Picture is { } picture && !Decoded.TryGetValue(picture, out known)) whole = (known = Unpack(picture)) != null;
            var own = known?.Size ?? new Size(64, 24);
            double? width = CharacterLook.Number(image?["Width"]), height = CharacterLook.Number(image?["Height"]);
            double ratio = own.Width > 0 ? own.Height / own.Width : 1;
            double w = width ?? (height is { } h && ratio > 0 ? h / ratio : own.Width);
            Size = new(Math.Clamp(w, 1, 8000), Math.Clamp(height ?? w * ratio, 1, 8000));
            if (CharacterLook.Number(image?["MaxWidth"]) is > 0 and var most) widest = Math.Min(widest, most);
            if (Size.Width > widest) Size = new(Math.Max(1, widest), Math.Max(1, Size.Height * widest / Size.Width));
            if (known == null) return;
            if (!whole && known.Bitmap.PixelSize.Width < Math.Min(known.Pixels, Size.Width * SharpEnough) && Unpack(image!.Picture!) is { } again)
                (known, whole) = (again, true);
            if (whole)
            {
                double enough = Math.Ceiling(Size.Width * Sharp);
                if (known.Pixels > enough * 1.25)
                {
                    var small = known.Bitmap.CreateScaledBitmap(new((int)enough, Math.Max(1, (int)Math.Round(known.Bitmap.PixelSize.Height * enough / known.Pixels))));
                    known.Bitmap.Dispose();
                    known = known with { Bitmap = small };
                }
                Decoded.AddOrUpdate(image!.Picture!, known);
            }
            (_bitmap, Pixels) = (known.Bitmap, known.Pixels);
        }

        private static Unpacked? Unpack(NotePicture picture)
        {
            try
            {
                var bitmap = PictureBitmap.Open(picture.Bytes);
                return new(bitmap, bitmap.Size, bitmap.PixelSize.Width);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return null; }
        }

        internal void Draw(DrawingContext context, Rect at, IBrush faint)
        {
            if (Pulled is { } pulled) at = pulled.Translate(at.Position);
            if (_drawn != null)
            {
                double scale = at.Width / _drawn.Size.Width;
                using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y))) _drawn.Draw(context);
            }
            else if (_bitmap != null) context.DrawImage(_bitmap, at);
            else context.DrawRectangle(null, new Pen(faint), at.Deflate(0.5));
        }
    }

    /// <summary>
    /// A subscript or superscript letter, already at its smaller size. Its box sits on the line, so the line keeps its
    /// height, and the letter is drawn lowered or raised by as much of its size as WPF moves it on Windows.
    /// </summary>
    internal sealed class ShiftedRun(string letter, TextRunProperties small, bool down) : DrawableTextRun
    {
        private readonly TextLayout _layout = new(letter, small.Typeface, small.FontRenderingEmSize, small.ForegroundBrush, textDecorations: small.TextDecorations);

        internal ShiftedRun In(IBrush ink) => new(letter, new GenericTextRunProperties(small.Typeface, small.FontRenderingEmSize,
            small.TextDecorations, ink, small.BackgroundBrush, small.BaselineAlignment), down);

        // The box takes in the whole move, so a raised letter on a note's first line isn't cut off by the note's top edge.
        private double Up => down ? 0 : small.FontRenderingEmSize * 0.9;
        private double Moved => down ? small.FontRenderingEmSize * 0.225 : Up - small.FontRenderingEmSize * 0.9;   // a lowered one has the descenders' room

        public override int Length => letter.Length;
        public override TextRunProperties Properties => small;
        public override Size Size => new(_layout.WidthIncludingTrailingWhitespace, _layout.Height + Up);
        public override double Baseline => _layout.Baseline + Up;
        public override void Draw(DrawingContext context, Point origin)
        {
            if (small.BackgroundBrush is { } behind) context.FillRectangle(behind, new Rect(origin + new Point(0, Up), new Size(Size.Width, _layout.Height)));
            _layout.Draw(context, origin + new Point(0, Moved));
        }
    }

    internal sealed class PictureRun(NoteNode node, double widest, NoteLook note, TextRunProperties properties) : DrawableTextRun
    {
        internal NoteImage Image { get; } = new(node, widest, note);

        public override TextRunProperties Properties => properties;
        public override Size Size => Image.Size;
        public override double Baseline => Image.Size.Height;
        public override void Draw(DrawingContext context, Point origin) => Image.Draw(context, new(origin, Size), note.Faint);
    }
}
