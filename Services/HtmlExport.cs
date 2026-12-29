using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerNotes.Services
{
    /// <summary>
    /// FlowDocument to standalone HTML, for Export note as... (F8).
    ///
    /// Deliberately small: paragraphs (the FontSize-2 bottom-border rule becomes an hr),
    /// lists, tables, bold/italic/underline/strike, monospace, text color/highlight, and inline
    /// images (base64 PNG). Enough for notes, not a Word clone. The caller passes the live theme
    /// colors so the export looks like the app (and the theme text color the XamlPackage bakes
    /// into runs stays readable).
    /// </summary>
    internal static class HtmlExport
    {
        /// <summary>Renders the document as a complete HTML page styled with the supplied theme
        /// colors.</summary>
        internal static string FromDocument(FlowDocument doc, string title,
                                            string bg, string fg, string accent, string border)
        {
            var sb = new StringBuilder();
            foreach (var block in doc.Blocks) AppendBlock(sb, block, true);
            return NoteHtmlFile.Page(sb.ToString(), title, bg, fg, accent, border);
        }

        /// <summary>Renders the document as an HTML fragment for the clipboard, so a copy pasted
        /// into a browser, mail client or Office keeps real links, lists, tables and emphasis.
        /// Run colors are left out: the editor bakes theme text colors into runs, and light
        /// theme text pasted onto a white page would be unreadable.</summary>
        internal static string FragmentFromDocument(FlowDocument doc)
        {
            var sb = new StringBuilder();
            foreach (var block in doc.Blocks) AppendBlock(sb, block, false);
            return sb.ToString();
        }

        /// <summary>Wraps an HTML fragment in the Windows CF_HTML clipboard envelope. The header
        /// offsets are UTF-8 byte positions, which is how WPF writes the Html format.</summary>
        internal static string ClipboardEnvelope(string fragment)
        {
            const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
            const string prefix = "<html><head><meta charset=\"utf-8\"/></head><body><!--StartFragment-->";
            const string suffix = "<!--EndFragment--></body></html>";
            int headerLength = Encoding.UTF8.GetByteCount(string.Format(header, 0, 0, 0, 0));
            int startFragment = headerLength + Encoding.UTF8.GetByteCount(prefix);
            int endFragment = startFragment + Encoding.UTF8.GetByteCount(fragment);
            int endHtml = endFragment + Encoding.UTF8.GetByteCount(suffix);
            return string.Format(header, headerLength, endHtml, startFragment, endFragment) + prefix + fragment + suffix;
        }

        private static void AppendBlock(StringBuilder sb, Block block, bool colors)
        {
            switch (block)
            {
                case Paragraph p when p.FontSize <= 2 && p.BorderThickness.Bottom > 0:
                    // The default rule takes the page's own hr style; a styled one says how it looks.
                    var rule = RuleStyle.Read(p);
                    if (rule == RuleAppearance.Default) sb.Append("<hr/>");
                    else sb.Append(FormattableString.Invariant(
                        $"<hr style=\"border:none;border-top:{rule.Thickness}px {rule.Pattern.ToString().ToLowerInvariant()} #{rule.Color.R:X2}{rule.Color.G:X2}{rule.Color.B:X2}\"/>"));
                    break;
                case Paragraph p:
                    sb.Append(ParagraphOpen(colors, Ground(p)));
                    // A margin-free empty paragraph has no height, so a blank line keeps a break.
                    if (!colors && IsEmpty(p)) sb.Append("<br/>");
                    else AppendInlines(sb, p.Inlines, colors);
                    sb.Append("</p>");
                    break;
                case List list:
                    // Lettered and roman lists are ordered too; type= keeps their numbering.
                    string? type = list.MarkerStyle switch
                    {
                        TextMarkerStyle.LowerLatin => "a",
                        TextMarkerStyle.UpperLatin => "A",
                        TextMarkerStyle.LowerRoman => "i",
                        TextMarkerStyle.UpperRoman => "I",
                        _ => null,
                    };
                    string tag = list.MarkerStyle == TextMarkerStyle.Decimal || type != null ? "ol" : "ul";
                    sb.Append('<').Append(tag);
                    if (type != null) sb.Append(" type=\"").Append(type).Append('"');
                    if (tag == "ol" && list.StartIndex > 1) sb.Append(" start=\"").Append(list.StartIndex).Append('"');
                    sb.Append(colors ? NoteHtmlFile.Behind(Ground(list)) : "").Append('>');
                    foreach (var li in list.ListItems)
                    {
                        sb.Append("<li").Append(colors ? NoteHtmlFile.Behind(Ground(li)) : "").Append('>');
                        AppendContained(sb, li.Blocks, colors);
                        sb.Append("</li>");
                    }
                    sb.Append("</").Append(tag).Append('>');
                    break;
                case Table t:
                    sb.Append("<table>");
                    foreach (var g in t.RowGroups)
                    {
                        foreach (var row in g.Rows)
                        {
                            sb.Append("<tr>");
                            foreach (var cell in row.Cells)
                            {
                                sb.Append("<td");
                                if (cell.RowSpan > 1) sb.Append(" rowspan=\"").Append(cell.RowSpan).Append('"');
                                if (cell.ColumnSpan > 1) sb.Append(" colspan=\"").Append(cell.ColumnSpan).Append('"');
                                sb.Append(colors ? NoteHtmlFile.Behind(Ground(cell, row, g, t)) : "").Append('>');
                                AppendContained(sb, cell.Blocks, colors);
                                sb.Append("</td>");
                            }
                            sb.Append("</tr>");
                        }
                    }
                    sb.Append("</table>");
                    break;
                case Section s:
                    string box = colors ? NoteHtmlFile.Behind(Ground(s)) : "";
                    if (box.Length > 0) sb.Append("<div").Append(box).Append('>');
                    foreach (var b in s.Blocks) AppendBlock(sb, b, colors);
                    if (box.Length > 0) sb.Append("</div>");
                    break;
                case BlockUIContainer bc when bc.Child is Image img:
                    AppendImage(sb, img);
                    break;
                case BlockUIContainer bc when KillerNotes.Shell.RecordingRef.From((bc.Child as Border)?.Tag) is { } chip:
                    sb.Append(ParagraphOpen(colors));
                    AppendRecording(sb, chip);
                    sb.Append("</p>");
                    break;
            }
        }

        /// <summary>The page export styles paragraphs in its stylesheet. A clipboard fragment has
        /// none, and a bare paragraph pasted into a ticket or mail client takes that target's
        /// blank-line margin, so each line of the note would land double-spaced.</summary>
        private static bool IsEmpty(Paragraph p) =>
            p.Inlines.All(i => i is Run r && string.IsNullOrEmpty(r.Text));

        private static string ParagraphOpen(bool page, string? ground = null) => page ? "<p" + NoteHtmlFile.Behind(ground) + ">" : "<p style=\"margin:0\">";

        /// <summary>A live recording chip has no picture to write, so it leaves its name and
        /// length where it stood rather than vanishing.</summary>
        private static void AppendRecording(StringBuilder sb, KillerNotes.Shell.RecordingRef chip)
        {
            string label = Application.Current?.TryFindResource("Str_Dict_Chip") as string ?? "Recording";
            string length = DurationText.Format(chip.DurationMs);   // the chip's and Markdown's format, hours kept
            sb.Append("[").Append(Html(label)).Append(' ').Append(length).Append(']');
        }

        /// <summary>The blocks of a list item or table cell. A lone paragraph is written bare, unless it has
        /// a color to put on its tag; with several, each is its own p, so two paragraphs do not run together.</summary>
        private static void AppendContained(StringBuilder sb, BlockCollection blocks, bool colors)
        {
            bool several = blocks.OfType<Paragraph>().Count() > 1;
            foreach (var b in blocks)
            {
                if (b is Paragraph pp && !several && !(colors && Ground(pp) != null)) AppendInlines(sb, pp.Inlines, colors);
                else AppendBlock(sb, b, colors);
            }
        }

        // underlined and struck: an enclosing Span (an Underline element, or strikethrough set on a
        // Span) carries the decoration. TextDecorations is not inherited, so the runs inside report
        // none and have to be told.
        private static void AppendInlines(StringBuilder sb, InlineCollection inlines, bool colors,
                                          bool underlined = false, bool struck = false)
        {
            foreach (var inline in inlines) AppendInline(sb, inline, colors, underlined, struck);
        }

        private static void AppendInline(StringBuilder sb, Inline inline, bool colors,
                                         bool underlined = false, bool struck = false)
        {
            switch (inline)
            {
                case Run r:
                    AppendRun(sb, r, colors, underlined, struck);
                    break;
                case LineBreak:
                    sb.Append("<br/>");
                    break;
                case InlineUIContainer iu when iu.Child is Image img:
                    AppendImage(sb, img);
                    break;
                case InlineUIContainer iu when KillerNotes.Shell.RecordingRef.From((iu.Child as Border)?.Tag) is { } chip:
                    AppendRecording(sb, chip);
                    break;
                case AnchoredBlock anchored:
                    // A Floater or Figure: a floated picture, sketch or chip and the blocks
                    // around it. Its blocks are written in place, floated the same way.
                    string side = anchored is Floater { HorizontalAlignment: HorizontalAlignment.Right } ? "right" : "left";
                    sb.Append("<div style=\"float:").Append(side).Append("\">");
                    foreach (var b in anchored.Blocks) AppendBlock(sb, b, colors);
                    sb.Append("</div>");
                    break;
                case Hyperlink h when LinkPolicy.AllowedHref(h.NavigateUri) is string href:   // real anchors (Links.cs, 1.1.3)
                    sb.Append("<a href=\"").Append(Attribute(href))
                      .Append("\" target=\"_blank\" rel=\"noopener\">");
                    AppendInlines(sb, h.Inlines, colors, underlined, struck);
                    sb.Append("</a>");
                    break;
                case Span sp:   // includes Bold/Italic/Underline containers
                    bool spanUnder = false, spanStrike = false;
                    if (sp is not Hyperlink && sp.TextDecorations != null)   // a link's own underline is the viewer's, not the note's
                    {
                        foreach (var d in sp.TextDecorations)
                        {
                            if (d.Location == TextDecorationLocation.Underline) spanUnder = true;
                            if (d.Location == TextDecorationLocation.Strikethrough) spanStrike = true;
                        }
                    }
                    AppendInlines(sb, sp.Inlines, colors, underlined || spanUnder, struck || spanStrike);
                    break;
            }
        }

        private static void AppendRun(StringBuilder sb, Run r, bool colors, bool underlined = false, bool struck = false)
        {
            bool bold   = r.FontWeight.ToOpenTypeWeight() >= 600;
            bool italic = r.FontStyle == FontStyles.Italic;
            bool mono   = r.FontFamily?.Source?.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0;
            bool under  = underlined, strike = struck;
            if (r.TextDecorations != null)
            {
                foreach (var d in r.TextDecorations)
                {
                    if (d.Location == TextDecorationLocation.Underline) under = true;
                    if (d.Location == TextDecorationLocation.Strikethrough) strike = true;
                }
            }

            string style = "";
            if (colors && Ink(r) is { } ink)
                style += $"color:{NoteHtmlFile.Rgb(ink)};";
            if (colors && Marker(r) is { } marker)
                style += $"background:{NoteHtmlFile.Rgb(marker)};";

            string? shift = NoteHtmlFile.ShiftTag(r);
            if (style.Length > 0) sb.Append("<span style=\"").Append(style).Append("\">");
            if (shift != null) sb.Append('<').Append(shift).Append('>');
            if (bold)   sb.Append("<b>");
            if (italic) sb.Append("<i>");
            if (under)  sb.Append("<u>");
            if (strike) sb.Append("<s>");
            if (mono)   sb.Append("<code>");

            sb.Append(Html(r.Text));

            if (mono)   sb.Append("</code>");
            if (strike) sb.Append("</s>");
            if (under)  sb.Append("</u>");
            if (italic) sb.Append("</i>");
            if (bold)   sb.Append("</b>");
            if (shift != null) sb.Append("</").Append(shift).Append('>');
            if (style.Length > 0) sb.Append("</span>");
        }

        /// <summary>The color a run keeps on the page, its own or the nearest one set around it: Word's text comes with
        /// its color on a span. After NormalizeThemeColors, a color that is still set was chosen on purpose. Without one
        /// the text follows the page, and so does a link, whatever stands around it.</summary>
        private static string? Ink(Run run)
        {
            if (NoteHtmlFile.Set(run, TextElement.ForegroundProperty) is { } own) return own;
            for (DependencyObject? at = run.Parent; at is TextElement around and not Hyperlink; at = around.Parent)
                if (NoteHtmlFile.Set(around, TextElement.ForegroundProperty) is { } ink) return NoteHtmlFile.Chosen(ink);
            return null;
        }

        /// <summary>The color behind a run's words, which can also be on a span around them.</summary>
        private static string? Marker(Run run)
        {
            for (DependencyObject? at = run; at is Inline inline; at = inline.Parent)
                if (Ground(inline) is { } marker) return marker;
            return null;
        }

        /// <summary>The first color somebody put behind one of these.</summary>
        private static string? Ground(params TextElement[] nearest) =>
            nearest.Select(e => NoteHtmlFile.Chosen(e, TextElement.BackgroundProperty)).FirstOrDefault(color => color != null);

        private static void AppendImage(StringBuilder sb, Image img)
        {
            // Notes with recordings go through NoteHtmlFile. This is for one that only WPF can read.
            if (Attachments.TryParseMarker(img.ToolTip, out var kind, out string hash) && kind == AttachmentKind.Recording)
            {
                AppendRecording(sb, new KillerNotes.Shell.RecordingRef(hash, NoteStore.GetAttachment(hash)?.DurationMs ?? 0));
                return;
            }
            if (img.Source is not BitmapSource src) return;
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using var ms = new MemoryStream();
            enc.Save(ms);
            sb.Append("<img src=\"data:image/png;base64,")
              .Append(Convert.ToBase64String(ms.ToArray()))
              .Append("\"/>");
        }

        private static string Html(string s) =>
            s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        /// <summary>Text encoding plus both quote characters, for a value inside a quoted attribute.</summary>
        private static string Attribute(string s) =>
            Html(s).Replace("\"", "&quot;").Replace("'", "&#39;");
    }
}
