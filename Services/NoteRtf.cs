using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>Rich Text files for the Linux app, where WPF is not there to read and write them. This half writes
    /// and NoteRtf.Read.cs reads. NoteRtfTests checks both against WPF.</summary>
    internal static partial class NoteRtf
    {
        private const double TwipsPerPixel = 15;   // 1440 to the inch against 96
        private const int PageWidth = 9360, Indent = 360, CellGap = 108;
        private const string LinkInk = "#FF0066CC";   // a link's color in Windows

        /// <param name="part">For a piece somebody copied: its last line goes on in the text it is pasted into.</param>
        internal static void Write(NoteNode note, Stream file, Func<byte[], byte[]?>? toPng = null, bool part = false)
        {
            byte[] text = Encoding.ASCII.GetBytes(new Writer(toPng).Document(note, part));
            file.Write(text, 0, text.Length);
        }

        private sealed class Writer(Func<byte[], byte[]?>? toPng)
        {
            private const string Par = "\\par\r\n";
            private readonly StringBuilder _text = new();
            private readonly List<string> _fonts = [], _colors = [];
            private readonly List<(NoteNode List, int Level)> _lists = [];

            /// <summary>What a block takes over from the ones around it.</summary>
            /// <param name="Ground">The nearest color somebody put behind the text.</param>
            /// <param name="Paint">The color somebody gave the text around it, never the theme's.</param>
            /// <param name="Tall">The least height of a line in pixels, or 0.</param>
            /// <param name="Left">The indent on the side where lines start, in twips as Right and Width are.</param>
            /// <param name="Lines">The lines drawn around it, such as the bar of a quote.</param>
            /// <param name="Depth">How many tables it is in.</param>
            private readonly record struct Place(TextLook Look, string? Ground, string? Paint, string? Align, bool RightToLeft, double Tall, int Left, int Right, int Width, string Lines, int Depth)
            {
                internal Place In(NoteNode node) => this with
                {
                    Look = Look.In(node),
                    Ground = NoteHtmlFile.Chosen(node["Background"]) ?? Ground,
                    Paint = node["Foreground"] is { } ink ? NoteHtmlFile.Chosen(ink) : Paint,
                    Align = node["TextAlignment"] ?? Align,
                    RightToLeft = node["FlowDirection"] is { } way ? way == "RightToLeft" : RightToLeft,
                    Tall = node["LineHeight"] is { } tall ? TextLook.Number(tall) ?? 0 : Tall,
                };

                /// <summary>The side of the page the lines stand on. In a note, Left is where they start.</summary>
                internal string Side => (Align, RightToLeft) switch
                {
                    ("Center", _) => "\\qc",
                    ("Justify", _) => "\\qj",
                    ("Right", false) or (not "Right", true) => "\\qr",
                    _ => "\\ql",
                };

                /// <summary>What opens a paragraph here.</summary>
                internal string Start => "\\pard" + (Depth == 0 ? "" : "\\intbl\\itap" + Depth);

                internal string EndOfCell => Depth > 1 ? "\\nestcell{\\nonesttables\\par}\r\n" : "\\cell\r\n";
            }

            internal string Document(NoteNode note, bool part)
            {
                Font("Segoe UI");
                var place = new Place(TextLook.Plain, null, null, null, false, 0, 0, 0, PageWidth, "", 0).In(note) with { Paint = null };
                foreach (var block in note.Children)
                {
                    bool goesOn = part && block == note.Children[note.Children.Count - 1] && block.Kind == NodeKind.Paragraph && block["BorderThickness"] == null;
                    Block(block, place, goesOn ? "" : Par);
                }

                var all = new StringBuilder("{\\rtf1\\ansi\\ansicpg1252\\uc1\\deff0{\\fonttbl");
                for (int i = 0; i < _fonts.Count; i++) all.Append("{\\f").Append(i).Append("\\fnil ").Append(Escaped(_fonts[i].Replace(";", ""))).Append(";}");
                all.Append("}{\\colortbl;");
                foreach (string color in _colors)
                {
                    int rgb = int.Parse(color.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    all.Append("\\red").Append(rgb >> 16).Append("\\green").Append(rgb >> 8 & 255).Append("\\blue").Append(rgb & 255).Append(';');
                }
                all.Append('}');
                Lists(all);
                return all.Append("\r\n").Append(_text).Append('}').ToString();
            }

            private static int At(List<string> all, string one)
            {
                int at = all.IndexOf(one);
                if (at >= 0) return at;
                all.Add(one);
                return all.Count - 1;
            }

            private int Font(string name) => At(_fonts, name.Split(',')[0].Trim() is { Length: > 0 } first ? first : "Segoe UI");
            private int Color(string color) => At(_colors, NoteHtmlFile.Rgb(color)) + 1;   // 0 is the reader's own color

            private static int Twips(double pixels) => double.IsNaN(pixels) ? 0 : (int)Math.Round(Math.Max(-2000, Math.Min(2000, pixels)) * TwipsPerPixel);

            private static int Twips(NoteNode node, string property, int side) => Math.Max(0, Twips(TextLook.Side(node[property], side)));

            // ---- Blocks ----

            /// <param name="end">What closes its last line: the end of a paragraph, or of the cell it is in.</param>
            /// <param name="marker">What makes its first line an item of a list.</param>
            /// <param name="level">How deep a list would be here.</param>
            private void Block(NoteNode block, Place around, string end, string marker = "", int level = 0)
            {
                var place = around.In(block);
                switch (block.Kind)
                {
                    case NodeKind.Paragraph when place.Look.Size <= 2 && TextLook.Side(block["BorderThickness"], 3) > 0:
                        var rule = NoteRule.Read(block);
                        Open(block, place with { Lines = Colored(Line("\\brdrb", rule.Pattern, Twips(rule.Thickness), 0, rule.Color), rule.Color) }, marker);
                        _text.Append(end);
                        break;
                    case NodeKind.Paragraph:
                        Open(block, place with { Lines = Lines(block, place) }, marker);
                        foreach (var inline in block.Children) Inline(inline, place, false, false);
                        _text.Append(end);
                        break;
                    case NodeKind.BlockUIContainer:
                        Open(block, place, marker);
                        Picture(block);
                        _text.Append(end);
                        break;
                    case NodeKind.List:
                        List(block, place, end, level);
                        break;
                    case NodeKind.Table:
                        if (marker.Length > 0) Empty(place, Par, marker);
                        Table(block, place);
                        if (end != Par) Empty(place, end);   // a cell ends with a line, never with a table
                        break;
                    case NodeKind.Section:
                        Contents(block.Children, place with { Left = place.Left + Room(block, 0), Right = place.Right + Room(block, 2), Lines = Lines(block, place) }, end, marker);
                        break;
                }
            }

            /// <summary>Everything about a paragraph that stands before its text.</summary>
            private void Open(NoteNode block, Place place, string marker)
            {
                _text.Append(place.Start);
                _text.Append(place.RightToLeft ? "\\rtlpar" : "").Append(place.Side);
                int left = place.Left + Room(block, 0), right = place.Right + Room(block, 2);
                // \li and \ri are the sides of the page, \lin and \rin where a line starts and ends.
                if (place.RightToLeft && left + right > 0) _text.Append($"\\li{right}\\ri{left}\\lin{left}\\rin{right}");
                else
                {
                    if (left > 0) _text.Append("\\li").Append(left);
                    if (right > 0) _text.Append("\\ri").Append(right);
                }
                if (marker.Length > 0) _text.Append("\\fi-").Append(Indent);
                else if (TextLook.Number(block["TextIndent"]) is double first and not 0) _text.Append("\\fi").Append(Twips(first));
                if (Twips(block, "Margin", 1) is > 0 and var above) _text.Append("\\sb").Append(above);
                if (Twips(block, "Margin", 3) is > 0 and var below) _text.Append("\\sa").Append(below);
                if (Twips(place.Tall) is > 0 and var tall) _text.Append("\\sl").Append(tall).Append("\\slmult0");
                _text.Append(place.Lines);
                if (NoteHtmlFile.Chosen(block["Background"]) is { } behind) _text.Append("\\cbpat").Append(Color(behind));
                Letters(place.Look, place.Look.Size);
                _text.Append(marker.Length > 0 ? marker : " ");   // a space behind the marker's group would be text
            }

            /// <summary>How far a block's own margin, line and padding push what is in it from one side.</summary>
            private static int Room(NoteNode block, int side) => Twips(block, "Margin", side) + Twips(block, "BorderThickness", side) + Twips(block, "Padding", side);

            /// <summary>The lines around a block, or else the ones around the blocks it is in.</summary>
            private string Lines(NoteNode block, Place place)
            {
                var (start, stop) = place.RightToLeft ? ("r", "l") : ("l", "r");
                string own = Line("\\brdrt", block, 1, true) + Line("\\brdr" + start, block, 0, true) + Line("\\brdrb", block, 3, true) + Line("\\brdr" + stop, block, 2, true);
                return own.Length > 0 ? Colored(own, NoteTableStyle.LineColor(block)!) : place.Lines;
            }

            private string Colored(string lines, string color) => lines.Contains("\\brdrl") ? lines : NoLine("\\brdrl", color) + lines;

            /// <summary>WPF gives all lines around a paragraph or a cell the color of the left one, so that one is named even where there is none.</summary>
            private string NoLine(string word, string color) => $"{word}\\brdrnone\\brdrcf{Color(color)}";

            /// <summary>The line on one side of a block or a cell, or "" where there is none.</summary>
            private string Line(string word, NoteNode node, int side, bool padded = false)
            {
                int width = Twips(node, "BorderThickness", side);
                if (width == 0 || NoteTableStyle.LineColor(node) is not { } color || color.Length == 9 && color.StartsWith("#00", StringComparison.Ordinal)) return "";
                var pattern = NoteTableStyle.Pattern(node) switch { TableLinePattern.Dotted => RulePattern.Dotted, TableLinePattern.Dashed => RulePattern.Dashed, _ => RulePattern.Solid };
                return Line(word, pattern, width, padded ? Twips(node, "Padding", side) : null, color);
            }

            /// <param name="gap">How far the text is from it, which a cell says for its whole row.</param>
            private string Line(string word, RulePattern pattern, int width, int? gap, string color)
            {
                string kind = pattern switch { RulePattern.Dotted => "\\brdrdot", RulePattern.Dashed => "\\brdrdash", _ => "\\brdrs" };
                return $"{word}{kind}\\brdrw{Math.Min(width, 75)}{(gap is { } room ? "\\brsp" + Math.Min(room, 620) : "")}\\brdrcf{Color(color)}";   // as far as the format goes
            }

            private void Letters(TextLook look, double size, string kind = "") =>
                _text.Append('\\').Append(kind).Append('f').Append(Font(look.Font)).Append('\\').Append(kind).Append("fs").Append((int)Math.Round(Math.Max(1, Math.Min(1000, size)) * 1.5));

            /// <summary>Whether word processors keep a font and size of their own for a letter's script: from Hebrew and Arabic
            /// over India's to Thai, Tibetan and Burmese, and Khmer.</summary>
            private static bool HasItsOwnLook(char c) => c is >= '\u0590' and < '\u10A0' or >= '\u1780' and < '\u1800' or >= '\uFB1D' and < '\uFE00' or >= '\uFE70' and < '\uFEFF';

            private void Empty(Place place, string end, string marker = "")
            {
                Open(NoteNode.Paragraph(), place, marker);
                _text.Append(end);
            }

            /// <summary>Blocks one under the other, where only the last takes the ending it was given.</summary>
            private void Contents(IReadOnlyList<NoteNode> blocks, Place place, string end, string marker = "")
            {
                for (int i = 0; i < blocks.Count; i++) Block(blocks[i], place, i < blocks.Count - 1 ? Par : end, i == 0 ? marker : "");
                if (blocks.Count == 0) Empty(place, end, marker);
            }

            private void List(NoteNode list, Place around, string end, int level)
            {
                _lists.Add((list, level));
                int id = _lists.Count;
                var place = around with { Left = around.Left + 2 * Indent };   // half an inch, where word processors put their own
                for (int i = 0; i < list.Children.Count; i++)
                {
                    var item = list.Children[i];
                    var inItem = place.In(item);
                    string marker = $"\\ls{id}\\ilvl{level}{{\\listtext {Escaped(ListMarker.For(list, i))}\\tab}}";
                    string close = i < list.Children.Count - 1 ? Par : end;
                    if (item.Children.Count == 0) Empty(inItem, close, marker);
                    for (int b = 0; b < item.Children.Count; b++)
                        Block(item.Children[b], inItem, b < item.Children.Count - 1 ? Par : close, b == 0 ? marker : "", Math.Min(level + 1, 8));
                }
            }

            private void Lists(StringBuilder all)
            {
                if (_lists.Count == 0) return;
                all.Append("{\\*\\listtable");
                for (int i = 0; i < _lists.Count; i++)
                {
                    var list = _lists[i].List;
                    int format = list["MarkerStyle"] switch { "Decimal" => 0, "UpperRoman" => 1, "LowerRoman" => 2, "UpperLatin" => 3, "LowerLatin" => 4, "None" => 255, _ => 23 };
                    string words = format switch
                    {
                        255 => "{\\leveltext\\'00;}{\\levelnumbers;}",
                        23 => "{\\leveltext\\'01" + Escaped(ListMarker.For(list, 0)) + ";}{\\levelnumbers;}",
                        _ => "{\\leveltext\\'02\\'0" + _lists[i].Level + ".;}{\\levelnumbers\\'01;}",
                    };
                    int from = int.TryParse(list["StartIndex"], NumberStyles.None, CultureInfo.InvariantCulture, out int start) ? start : 1;
                    all.Append("{\\list\\listtemplateid").Append(i + 1);
                    for (int level = 0; level < 9; level++) all.Append("{\\listlevel\\levelnfc").Append(format).Append("\\leveljc0\\levelstartat").Append(from).Append("\\levelfollow0").Append(words).Append('}');
                    all.Append("\\listid").Append(i + 1).Append('}');
                }
                all.Append("}{\\*\\listoverridetable");
                for (int i = 1; i <= _lists.Count; i++) all.Append("{\\listoverride\\listid").Append(i).Append("\\listoverridecount0\\ls").Append(i).Append('}');
                all.Append('}');
            }

            // ---- Tables ----

            private void Table(NoteNode table, Place place)
            {
                var rows = new List<(NoteNode Row, NoteNode Group, List<(NoteNode Cell, int Column, int Columns, bool Tall, bool Covered)> Cells)>();
                foreach (var group in table.Children)
                {
                    var open = new Dictionary<int, (NoteNode Cell, int Rows, int Columns)>();   // what reaches down from the rows above, by column
                    foreach (var row in group.Children)
                    {
                        var cells = new List<(NoteNode, int, int, bool, bool)>();
                        int column = 0;
                        void Above()
                        {
                            while (open.TryGetValue(column, out var tall))
                            {
                                cells.Add((tall.Cell, column, tall.Columns, false, true));
                                if (tall.Rows > 1) open[column] = tall with { Rows = tall.Rows - 1 }; else open.Remove(column);
                                column += tall.Columns;
                            }
                        }
                        foreach (var cell in row.Children)
                        {
                            Above();
                            int columns = Span(cell, "ColumnSpan"), down = Span(cell, "RowSpan");
                            cells.Add((cell, column, columns, down > 1, false));
                            if (down > 1) open[column] = (cell, down - 1, columns);
                            column += columns;
                        }
                        Above();
                        if (cells.Count > 0) rows.Add((row, group, cells));
                    }
                }
                if (rows.Count == 0) return;
                int all = rows.Max(r => r.Cells.Sum(c => c.Columns));
                int[] edges = Edges(table, place, all);
                foreach (var (row, group, cells) in rows)
                {
                    var inRow = place.In(group).In(row) with { Left = 0, Right = 0, Lines = "", Depth = place.Depth + 1 };
                    bool padded = cells[0].Cell["Padding"] != null;
                    int Gap(int side) => padded ? Twips(cells[0].Cell, "Padding", side) : side is 0 or 2 ? CellGap : 0;
                    var shape = new StringBuilder("\\trowd\\trgaph").Append(Gap(0));
                    if (padded)
                    {
                        for (int side = 0; side < 4; side++) shape.Append("\\trpadd").Append("ltrb"[side]).Append(Gap(side));
                        shape.Append("\\trpaddfl3\\trpaddft3\\trpaddfr3\\trpaddfb3");   // counted in twips
                    }
                    if (place.Left > 0) shape.Append("\\trleft").Append(place.Left);
                    if (place.RightToLeft) shape.Append("\\rtlrow");
                    foreach (var (cell, column, columns, tall, covered) in cells)
                    {
                        // The lines around the table are its own, and the ones in it are the cells'.
                        string Edge(string name, int side, bool outside) =>
                            Line("\\clbrdr" + name, cell, side) is { Length: > 0 } own ? own : outside ? Line("\\clbrdr" + name, table, side) : "";
                        string above = covered ? "" : Edge("t", 1, row == rows[0].Row), start = Edge("l", 0, column == 0);
                        string others = Edge("b", 3, row == rows[rows.Count - 1].Row) + Edge("r", 2, column + columns == all);
                        if (start.Length == 0 && (above + others).Length > 0) start = NoLine("\\clbrdrl", (NoteTableStyle.LineColor(cell) ?? NoteTableStyle.LineColor(table))!);
                        shape.Append(covered ? "\\clvmrg" : tall ? "\\clvmgf" : "").Append(above).Append(start).Append(others);
                        string? behind = new[] { cell, row, group, table }.Select(node => NoteHtmlFile.Chosen(node["Background"])).FirstOrDefault(color => color != null);
                        if (behind != null) shape.Append("\\clcbpat").Append(Color(behind));
                        shape.Append("\\cellx").Append(edges[column + columns]);
                    }
                    if (inRow.Depth == 1) _text.Append(shape).Append("\r\n");
                    foreach (var (cell, column, columns, _, covered) in cells)
                        if (covered) _text.Append(inRow.Start).Append(inRow.EndOfCell);
                        else Contents(cell.Children, inRow.In(cell) with { Width = Math.Max(0, edges[column + columns] - edges[column] - Gap(0) - Gap(2)) }, inRow.EndOfCell);
                    // The shape of a row in a table's cell comes behind it, where programs that know no such table skip it.
                    if (inRow.Depth == 1) _text.Append("\\row\r\n");
                    else _text.Append(inRow.Start).Append("{\\*\\nesttableprops").Append(shape).Append("\\nestrow}{\\nonesttables\\par}\r\n");
                }
            }

            /// <summary>Where the columns start, and where the last one ends. The ones without a width share what is left.</summary>
            private static int[] Edges(NoteNode table, Place place, int columns)
            {
                var widths = NoteTableStyle.Widths(table);
                double?[] given = [.. Enumerable.Range(0, columns).Select(i => i < widths.Length && widths[i] is { } width ? Twips(width) : (double?)null)];
                double share = Math.Max(Twips(NoteTableStyle.MinColumn), (place.Width - place.Left - place.Right - given.Sum(w => w ?? 0)) / Math.Max(1, given.Count(w => w == null)));
                var edges = new int[columns + 1];
                double at = edges[0] = place.Left;
                for (int i = 0; i < columns; i++) edges[i + 1] = (int)Math.Round(at += given[i] ?? share);
                return edges;
            }

            private static int Span(NoteNode cell, string property) =>
                TextLook.Number(cell[property]) is double span and > 1 ? (int)Math.Min(span, 1000) : 1;

            // ---- What is in a line ----

            private void Inline(NoteNode inline, Place around, bool under, bool strike)
            {
                var place = around.In(inline);
                var look = place.Look;
                var decorations = NoteFormat.DecorationsOf(inline);
                under |= decorations.Contains("Underline");
                strike |= decorations.Contains("Strikethrough");
                switch (inline.Kind)
                {
                    case NodeKind.Run:
                        if (inline.Text.Length == 0) break;
                        // 2.0.0 kept Ctrl+= as Typography.Variants; NoteHtmlFile.ShiftTag reads both.
                        string? shift = NoteHtmlFile.ShiftTag(inline);
                        bool raised = shift == "sup", lowered = shift == "sub";
                        // The reader makes raised and lowered letters two thirds of the size by itself, which is how
                        // a note stores them. 2.0.0's kept the whole size.
                        double size = NoteHtmlFile.ShiftTag(inline["BaselineAlignment"]) != null ? look.Size * 1.5 : look.Size;
                        void Look(string kind)
                        {
                            Letters(look, size, kind);
                            if (look.Weight >= 600) _text.Append('\\').Append(kind).Append('b');
                        }
                        // Italic stands in front, where it counts for Latin letters alone: LibreOffice shows boxes for
                        // Arabic when the font's italic has none.
                        _text.Append(look.Italic ? "{\\i" : "{");
                        if (place.RightToLeft || inline.Text.Any(HasItsOwnLook))
                        {
                            _text.Append(place.RightToLeft ? "\\ltrch" : "\\rtlch");
                            Look("a");
                            _text.Append(place.RightToLeft ? "\\rtlch" : "\\ltrch");
                        }
                        Look("");
                        _text.Append(under ? "\\ul" : "").Append(strike ? "\\strike" : "");
                        _text.Append(raised ? "\\super" : "").Append(lowered ? "\\sub" : "");
                        if ((NoteHtmlFile.Ink(inline, look, place.Ground) ?? place.Paint) is { } ink) _text.Append("\\cf").Append(Color(ink));
                        if (NoteHtmlFile.Chosen(inline["Background"]) is { } behind) _text.Append("\\chshdng0\\chcbpat").Append(Color(behind)).Append("\\highlight").Append(Color(behind));
                        _text.Append(' ').Append(Escaped(inline.Text)).Append('}');
                        break;
                    case NodeKind.LineBreak:
                        _text.Append("\\line ");
                        break;
                    case NodeKind.Floater or NodeKind.Figure:
                        foreach (var block in inline.Children)
                            if (block.Kind == NodeKind.Paragraph) { foreach (var child in block.Children) Inline(child, place.In(block), under, strike); _text.Append("\\line "); }
                            else Picture(block);
                        break;
                    case var kind when NoteInlines.IsSpan(kind):
                        string? href = kind == NodeKind.Hyperlink ? LinkPolicy.AllowedHref(Uri.TryCreate(inline["NavigateUri"], UriKind.Absolute, out var uri) ? uri : null) : null;
                        // A quote or a backslash in the address is doubled for the field before the file doubles it again.
                        if (href != null) _text.Append("{\\field{\\*\\fldinst HYPERLINK \"").Append(Escaped(href.Replace("\\", "\\\\").Replace("\"", "\\\""))).Append("\"}{\\fldrslt ");
                        if (href != null) place = place with { Paint = LinkInk };   // the link's own color is the theme's
                        foreach (var child in inline.Children) Inline(child, place, under || href != null, strike);
                        if (href != null) _text.Append("}}");
                        break;
                    default:
                        Picture(inline);
                        break;
                }
            }

            private void Picture(NoteNode holder)
            {
                if (TextLook.PictureIn(holder) is not { Picture: { } file } picture) return;
                byte[]? bytes = file.Bytes;
                string type = TypeOf(bytes);
                if (type.Length == 0) { bytes = toPng?.Invoke(bytes); type = "pngblip"; }
                if (bytes == null) return;
                _text.Append("{\\pict\\").Append(type);
                if (SizeOf(picture, bytes) is var (width, height)) _text.Append("\\picwgoal").Append(Twips(width)).Append("\\pichgoal").Append(Twips(height));
                _text.Append("\r\n");
                for (int i = 0; i < bytes.Length; i++)
                {
                    _text.Append(Hex[bytes[i] >> 4]).Append(Hex[bytes[i] & 15]);
                    if (i % 64 == 63) _text.Append("\r\n");
                }
                _text.Append('}');
            }

            /// <summary>The size a picture shows at, worked out as the note does it (NoteImage in the surface). WPF shows
            /// nothing for a picture without both sides. Null when neither the note nor the file says enough.</summary>
            private static (double Width, double Height)? SizeOf(NoteNode picture, byte[] file)
            {
                static double? Given(string? value) => TextLook.Number(value) is double number and > 0 ? number : null;
                var (across, down) = PictureSize.Of(file);
                double? width = Given(picture["Width"]), height = Given(picture["Height"]);
                if (across == 0 && (width == null || height == null)) return null;
                double ratio = across == 0 ? 1 : (double)down / across;
                double wide = width ?? height / ratio ?? across, high = height ?? wide * ratio;
                double fit = Math.Min(Math.Min(1, (Given(picture["MaxWidth"]) ?? wide) / wide), 2000 / Math.Max(wide, high));
                return (wide * fit, high * fit);
            }

            private const string Hex = "0123456789abcdef";

            private static string Escaped(string text)
            {
                var all = new StringBuilder(text.Length);
                foreach (char c in text)
                    if (c is '\\' or '{' or '}') all.Append('\\').Append(c);
                    // Signs that nobody sees go by their names. LibreOffice loses all the emoji around a joining one that is a number.
                    else if (c switch { '\t' => "tab", '\n' => "line", '\u200C' => "zwnj", '\u200D' => "zwj", '\u200E' => "ltrmark", '\u200F' => "rtlmark", _ => null } is { } name) all.Append('\\').Append(name).Append(' ');
                    else if (c is >= ' ' and < (char)127) all.Append(c);
                    else if (c > 127) all.Append("\\u").Append((short)c).Append('?');
                return all.ToString();
            }
        }

        /// <summary>The word for a picture's file type, or "" for one that Rich Text cannot hold.</summary>
        private static string TypeOf(byte[] file) =>
            file.Length > 8 && file[0] == 0x89 && file[1] == 'P' && file[2] == 'N' && file[3] == 'G' ? "pngblip"
            : file.Length > 3 && file[0] == 0xFF && file[1] == 0xD8 && file[2] == 0xFF ? "jpegblip" : "";
    }
}
