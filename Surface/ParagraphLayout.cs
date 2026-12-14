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
        Color? Ink = null, Color? Ground = null)
    {
        internal CharacterLook Inside(NoteNode node)
        {
            if (node.Attributes.Count == 0 && node.Kind is not (NodeKind.Bold or NodeKind.Italic)) return this;
            var look = this;
            if (NoteFormat.Own(node, "FontFamily") is { Length: > 0 } family)
                look = look with { Family = string.Equals(family, Note.StoredFamily, StringComparison.OrdinalIgnoreCase) ? Note.Family : new FontFamily(Available(family)) };
            if (Number(node["FontSize"]) is > 0 and < 1000 and var size) look = look with { Size = size * Note.Size / Note.StoredSize };
            if (NoteFormat.Own(node, "FontWeight") is { } weight) look = look with { Weight = Enum.TryParse(weight, out FontWeight w) ? w : FontWeight.Normal };
            if (NoteFormat.Own(node, "FontStyle") is { } style) look = look with { Style = Enum.TryParse(style, out FontStyle s) ? s : FontStyle.Normal };
            if (Parse(node["Foreground"]) is { } text)
                look = IsOfATheme(text) ? look with { Text = Note.Text, Ink = text } : look with { Text = new SolidColorBrush(text).ToImmutable(), Ink = null };
            if (Parse(node["Background"]) is { } ground && !IsOfATheme(ground)) look = look with { Ground = ground };
            // The highlighter puts black on yellow, and that black has to stay.
            if (look is { Ink: { } ink, Ground: { } behind } && Luminance(behind) >= 0.5 && Luminance(ink) < 0.5)
                look = look with { Text = new SolidColorBrush(ink).ToImmutable() };
            if (node["FlowDirection"] is { } direction)
                look = look with { Direction = direction == "RightToLeft" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            return look;
        }

        internal static double? Number(string? value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : null;

        internal static IBrush? Brush(string? value) => Parse(value) is { } color ? new SolidColorBrush(color).ToImmutable() : null;

        /// <summary>The color behind something, unless it is only the background of the theme it was saved in.</summary>
        internal static IBrush? Behind(NoteNode node) => Parse(node["Background"]) is { } color && !IsOfATheme(color) ? new SolidColorBrush(color).ToImmutable() : null;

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
        }

        private const int Long = 4000, Part = 2000, Margin = 32;

        private List<Row> _rows;
        private double[] _tops;            // where each row starts, and where the last one ends
        private int _early;                // the first row that ends early, or the number of rows
        private readonly string _text;     // as the engine counts it
        private readonly Source _source;
        private readonly bool _inParts;
        private readonly TextParagraphProperties _properties;
        private readonly (double Width, NoteLook Note, CharacterLook Look, TextAlignment Alignment) _setting;

        internal int Length => _text.Length;
        internal double Height => Math.Ceiling(_tops[^1]);   // whole pixels, so that lines stand evenly
        internal double Baseline => _rows[0].Line.Baseline;

        /// <summary>The rows above this height are right. Infinity once all of them are.</summary>
        internal double Ready => _early < _rows.Count ? _tops[_early] : double.PositiveInfinity;

        /// <param name="was">The layout before an edit, if there was one. It only saves work.</param>
        /// <param name="enough">How far down the rows after an edit have to be right.</param>
        internal ParagraphLayout(NoteNode paragraph, CharacterLook around, NoteLook note, double width, ParagraphLayout? was = null, double enough = double.PositiveInfinity)
        {
            _text = NoteInlines.Text(paragraph);
            var look = around.Inside(paragraph);
            look = look with { Direction = Reading(paragraph, _text, look) };
            width = Math.Max(20, width);
            var source = _source = new Source { Widest = width };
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
            _properties = new GenericTextParagraphProperties(look.Direction, alignment, true, false,
                Source.Properties(empty, null, null, BaselineAlignment.Baseline), TextWrapping.Wrap, double.NaN, 0, 0);
            _setting = (width, note, look, alignment);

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
            (_text, _source, _inParts, _properties, _setting) = (was._text, was._source, was._inParts, was._properties, was._setting);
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
            for (int i = 0; i < rows.Count; i++) _tops[i + 1] = _tops[i] + rows[i].Line.Height;
            _early = rows.FindIndex(row => row.Early) is >= 0 and var early ? early : rows.Count;
        }

        // ---- Wrapping ----

        /// <summary>The way a list or a table reads, which is the way of its first line.</summary>
        internal static FlowDirection Reading(NoteNode holder, CharacterLook look) =>
            holder.Descendants().FirstOrDefault(n => n.Kind == NodeKind.Paragraph) is { } first
                ? Reading(first, NoteInlines.Text(first), look.Inside(first)) : look.Direction;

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
                while (at < to && TextFormatter.Current.FormatLine(part, at - from, _setting.Width, _properties, line?.TextLineBreak) is { } wrapped)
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
                rows.Add(new(new TextLayout(new Source(), _properties, maxWidth: _setting.Width).TextLines[0], Length));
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
                line = TextFormatter.Current.FormatLine(part, at - from, _setting.Width, _properties, line?.TextLineBreak);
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
            return new(row.Line.GetDistanceFromCharacterHit(new(offset - row.Base)), _tops[at], 1, row.Line.Height);
        }

        /// <summary>The offset nearest to a point, never inside a character made of several parts.</summary>
        internal int Offset(Point point)
        {
            int at = 0;
            while (at < _rows.Count - 1 && point.Y >= _tops[at + 1]) at++;
            var (row, line) = (_rows[at], _rows[at].Line);
            var hit = line.GetCharacterHitFromDistance(point.X);
            int offset = row.Base + hit.FirstCharacterIndex + hit.TrailingLength;
            // Past the end of a row that is not the last one, the place meant is before whatever ended it.
            int end = row.End;
            if (end < Length || line.NewLineLength > 0)
                if (offset >= end && end > row.Start && (line.NewLineLength > 0 || char.IsWhiteSpace(_text[end - 1]))) offset = end - 1;
            offset = Math.Clamp(offset, 0, Length);
            return offset == 0 ? 0 : TextSteps.Next(_text, TextSteps.Previous(_text, offset));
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
                    var rect = bounds.Rectangle.WithY(_tops[i]);
                    // One piece where they touch, so that a see-through color shows no seam.
                    if (last is { } before && Math.Abs(before.Right - rect.X) < 0.01) { last = before.WithWidth(before.Width + rect.Width); continue; }
                    if (last != null) yield return last.Value;
                    last = rect;
                }
                if (last != null) yield return last.Value;
            }
        }

        /// <summary>Draws the rows that show between two heights.</summary>
        internal void Draw(DrawingContext context, Point at, double from, double to)
        {
            for (int i = 0; i < _rows.Count && at.Y + _tops[i] <= to; i++)
                if (at.Y + _tops[i + 1] >= from) _rows[i].Line.Draw(context, new(at.X, at.Y + _tops[i]));   // it adds its own indent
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

            internal static TextRunProperties Properties(CharacterLook look, TextDecorationCollection? decorations, IBrush? background, BaselineAlignment baseline, Typeface? font = null) =>
                new GenericTextRunProperties(font ?? new Typeface(look.Family, look.Style, look.Weight),look.Size, decorations, look.Text, background, baseline);

            internal void Add(NoteNode parent, CharacterLook look, NoteLook note, List<string>? decorations = null, IBrush? background = null)
            {
                foreach (var node in parent.Children)
                {
                    var inside = look.Inside(node);
                    var lines = NoteFormat.DecorationsOf(node) is { Count: > 0 } own ? [.. decorations ?? [], .. own] : decorations;
                    var behind = CharacterLook.Behind(node) ?? background;
                    if (node.Kind == NodeKind.Run)
                    {
                        if (node.Text.Length == 0) continue;
                        // What a failed parse leaves is Top, which places every run by the height of its own ink.
                        if (!Enum.TryParse(node["BaselineAlignment"], out BaselineAlignment baseline)) baseline = BaselineAlignment.Baseline;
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

            private void Add(TextRun run, object style)
            {
                _runs.Add((_length, run, style));
                _length += run.Length;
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

    /// <summary>A picture in a note, or a gray box in place of something that cannot be drawn yet.</summary>
    internal sealed class NoteImage
    {
        private static readonly ConditionalWeakTable<NotePicture, Bitmap> Decoded = [];
        private readonly Bitmap? _bitmap;

        internal Size Size { get; }

        /// <param name="widest">The room there is. A wider picture is drawn smaller, and the note keeps its size.</param>
        internal NoteImage(NoteNode holder, double widest)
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
            if (CharacterLook.Number(image?["MaxWidth"]) is > 0 and var most) widest = Math.Min(widest, most);
            if (Size.Width > widest) Size = new(Math.Max(1, widest), Math.Max(1, Size.Height * widest / Size.Width));
        }

        internal void Draw(DrawingContext context, Rect at, IBrush faint)
        {
            if (_bitmap != null) context.DrawImage(_bitmap, at);
            else context.DrawRectangle(null, new Pen(faint), at.Deflate(0.5));
        }
    }

    internal sealed class PictureRun(NoteNode node, double widest, NoteLook note, TextRunProperties properties) : DrawableTextRun
    {
        private readonly NoteImage _image = new(node, widest);

        public override TextRunProperties Properties => properties;
        public override Size Size => _image.Size;
        public override double Baseline => _image.Size.Height;
        public override void Draw(DrawingContext context, Point origin) => _image.Draw(context, new(origin, Size), note.Faint);
    }
}
