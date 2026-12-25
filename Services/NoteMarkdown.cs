using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>A stored rich note as markdown, line for line what MarkdownConvert.FromDocument writes for
    /// the same note on Windows (NoteMarkdownTests holds the two to each other). Lossy: show Losses first.</summary>
    internal static class NoteMarkdown
    {
        private const double TaskIndent = 24;   // the left margin of each level of a nested task list

        internal static string Of(NoteNode note)
        {
            var text = new StringBuilder();
            foreach (var block in note.Children) Block(text, block, 0, TextLook.Plain);
            string all = text.ToString().Replace("\r\n", "\n");
            while (all.Contains("\n\n\n")) all = all.Replace("\n\n\n", "\n\n");
            return all.Trim('\n') + "\n";
        }

        // ---- Blocks ----

        private static void Block(StringBuilder text, NoteNode block, int depth, TextLook around)
        {
            string indent = new(' ', depth * 2);
            var look = around.In(block);
            switch (block.Kind)
            {
                case NodeKind.Paragraph:
                    if (block.Children.Count == 0 && TextLook.Side(block["BorderThickness"], 3) > 0) { text.Append(indent).Append("---\n\n"); break; }
                    if (HeadingLevel(block, look) is int level and > 0)
                    {
                        text.Append(indent).Append('#', level).Append(' ').Append(Words(block.Children).Trim()).Append("\n\n");
                        break;
                    }
                    var line = new StringBuilder();
                    foreach (var inline in block.Children) Inline(line, inline, look, false, false, false);
                    string body = line.ToString().TrimEnd();
                    if (body.Length == 0) { text.Append('\n'); break; }
                    body = Checklist.ToMarkdownLine(string.Join("\n", body.Split('\n').Select(MarkdownEscape.LineStart)));
                    // A box line of a nested task list carries its depth as a margin.
                    double margin = TextLook.Side(block["Margin"], 0);
                    string nest = Checklist.Of(body, true) != Checklist.State.None && margin >= TaskIndent
                        ? new string(' ', (int)Math.Round(margin / TaskIndent) * 2) : "";
                    text.Append(indent).Append(nest).Append(body).Append("\n\n");
                    break;

                case NodeKind.List:
                    List(text, block, depth, look);
                    break;

                case NodeKind.Section:
                    var inner = new StringBuilder();
                    foreach (var child in block.Children) Block(inner, child, depth, look);
                    // A quote is a section with a line on its left.
                    if (TextLook.Side(block["BorderThickness"], 0) <= 0) { text.Append(inner); break; }
                    foreach (string quoted in inner.ToString().TrimEnd('\n').Split('\n'))
                        text.Append(indent).Append(quoted.Length == 0 ? ">" : "> " + quoted).Append('\n');
                    text.Append('\n');
                    break;

                case NodeKind.Table:
                    foreach (var group in block.Children)
                        foreach (var row in group.Children)
                        {
                            var rowLook = look.In(group).In(row);
                            string cells = string.Join(" | ", row.Children.Select(cell =>
                            {
                                var held = new StringBuilder();
                                foreach (var child in cell.Children) Block(held, child, 0, rowLook.In(cell));
                                return held.ToString().Replace('\n', ' ').Trim();
                            })).Trim();
                            if (cells.Length > 0) text.Append(indent).Append(cells).Append("\n\n");
                        }
                    break;
            }
        }

        private static void List(StringBuilder text, NoteNode list, int depth, TextLook look)
        {
            string indent = new(' ', depth * 2);
            bool ordered = list["MarkerStyle"] is "Decimal" or "LowerLatin" or "UpperLatin" or "LowerRoman" or "UpperRoman";
            int number = int.TryParse(list["StartIndex"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int start) ? start : 1;
            foreach (var item in list.Children)
            {
                string marker = ordered ? number++.ToString(CultureInfo.InvariantCulture) + ". " : "- ";
                var inner = new StringBuilder();
                foreach (var block in item.Children) Block(inner, block, depth + 1, look.In(item));
                // Lines after the first stand under it, so a list inside stays inside.
                string[] lines = inner.ToString().TrimEnd('\n').Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0) { if (lines[i].Trim().Length == 0) text.Append('\n'); else text.Append(indent).Append("  ").Append(lines[i]).Append('\n'); continue; }
                    string first = lines[i].TrimStart();
                    // "- [ ] " is a whole marker by itself, and a number takes the place of its dash.
                    if (Checklist.Of(first, true) != Checklist.State.None)
                    {
                        if (!ordered) marker = "";
                        else if (first.StartsWith("- ", StringComparison.Ordinal)) first = first.Substring(2);
                    }
                    text.Append(indent).Append(marker).Append(first).Append('\n');
                }
            }
            text.Append('\n');
        }

        // Bold throughout in the one size of a heading. A line break does not count: it has no text to show.
        internal static int HeadingLevel(NoteNode paragraph, TextLook look)
        {
            var runs = new List<(string Text, TextLook Look)>();
            void Walk(NoteNode node, TextLook around)
            {
                var own = around.In(node);
                if (node.Kind == NodeKind.Run) { if (node.Text.Length > 0) runs.Add((node.Text, own)); }
                else if (NoteInlines.IsSpan(node.Kind)) foreach (var child in node.Children) Walk(child, own);
            }
            foreach (var child in paragraph.Children) Walk(child, look);
            if (runs.All(r => r.Text.Trim().Length == 0)) return 0;
            var one = runs[0].Look;
            return runs.All(r => r.Look.Bold && Math.Abs(r.Look.Size - one.Size) < 0.001) ? Headings.LevelOf(one.Size, one.Bold, Headings.DefaultBase) : 0;
        }

        // ---- What is in a line ----

        /// <summary>The words alone, with no formatting.</summary>
        internal static string Words(IEnumerable<NoteNode> inlines) => string.Concat(inlines.Select(inline => inline.Kind switch
        {
            NodeKind.Run => inline.Text,
            NodeKind.LineBreak => " ",
            _ when NoteInlines.IsSpan(inline.Kind) => Words(inline.Children),
            _ => "",
        }));

        /// <summary>Where a link goes, as markdown writes it. Null when the app would not open it.</summary>
        internal static string? Href(NoteNode link) =>
            MarkdownEscape.LinkHref(Uri.TryCreate(link["NavigateUri"], UriKind.RelativeOrAbsolute, out var uri) ? uri : null);

        /// <summary>What follows the words of a link the app would not open: its address as plain text, so it is kept
        /// and never live.</summary>
        internal static string Refused(NoteNode link, bool wordless)
        {
            string address = link["NavigateUri"] ?? "";
            if (address.Length == 0 || Words(link.Children).Trim() == address) return "";
            string plain = MarkdownEscape.Text(address);
            return wordless ? plain : " (" + plain + ")";
        }

        private static void Inline(StringBuilder text, NoteNode inline, TextLook around, bool inBold, bool inItalic, bool inStrike)
        {
            var look = around.In(inline);
            bool strike = inStrike || NoteFormat.DecorationsOf(inline).Contains("Strikethrough");
            switch (inline.Kind)
            {
                case NodeKind.Run:
                    string sign = (look.Bold && !inBold ? "**" : "") + (look.Italic && !inItalic ? "*" : "");
                    Marked(text, MarkdownEscape.Text(inline.Text), sign + (strike ? "~~" : ""), (strike ? "~~" : "") + Reversed(sign));
                    break;

                case NodeKind.LineBreak:
                    text.Append("  \n");
                    break;

                case NodeKind.Hyperlink:
                    var held = new StringBuilder();
                    foreach (var child in inline.Children) Inline(held, child, look, inBold, inItalic, inStrike);
                    string label = held.ToString().Trim();
                    if (Href(inline) is { } href) text.Append('[').Append(label.Length > 0 ? label : href).Append("](").Append(href).Append(')');
                    else text.Append(label).Append(Refused(inline, label.Length == 0));
                    break;

                case var kind when NoteInlines.IsSpan(kind):
                    var inner = new StringBuilder();
                    foreach (var child in inline.Children) Inline(inner, child, look, inBold || look.Bold, inItalic || look.Italic, strike);
                    Marked(text, inner.ToString(), (look.Italic && !inItalic ? "*" : "") + (look.Bold && !inBold ? "**" : ""),
                        (look.Bold && !inBold ? "**" : "") + (look.Italic && !inItalic ? "*" : ""));
                    break;
            }
        }

        private static string Reversed(string sign) => new([.. Enumerable.Reverse(sign)]);

        // Spaces stay outside the signs, where "** bold **" would be two pairs of asterisks, and spaces alone get none.
        private static void Marked(StringBuilder text, string words, string open, string close)
        {
            string core = words.Trim();
            if (core.Length == 0) { text.Append(words); return; }
            text.Append(words, 0, words.Length - words.TrimStart().Length).Append(open).Append(core).Append(close).Append(words.Substring(words.TrimEnd().Length));
        }

        // ---- What does not survive ----

        /// <summary>The resource keys of what converting this note would lose, or none.</summary>
        internal static List<string> Losses(NoteNode note)
        {
            var keys = new List<string>();
            var all = note.Descendants().ToList();
            if (all.Any(n => n.Kind == NodeKind.Table)) keys.Add("Str_MdLoss_Tables");
            if (all.Any(n => n.Kind is NodeKind.InlineUIContainer or NodeKind.BlockUIContainer)) keys.Add("Str_MdLoss_Images");
            // A link is stored with the color the theme gave it.
            if (all.Any(n => n.Kind != NodeKind.Hyperlink && NoteHtmlFile.Chosen(n["Foreground"]) != null || NoteHtmlFile.Chosen(n["Background"]) != null)) keys.Add("Str_MdLoss_Colors");
            return keys;
        }
    }
}
