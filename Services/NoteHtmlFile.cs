using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>A stored rich note as an HTML page, or as a fragment for the clipboard. The page is what HtmlExport
    /// makes of the same note in WPF (NoteFileTests holds the two to each other). A picture goes in as the file it
    /// was stored as.</summary>
    internal static class NoteHtmlFile
    {
        /// <summary>The page around a note's HTML, in the theme's colors.</summary>
        internal static string Page(string body, string title, string bg, string fg, string accent, string border) =>
            "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/><title>" + Html(title) + "</title><style>" +
            $"body{{background:{bg};color:{fg};font-family:'Segoe UI',sans-serif;" +
            "font-size:13px;max-width:900px;margin:24px auto;padding:0 16px}" +
            $"a{{color:{accent}}}" +
            $"table{{border-collapse:collapse}}td,th{{border:1px solid {border};padding:3px 8px}}" +
            "code{font-family:Consolas,monospace}img{max-width:100%}" +
            $"hr{{border:none;border-top:1px solid {border}}}" +
            "p{margin:0 0 2px 0}" +
            "</style></head><body>" + body + "</body></html>";

        /// <summary>Writes the page with the sound of the note's recordings, without ever holding all of that as text. A long
        /// recording is several times its own size then, more than a phone gives an app.</summary>
        internal static void Write(Stream to, NoteNode note, Func<string, Attachment?> recordings, string title, string bg, string fg, string accent, string border)
        {
            // The page is made with a few bytes in place of each sound, and the sound goes in as it is written.
            var sounds = new List<(string Mark, byte[] Payload)>();
            string page = Page(Of(note, colors: true, hash =>
            {
                if (recordings(hash) is not { } recording) return null;
                byte[] few = [.. recording.Payload.Take(12), .. Guid.NewGuid().ToByteArray()];   // still says which kind it is
                sounds.Add((Convert.ToBase64String(few), recording.Payload));
                return new Attachment(AttachmentKind.Recording, few, recording.DurationMs);
            }), title, bg, fg, accent, border);

            using var file = new StreamWriter(to, new UTF8Encoding(false), 65_536, leaveOpen: true);
            int at = 0;
            foreach (var (mark, payload) in sounds)
            {
                int sound = page.IndexOf(mark, at, StringComparison.Ordinal);
                file.Write(page.Substring(at, sound - at));
                const int Block = 3 * 16_384;   // whole groups of three, so there is no filling in the middle
                var letters = new char[Block / 3 * 4];
                for (int from = 0; from < payload.Length; from += Block)
                    file.Write(letters, 0, Convert.ToBase64CharArray(payload, from, Math.Min(Block, payload.Length - from), letters, 0));
                at = sound + mark.Length;
            }
            file.Write(page.Substring(at));
        }

        /// <param name="colors">Whether colors somebody chose go along. They are for the page: on the clipboard, text
        /// in a light color would land on somebody's white paper.</param>
        /// <param name="recordings">Gives the recordings, which the page can then play. Without it they are the pictures
        /// of their players, so RecordingText has to come first.</param>
        internal static string Of(NoteNode note, bool colors, Func<string, Attachment?>? recordings = null)
        {
            var html = new StringBuilder();
            var look = TextLook.Of(note);
            foreach (var block in note.Children) Block(html, block, look, colors, recordings);
            return html.ToString();
        }

        // ---- Blocks ----

        private static void Block(StringBuilder html, NoteNode block, TextLook around, bool colors, Func<string, Attachment?>? recordings)
        {
            var look = around.In(block);
            switch (block.Kind)
            {
                case NodeKind.Paragraph when look.Size <= 2 && TextLook.Side(block["BorderThickness"], 3) > 0:
                    var rule = NoteRule.Read(block);
                    html.Append(rule with { Color = rule.Color.ToUpperInvariant() } == NoteRule.Default ? "<hr/>" : FormattableString.Invariant(
                        $"<hr style=\"border:none;border-top:{rule.Thickness}px {rule.Pattern.ToString().ToLowerInvariant()} {Rgb(rule.Color)}\"/>"));
                    break;
                case NodeKind.Paragraph:
                    html.Append(colors ? "<p" + Behind(Ground(block)) + ">" : "<p style=\"margin:0\">");
                    if (!colors && block.Children.All(n => n.Kind == NodeKind.Run && n.Text.Length == 0)) html.Append("<br/>");
                    else foreach (var inline in block.Children) Inline(html, inline, look, colors, recordings, false, false);
                    html.Append("</p>");
                    break;
                case NodeKind.List:
                    string style = block["MarkerStyle"] ?? "Disc";
                    string? type = style switch { "LowerLatin" => "a", "UpperLatin" => "A", "LowerRoman" => "i", "UpperRoman" => "I", _ => null };
                    string tag = style == "Decimal" || type != null ? "ol" : "ul";
                    html.Append('<').Append(tag);
                    if (type != null) html.Append(" type=\"").Append(type).Append('"');
                    if (tag == "ol" && TextLook.Number(block["StartIndex"]) is double start and > 1) html.Append(" start=\"").Append(start.ToString(CultureInfo.InvariantCulture)).Append('"');
                    html.Append(colors ? Behind(Ground(block)) : "").Append('>');
                    foreach (var item in block.Children) Contained(html, "li", item, look, Ground(item), colors, recordings);
                    html.Append("</").Append(tag).Append('>');
                    break;
                case NodeKind.Table:
                    html.Append("<table>");
                    foreach (var group in block.Children)
                        foreach (var row in group.Children)
                        {
                            html.Append("<tr>");
                            foreach (var cell in row.Children) Contained(html, "td", cell, look.In(group).In(row), Ground(cell, row, group, block), colors, recordings);
                            html.Append("</tr>");
                        }
                    html.Append("</table>");
                    break;
                case NodeKind.Section:
                    string box = colors ? Behind(Ground(block)) : "";
                    if (box.Length > 0) html.Append("<div").Append(box).Append('>');
                    foreach (var child in block.Children) Block(html, child, look, colors, recordings);
                    if (box.Length > 0) html.Append("</div>");
                    break;
                case NodeKind.BlockUIContainer:
                    Picture(html, block, recordings);
                    break;
            }
        }

        /// <summary>A list item or a table cell. A paragraph alone in it needs no tag of its own, unless it has a color
        /// to put there.</summary>
        /// <param name="ground">The color that fills it.</param>
        private static void Contained(StringBuilder html, string tag, NoteNode holder, TextLook around, string? ground, bool colors, Func<string, Attachment?>? recordings)
        {
            var look = around.In(holder);
            bool several = holder.Children.Count(n => n.Kind == NodeKind.Paragraph) > 1;
            html.Append('<').Append(tag);
            if (holder.Kind == NodeKind.TableCell)
                foreach (var (property, name) in new[] { ("RowSpan", "rowspan"), ("ColumnSpan", "colspan") })
                    if (int.TryParse(holder[property], out int span) && span > 1) html.Append(' ').Append(name).Append("=\"").Append(span).Append('"');
            html.Append(colors ? Behind(ground) : "").Append('>');
            foreach (var block in holder.Children)
                if (block.Kind == NodeKind.Paragraph && !several && !(colors && Ground(block) != null))
                    foreach (var inline in block.Children) Inline(html, inline, look.In(block), colors, recordings, false, false);
                else Block(html, block, look, colors, recordings);
            html.Append("</").Append(tag).Append('>');
        }

        private static void Picture(StringBuilder html, NoteNode holder, Func<string, Attachment?>? recordings)
        {
            var picture = TextLook.PictureIn(holder);
            if (recordings != null && Attachments.TryParseMarker(picture?["ToolTip"], out var marked, out string hash) && marked == AttachmentKind.Recording
                && recordings(hash) is { } recording)
            {
                string sound = AudioCodec.Sniff(recording.Payload) == AudioCodec.Format.Flac ? "flac" : "wav";
                html.Append("<audio controls=\"controls\" src=\"data:audio/").Append(sound).Append(";base64,").Append(Convert.ToBase64String(recording.Payload)).Append("\"></audio>");
                return;
            }
            if (picture?.Picture is not { } file) return;
            string type = file.Extension switch { "jpg" => "jpeg", "tif" => "tiff", var other => other };
            html.Append("<img src=\"data:image/").Append(Attribute(type)).Append(";base64,").Append(Convert.ToBase64String(file.Bytes)).Append("\"/>");
        }

        // ---- What is in a line ----

        private static void Inline(StringBuilder html, NoteNode inline, TextLook around, bool colors, Func<string, Attachment?>? recordings, bool under, bool strike)
        {
            var look = around.In(inline);
            if (inline.Kind != NodeKind.Hyperlink)   // a link is always underlined
            {
                var decorations = NoteFormat.DecorationsOf(inline);
                under |= decorations.Contains("Underline");
                strike |= decorations.Contains("Strikethrough");
            }
            switch (inline.Kind)
            {
                case NodeKind.Run:
                    Run(html, inline, look, colors, under, strike);
                    break;
                case NodeKind.LineBreak:
                    html.Append("<br/>");
                    break;
                case NodeKind.Floater or NodeKind.Figure:
                    html.Append("<div style=\"float:").Append(inline.Kind == NodeKind.Floater && inline["HorizontalAlignment"] == "Right" ? "right" : "left").Append("\">");
                    foreach (var block in inline.Children) Block(html, block, look, colors, recordings);
                    html.Append("</div>");
                    break;
                case var kind when NoteInlines.IsSpan(kind):
                    string? href = kind == NodeKind.Hyperlink ? LinkPolicy.AllowedHref(Uri.TryCreate(inline["NavigateUri"], UriKind.Absolute, out var uri) ? uri : null) : null;
                    if (href != null) html.Append("<a href=\"").Append(Attribute(href)).Append("\" target=\"_blank\" rel=\"noopener\">");
                    if (kind == NodeKind.Hyperlink) look = look with { Paint = null };   // the page colors its links
                    foreach (var child in inline.Children) Inline(html, child, look, colors, recordings, under, strike);
                    if (href != null) html.Append("</a>");
                    break;
                default:
                    Picture(html, inline, recordings);
                    break;
            }
        }

        /// <summary>sub or sup for a subscript or superscript run: BaselineAlignment as 2.0.1 stores it, or the
        /// Typography.Variants 2.0.0 kept.</summary>
        internal static string? ShiftTag(NoteNode run) => ShiftTag(run["BaselineAlignment"]) ?? ShiftTag(run["Typography.Variants"]);

        internal static string? ShiftTag(string? shift) => shift switch { "Subscript" => "sub", "Superscript" => "sup", _ => null };

#if NET48
        internal static string? ShiftTag(System.Windows.Documents.Run run) =>
            ShiftTag(run.ReadLocalValue(System.Windows.Documents.Inline.BaselineAlignmentProperty) is System.Windows.BaselineAlignment b ? b.ToString() : null)
            ?? ShiftTag(run.ReadLocalValue(System.Windows.Documents.Typography.VariantsProperty) is System.Windows.FontVariants v ? v.ToString() : null);
#endif

        private static void Run(StringBuilder html, NoteNode run, TextLook look, bool colors, bool under, bool strike)
        {
            string style = "";
            if (colors)
            {
                if (Ink(run, look) is { } ink) style += "color:" + Rgb(ink) + ";";
                if (look.Marker is { } behind) style += "background:" + Rgb(behind) + ";";
            }
            bool bold = look.Weight >= 600, code = TextLook.IsCode(look.Font);
            if (style.Length > 0) html.Append("<span style=\"").Append(style).Append("\">");
            string? shift = ShiftTag(run);
            html.Append(shift != null ? $"<{shift}>" : "");
            html.Append(bold ? "<b>" : "").Append(look.Italic ? "<i>" : "").Append(under ? "<u>" : "").Append(strike ? "<s>" : "").Append(code ? "<code>" : "");
            html.Append(Html(run.Text));
            html.Append(code ? "</code>" : "").Append(strike ? "</s>" : "").Append(under ? "</u>" : "").Append(look.Italic ? "</i>" : "").Append(bold ? "</b>" : "");
            html.Append(shift != null ? $"</{shift}>" : "");
            if (style.Length > 0) html.Append("</span>");
        }

        // ---- Colors, which are stored as #AARRGGBB, or without the opacity when something else wrote the note ----

        /// <summary>The color a run keeps in a file, its own or one around it. Dark letters stay dark on a light marker,
        /// and everything else in a theme's own color follows the page.</summary>
        internal static string? Ink(NoteNode run, TextLook look)
        {
            bool onLight = look.Ground != null && Luminance(look.Ground) >= 0.5;
            if (onLight && run["Foreground"] is { } own) return own;
            return look.Paint ?? (onLight && IsOfATheme(look.Ink) && Luminance(look.Ink) < 0.5 ? look.Ink : null);
        }

        internal static string? Chosen(string? color) => color != null && !IsOfATheme(color) ? color : null;

#if NET48
        /// <summary>The color set on this element itself, when somebody chose it.</summary>
        internal static string? Chosen(System.Windows.Documents.TextElement element, System.Windows.DependencyProperty property) =>
            Chosen(Set(element, property));

        internal static string? Set(System.Windows.Documents.TextElement element, System.Windows.DependencyProperty property) =>
            element.ReadLocalValue(property) is System.Windows.Media.SolidColorBrush { Color: var c } ? $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}" : null;
