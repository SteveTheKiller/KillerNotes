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
        private const int PageWidth = 9360, Indent = 360;

        internal static void Write(NoteNode note, Stream file, Func<byte[], byte[]?>? toPng = null)
        {
            byte[] text = Encoding.ASCII.GetBytes(new Writer(toPng).Document(note));
            file.Write(text, 0, text.Length);
        }

        private sealed class Writer(Func<byte[], byte[]?>? toPng)
        {
            private readonly StringBuilder _text = new();
            private readonly List<string> _fonts = [], _colors = [];
            private readonly List<(NoteNode List, int Level)> _lists = [];

            internal string Document(NoteNode note)
            {
                Font("Segoe UI");
                var look = TextLook.Plain.In(note);
                foreach (var block in note.Children) Block(block, look, null, 0, "\\pard", "\\par\r\n");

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

            private static int Twips(double pixels) => (int)Math.Round(Math.Max(-2000, Math.Min(2000, pixels)) * TwipsPerPixel);

            // ---- Blocks ----

            /// <param name="start">What opens a paragraph: \pard, with \intbl behind it in a table.</param>
            /// <param name="end">What closes one. The last in a cell is closed by the cell.</param>
            private void Block(NoteNode block, TextLook around, string? ground, int indent, string start, string end, string marker = "")
            {
                var look = around.In(block);
                ground = NoteHtmlFile.Chosen(block["Background"]) ?? ground;
                switch (block.Kind)
                {
                    case NodeKind.Paragraph when look.Size <= 2 && TextLook.Side(block["BorderThickness"], 3) > 0:
                        var rule = NoteRule.Read(block);
                        string line = rule.Pattern switch { RulePattern.Dotted => "\\brdrdot", RulePattern.Dashed => "\\brdrdash", _ => "\\brdrs" };
                        _text.Append(start).Append("\\brdrb").Append(line).Append("\\brdrw").Append(Twips(rule.Thickness)).Append("\\brdrcf").Append(Color(rule.Color)).Append("\\fs4 ").Append(end);
                        break;
                    case NodeKind.Paragraph:
                        _text.Append(start);
                        if (block["FlowDirection"] == "RightToLeft") _text.Append("\\rtlpar");
                        _text.Append(block["TextAlignment"] switch { "Center" => "\\qc", "Right" => "\\qr", "Justify" => "\\qj", _ => "" });
                        int left = indent + Twips(TextLook.Side(block["Margin"], 0));
                        if (left > 0) _text.Append("\\li").Append(left);
                        if (marker.Length > 0) _text.Append("\\fi-").Append(Indent);
                        else if (TextLook.Number(block["TextIndent"]) is double first and not 0) _text.Append("\\fi").Append(Twips(first));
                        if (NoteHtmlFile.Chosen(block["Background"]) is { } behind) _text.Append("\\cbpat").Append(Color(behind));
                        _text.Append(marker.Length > 0 ? marker : " ");   // a space behind the marker's group would be text
                        foreach (var inline in block.Children) Inline(inline, look, ground, false, false);
                        _text.Append(end);
                        break;
                    case NodeKind.List:
                        List(block, look, ground, indent, start, end, 0);
                        break;
                    case NodeKind.Table when start == "\\pard":
                        Table(block, look, ground);
                        break;
                    case NodeKind.Table:   // in a cell, where its rows are lines
                        foreach (var row in block.Children.SelectMany(g => g.Children)) Contents(row.Children.SelectMany(c => c.Children), look, ground, indent, start, end);
                        break;
                    case NodeKind.Section:
                        bool quote = TextLook.Side(block["BorderThickness"], 0) > 0;
                        Contents(block.Children, look, ground, indent + (quote ? Indent : 0), start, end, marker);
                        break;
                    case NodeKind.BlockUIContainer:
                        _text.Append(start).Append(indent > 0 ? "\\li" + indent : "").Append(' ');
                        Picture(block);
                        _text.Append(end);
                        break;
                }
            }

            /// <summary>Blocks one under the other, where only the last takes the ending it was given.</summary>
            private void Contents(IEnumerable<NoteNode> blocks, TextLook look, string? ground, int indent, string start, string end, string marker = "")
            {
                var all = blocks.ToList();
                for (int i = 0; i < all.Count; i++) Block(all[i], look, ground, indent, start, i < all.Count - 1 ? "\\par\r\n" : end, i == 0 ? marker : "");
                if (all.Count == 0) _text.Append(start).Append(' ').Append(end);
            }

            private void List(NoteNode list, TextLook look, string? ground, int indent, string start, string end, int level)
            {
                _lists.Add((list, level));
                int id = _lists.Count;
                for (int i = 0; i < list.Children.Count; i++)
                {
                    var item = list.Children[i];
                    var itemLook = look.In(item);
                    bool lastItem = i == list.Children.Count - 1;
                    for (int b = 0; b < Math.Max(1, item.Children.Count); b++)
                    {
                        var block = b < item.Children.Count ? item.Children[b] : NoteNode.Paragraph();
                        string close = lastItem && b >= item.Children.Count - 1 ? end : "\\par\r\n";
                        string marker = b > 0 ? "" : $"\\ls{id}\\ilvl{level}{{\\listtext {Escaped(ListMarker.For(list, i))}\\tab}}";
                        if (block.Kind == NodeKind.List) List(block, itemLook, ground, indent + Indent, start, close, Math.Min(level + 1, 8));
                        else if (block.Kind == NodeKind.Table) Contents(block.Children.SelectMany(g => g.Children).SelectMany(r => r.Children).SelectMany(c => c.Children), itemLook, ground, indent + Indent, start, close);
                        else Block(block, itemLook, ground, indent + Indent, start, close, marker);
                    }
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

            private void Table(NoteNode table, TextLook around, string? ground)
            {
                var open = new Dictionary<int, (int Rows, int Columns)>();   // what reaches down from the rows above, by column
                var rows = new List<(NoteNode Row, NoteNode Group, List<(NoteNode? Cell, int Column, int Columns, bool First)> Cells)>();
                foreach (var group in table.Children)
                    foreach (var row in group.Children)
                    {
                        var cells = new List<(NoteNode?, int, int, bool)>();
                        int column = 0;
                        void Above()
                        {
                            while (open.TryGetValue(column, out var tall))
                            {
                                cells.Add((null, column, tall.Columns, false));
                                if (tall.Rows > 1) open[column] = (tall.Rows - 1, tall.Columns); else open.Remove(column);
                                column += tall.Columns;
                            }
                        }
                        foreach (var cell in row.Children)
                        {
                            Above();
                            int columns = Span(cell, "ColumnSpan"), down = Span(cell, "RowSpan");
                            cells.Add((cell, column, columns, down > 1));
                            if (down > 1) open[column] = (down - 1, columns);
                            column += columns;
                        }
                        Above();
                        rows.Add((row, group, cells));
                    }
                int all = Math.Max(1, rows.Select(r => r.Cells.Sum(c => c.Columns)).DefaultIfEmpty(1).Max());
                foreach (var (row, group, cells) in rows)
                {
                    if (cells.Count == 0) continue;
                    _text.Append("\\trowd\\trgaph108");
                    foreach (var (cell, column, columns, first) in cells)
                    {
                        _text.Append(cell == null ? "\\clvmrg" : first ? "\\clvmgf" : "");
                        foreach (string side in new[] { "t", "l", "b", "r" }) _text.Append("\\clbrdr").Append(side).Append("\\brdrs\\brdrw15");
                        string? behind = NoteHtmlFile.Chosen(cell?["Background"]) ?? NoteHtmlFile.Chosen(row["Background"]);
                        if (behind != null) _text.Append("\\clcbpat").Append(Color(behind));
                        _text.Append("\\cellx").Append((long)PageWidth * (column + columns) / all);
                    }
                    _text.Append("\r\n");
                    var look = around.In(group).In(row);
                    foreach (var (cell, _, _, _) in cells)
                        if (cell == null) _text.Append("\\pard\\intbl\\cell\r\n");
                        else Contents(cell.Children, look.In(cell), NoteHtmlFile.Chosen(cell["Background"]) ?? NoteHtmlFile.Chosen(row["Background"]) ?? ground, 0, "\\pard\\intbl", "\\cell\r\n");
                    _text.Append("\\row\r\n");
                }
            }

            private static int Span(NoteNode cell, string property) =>
                TextLook.Number(cell[property]) is double span and > 1 ? (int)Math.Min(span, 1000) : 1;

            // ---- What is in a line ----

            private void Inline(NoteNode inline, TextLook around, string? ground, bool under, bool strike)
            {
                var look = around.In(inline);
                ground = NoteHtmlFile.Chosen(inline["Background"]) ?? ground;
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
                        _text.Append("{\\f").Append(Font(look.Font)).Append("\\fs").Append((int)Math.Round(Math.Max(1, Math.Min(1000, size)) * 1.5));
                        _text.Append(look.Weight >= 600 ? "\\b" : "").Append(look.Italic ? "\\i" : "").Append(under ? "\\ul" : "").Append(strike ? "\\strike" : "");
                        _text.Append(raised ? "\\super" : "").Append(lowered ? "\\sub" : "");
                        if (NoteHtmlFile.Ink(inline, look, ground) is { } ink) _text.Append("\\cf").Append(Color(ink));
                        if (NoteHtmlFile.Chosen(inline["Background"]) is { } behind) _text.Append("\\chshdng0\\chcbpat").Append(Color(behind)).Append("\\highlight").Append(Color(behind));
                        _text.Append(' ').Append(Escaped(inline.Text)).Append('}');
                        break;
                    case NodeKind.LineBreak:
                        _text.Append("\\line ");
                        break;
                    case NodeKind.Floater or NodeKind.Figure:
                        foreach (var block in inline.Children)
                            if (block.Kind == NodeKind.Paragraph) { foreach (var child in block.Children) Inline(child, look.In(block), ground, under, strike); _text.Append("\\line "); }
                            else Picture(block);
                        break;
                    case var kind when NoteInlines.IsSpan(kind):
                        string? href = kind == NodeKind.Hyperlink ? LinkPolicy.AllowedHref(Uri.TryCreate(inline["NavigateUri"], UriKind.Absolute, out var uri) ? uri : null) : null;
                        // A quote or a backslash in the address is doubled for the field before the file doubles it again.
                        if (href != null) _text.Append("{\\field{\\*\\fldinst HYPERLINK \"").Append(Escaped(href.Replace("\\", "\\\\").Replace("\"", "\\\""))).Append("\"}{\\fldrslt ");
                        foreach (var child in inline.Children) Inline(child, look, ground, under || href != null, strike);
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
                if (TextLook.Number(picture["Width"]) is double width and > 0) _text.Append("\\picwgoal").Append(Twips(width));
                if (TextLook.Number(picture["Height"]) is double height and > 0) _text.Append("\\pichgoal").Append(Twips(height));
                _text.Append("\r\n");
                for (int i = 0; i < bytes.Length; i++)
                {
                    _text.Append(Hex[bytes[i] >> 4]).Append(Hex[bytes[i] & 15]);
                    if (i % 64 == 63) _text.Append("\r\n");
                }
                _text.Append('}');
            }

            private const string Hex = "0123456789abcdef";

            private static string Escaped(string text)
            {
                var all = new StringBuilder(text.Length);
                foreach (char c in text)
                    if (c is '\\' or '{' or '}') all.Append('\\').Append(c);
                    else if (c == '\t') all.Append("\\tab ");
                    else if (c == '\n') all.Append("\\line ");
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
