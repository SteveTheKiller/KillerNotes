using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>A stored rich note as a Markdown file with its pictures and recordings beside it. The text is what
    /// MarkdownWriter makes of the same note in WPF (NoteFileTests holds the two to each other), and that file says
    /// why each thing is written the way it is. A picture goes out as the file it was stored as.</summary>
    internal sealed class NoteMarkdownFile
    {
        private const string End = "\r\n";

        private readonly StringBuilder _text = new();
        private readonly string _folderName;
        private readonly string? _folder;
        private readonly Func<string, Attachment?>? _attachments;
        private readonly MarkdownAssets? _assets;
        private int _pictures, _recordings, _lost;

        private NoteMarkdownFile(string path, Func<string, Attachment?>? attachments, MarkdownAssets? assets)
        {
            _folderName = Path.GetFileNameWithoutExtension(path) + ".assets";
            _folder = Path.GetDirectoryName(path) is { Length: > 0 } folder ? Path.Combine(folder, _folderName) : null;
            (_attachments, _assets) = (attachments, assets);
        }

        /// <summary>The text for a file at <paramref name="path"/>, and how many pictures and recordings could not be
        /// written. The others are in its folder by then, through <paramref name="assets"/> when it is given.</summary>
        internal static (string Markdown, int Lost) Of(NoteNode note, string path, Func<string, Attachment?>? attachments, MarkdownAssets? assets = null)
        {
            var file = new NoteMarkdownFile(path, attachments, assets);
            foreach (var block in note.Children) file.Block(block, TextLook.Plain);
            return (file._text.ToString().TrimEnd() + End, file._lost);
        }

        // ---- Blocks ----

        private void Block(NoteNode block, TextLook around)
        {
            var look = around.In(block);
            switch (block.Kind)
            {
                case NodeKind.Paragraph when look.Size <= 2 && TextLook.Side(block["BorderThickness"], 3) > 0:
                    _text.Append("---" + End + End);
                    break;
                case NodeKind.Paragraph:
                    Paragraph(block, look);
                    break;
                case NodeKind.List:
                    List(block, look, 0);
                    _text.Append(End);
                    break;
                case NodeKind.Table:
                    Table(block);
                    break;
                case NodeKind.Section when TextLook.Side(block["BorderThickness"], 0) > 0:   // a quote
                    int start = _text.Length;
                    foreach (var child in block.Children) Block(child, look);
                    string inner = _text.ToString(start, _text.Length - start).TrimEnd();
                    _text.Length = start;
                    foreach (string line in inner.Split([End], StringSplitOptions.None)) _text.Append(line.Length == 0 ? ">" : "> " + line).Append(End);
                    _text.Append(End);
                    break;
                case NodeKind.Section:
                    foreach (var child in block.Children) Block(child, look);
                    break;
                case NodeKind.BlockUIContainer when TextLook.PictureIn(block) is { } picture:
                    if (Embedded(picture) is { } embedded) _text.Append(embedded).Append(End + End);
                    break;
            }
        }

        private void Paragraph(NoteNode paragraph, TextLook look)
        {
            string? font = paragraph["FontFamily"];
            if (paragraph.Children.Any(n => n.Kind == NodeKind.Run) &&
                paragraph.Children.All(n => n.Kind == NodeKind.LineBreak || n.Kind == NodeKind.Run && TextLook.IsCode(n["FontFamily"] ?? font)))
            {
                string code = string.Concat(paragraph.Children.Select(n => n.Kind == NodeKind.Run ? n.Text : End)), fence = Fence(code);
                _text.Append(fence).Append(End).Append(code).Append(End).Append(fence).Append(End + End);
                return;
            }
            if (NoteMarkdown.HeadingLevel(paragraph, look) is int level and > 0)
            {
                _text.Append('#', level).Append(' ').Append(NoteMarkdown.Words(paragraph.Children).Trim()).Append(End + End);
                return;
            }
            int start = _text.Length;
            foreach (var inline in paragraph.Children) Inline(inline, look, font, false, false);
            string line = _text.ToString(start, _text.Length - start);
            if (Checklist.Of(line, false) != Checklist.State.None)
            {
                _text.Length = start;
                _text.Append(Checklist.ToMarkdownLine(line));
            }
            _text.Append(End + End);
        }

        // Longer than any run of backticks in the code, so the code cannot end it.
        private static string Fence(string code)
        {
            int longest = 0, run = 0;
            foreach (char c in code) longest = Math.Max(longest, run = c == '`' ? run + 1 : 0);
            return new string('`', Math.Max(3, longest + 1));
        }

        private void List(NoteNode list, TextLook look, int indent)
        {
            bool ordered = list["MarkerStyle"] == "Decimal";
            int number = int.TryParse(list["StartIndex"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int from) ? Math.Max(1, from) : 1;
            foreach (var item in list.Children)
            {
                string marker = ordered ? number++.ToString(CultureInfo.InvariantCulture) + ". " : "- ";
                int inner = indent + marker.Length;   // what is in the item stands under its text
                _text.Append(' ', indent).Append(marker);
                bool first = true;
                var itemLook = look.In(item);
                foreach (var block in item.Children)
                {
                    if (block.Kind == NodeKind.Paragraph)
                    {
                        if (!first) _text.Append(End).Append(' ', inner);
                        foreach (var inline in block.Children) Inline(inline, itemLook.In(block), block["FontFamily"], false, false);
                        _text.Append(End);
                    }
                    else if (block.Kind == NodeKind.List) List(block, itemLook.In(block), inner);
                    else
                    {
                        _text.Append(End);
                        Block(block, itemLook);
                    }
                    first = false;
                }
            }
        }

        // ---- Tables ----

        private void Table(NoteNode table)
        {
            var rows = table.Children.SelectMany(group => group.Children).ToList();
            if (rows.SelectMany(row => row.Children).Any(cell => Spans(cell, "ColumnSpan") || Spans(cell, "RowSpan")))
            {
                // Markdown has no merged cells, so each cell is a line.
                foreach (var row in rows)
                {
                    foreach (var cell in row.Children) _text.Append(Cell(cell)).Append(End);
                    _text.Append(End);
                }
                return;
            }
            if (rows.Count == 0) return;
            var cells = rows.Select(row => row.Children.Select(Cell).ToArray()).ToList();
            int columns = cells.Max(row => row.Length);
            for (int r = 0; r < cells.Count; r++)
            {
                _text.Append('|');
                for (int c = 0; c < columns; c++) _text.Append(' ').Append(c < cells[r].Length ? cells[r][c].Replace("|", "\\|") : "").Append(" |");
                _text.Append(End);
                if (r > 0) continue;
                _text.Append('|');
                for (int c = 0; c < columns; c++) _text.Append(" --- |");
                _text.Append(End);
            }
            _text.Append(End);
        }

        private static bool Spans(NoteNode cell, string property) => TextLook.Number(cell[property]) > 1;

        private string Cell(NoteNode cell)
        {
            var text = new StringBuilder();
            CellBlocks(text, cell);
            return text.ToString().Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private void CellBlocks(StringBuilder text, NoteNode parent)
        {
            void Separate() { if (text.Length > 0 && text[text.Length - 1] != ' ') text.Append(' '); }
            foreach (var block in parent.Children)
                if (block.Kind == NodeKind.Paragraph)
                {
                    Separate();
                    foreach (var inline in block.Children) CellInline(text, inline);
                }
                else if (block.Kind == NodeKind.BlockUIContainer)
                {
                    if (TextLook.PictureIn(block) is not { } picture) continue;
                    Separate();
                    text.Append(Embedded(picture));
                }
                else CellBlocks(text, block);   // a section, or a list or table with its items and rows
        }

        private void CellInline(StringBuilder text, NoteNode inline)
        {
            if (inline.Kind == NodeKind.Run) text.Append(inline.Text);
            else if (inline.Kind == NodeKind.LineBreak) text.Append(' ');
            else if (NoteInlines.IsSpan(inline.Kind)) foreach (var child in inline.Children) CellInline(text, child);
            else if (inline.Kind is NodeKind.Floater or NodeKind.Figure) CellBlocks(text, inline);
            else if (TextLook.PictureIn(inline) is { } picture) text.Append(Embedded(picture));
        }

        // ---- What is in a line ----

        /// <param name="font">What the line or a span in it sets. The note's own font makes no text code.</param>
        private void Inline(NoteNode inline, TextLook around, string? font, bool under, bool strike)
        {
            var look = around.In(inline);
            font = inline["FontFamily"] ?? font;
            if (inline.Kind != NodeKind.Hyperlink)   // a link is always underlined
            {
                var decorations = NoteFormat.DecorationsOf(inline);
                under |= decorations.Contains("Underline");
                strike |= decorations.Contains("Strikethrough");
            }
            switch (inline.Kind)
            {
                case NodeKind.Run:
                    Run(inline.Text, look, TextLook.IsCode(font), under, strike, NoteHtmlFile.ShiftTag(inline));
                    break;
                case NodeKind.LineBreak:
                    _text.Append("  " + End);
                    break;
                case NodeKind.Floater or NodeKind.Figure:
                    foreach (var block in inline.Children)
                    {
                        _text.Append(End + End);
                        Block(block, look);
                    }
                    break;
                case NodeKind.Hyperlink when NoteMarkdown.Href(inline) is { } href:
                    _text.Append('[');
                    foreach (var child in inline.Children) Inline(child, look, font, under, strike);
                    _text.Append("](").Append(href).Append(')');
                    break;
                case var kind when NoteInlines.IsSpan(kind):
                    foreach (var child in inline.Children) Inline(child, look, font, under, strike);
                    if (kind == NodeKind.Hyperlink) _text.Append(NoteMarkdown.Refused(inline, NoteMarkdown.Words(inline.Children).Trim().Length == 0));
                    break;
                default:
                    if (TextLook.PictureIn(inline) is { } picture) _text.Append(Embedded(picture));
                    break;
            }
        }

        private void Run(string words, TextLook look, bool code, bool under, bool strike, string? shift)
        {
            string text = code ? words : MarkdownEscape.Text(words), core = text.Trim();
            if (core.Length == 0) { _text.Append(text); return; }
            string emphasis = (look.Weight >= 600 ? "**" : "") + (look.Italic ? "*" : "");
            // Signs hug the words, so the spaces at either end stay outside them.
            _text.Append(text, 0, text.Length - text.TrimStart().Length);
            _text.Append(shift != null ? $"<{shift}>" : "").Append(strike ? "~~" : "").Append(emphasis).Append(under ? "<u>" : "").Append(code ? "`" : "");
            _text.Append(core);
            _text.Append(code ? "`" : "").Append(under ? "</u>" : "").Append(emphasis).Append(strike ? "~~" : "").Append(shift != null ? $"</{shift}>" : "");
            _text.Append(text, text.TrimEnd().Length, text.Length - text.TrimEnd().Length);
        }

        // ---- Pictures and recordings ----

        private string? Embedded(NoteNode picture)
        {
            string? link;
            string label = "!";
            if (Attachments.TryParseMarker(picture["ToolTip"], out var kind, out string hash) && kind == AttachmentKind.Recording)
            {
                var recording = _attachments?.Invoke(hash);
                link = recording == null ? null : Save("recording", ++_recordings, AudioCodec.ExtensionFor(recording.Payload), recording.Payload);
                if (recording != null) label = "[Recording " + DurationText.Format(recording.DurationMs) + "]";
            }
            else
            {
                link = picture.Picture is { } file ? Save("img", ++_pictures, "." + file.Extension, file.Bytes) : null;
                label = "![]";
            }
            if (link == null) { _lost++; return null; }
            return label + "(" + (link.IndexOf(' ') >= 0 ? "<" + link + ">" : link) + ")";
        }

        /// <summary>Writes a file and returns the link to it, or null when that failed.</summary>
        private string? Save(string prefix, int index, string extension, byte[] bytes)
        {
            if (_folder == null) return null;
            try
            {
                string name = $"{prefix}-{index}{extension}";
                if (_assets != null) name = _assets.Add(prefix, extension, bytes);
                else
                {
                    Directory.CreateDirectory(_folder);
                    File.WriteAllBytes(Path.Combine(_folder, name), bytes);
                }
                return _folderName + "/" + name;
            }
            catch (Exception ex)
            {
                _assets?.Fail(ex);
                return null;
            }
        }
    }
}