#endif

        /// <summary>The first color somebody put behind one of these.</summary>
        internal static string? Ground(params NoteNode[] nearest) => nearest.Select(node => Chosen(node["Background"])).FirstOrDefault(color => color != null);

        /// <summary>What gives a tag of the page a color behind it.</summary>
        internal static string Behind(string? ground) => ground != null ? $" style=\"background:{Rgb(ground)}\"" : "";

        /// <summary>Black, white and the grays near them are what the theme gave the text when it was saved, not
        /// colors somebody chose (Editor.Format.cs, IsNeutralColor).</summary>
        private static bool IsOfATheme(string color)
        {
            if (Channels(color) is not var (a, r, g, b)) return true;
            if (a == 0) return true;
            if (Math.Max(Math.Abs(r - g), Math.Max(Math.Abs(g - b), Math.Abs(r - b))) > 24) return false;
            return Luminance(color) is < 0.2 or >= 0.6;
        }

        private static (int A, int R, int G, int B)? Channels(string color) =>
            color.Length is 7 or 9 && color[0] == '#' && uint.TryParse(color.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb)
                ? (color.Length == 7 ? 255 : (int)(argb >> 24), (int)(argb >> 16 & 255), (int)(argb >> 8 & 255), (int)(argb & 255)) : null;

        private static double Luminance(string color)
        {
            static double Linear(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return Channels(color) is var (_, r, g, b) ? 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b) : 0;
        }

        internal static string Rgb(string color) => Channels(color) is var (_, r, g, b) ? $"#{r:X2}{g:X2}{b:X2}" : "#000000";

        // ---- Text ----

        private static string Html(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string Attribute(string s) => Html(s).Replace("\"", "&quot;").Replace("'", "&#39;");
    }
}
