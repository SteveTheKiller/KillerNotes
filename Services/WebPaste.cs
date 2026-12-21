using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>
    /// A paste from a web page, made the same way on Windows and Linux: what the text is stays (headings, lists, bold,
    /// italic, links, code, quotes, tables of data) and how the page looked goes (fonts, colors, grounds, sizes, the
    /// boxes and tables a page is laid out with, scripts). NoteHtml reads the structure and never the page's styles;
    /// this takes the layout tables apart first, so their cells read as the lines they are.
    /// </summary>
    internal static class WebPaste
    {
        private static readonly Regex TableTag = new(@"<(/?)(table|thead|tbody|tfoot|tr|td|th|caption)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Presentation = new(@"\brole\s*=\s*[""']?(presentation|none)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>The note a copied stretch of a web page makes: the clipboard's text/html, a whole page or a fragment.</summary>
        internal static NoteNode ToNote(string html) => NoteHtml.ToNote(Unlayout(html ?? ""));

        /// <summary>A paste that is one line of bare words: it takes the look of the line it goes into, through each
        /// port's plain paste, so both ports leave it to that.</summary>
        internal static bool IsPlain(NoteNode pasted) =>
            pasted.Children.Count == 0 ||
            (pasted.Children.Count == 1 && pasted.Children[0] is { Kind: NodeKind.Paragraph } only &&
             only.Children.All(n => n.Kind == NodeKind.Run && n.Attributes.Count == 0));

        /// <summary>The cells of a paste that is a table of data, as TableGrid reads them, or null. A page laid out with
        /// tables is no grid: its layout tables are taken apart first.</summary>
        internal static List<string[]>? Grid(string html, bool tableOnly) => TableGrid.FromHtml(Unlayout(html ?? ""), tableOnly);

        private sealed class Table
        {
            internal readonly List<Match> Tags = [];
            internal bool Presentation, Headed, Holds, Inside;
            internal int Rows, Cells, Widest;
        }

        /// <summary>
        /// The page's layout tables as plain boxes, by the rule screen readers use to tell layout from data: a table
        /// marked as presentation is layout; one with header cells or a caption is data; one that holds a table, sits in
        /// one, or has a single row or column is layout; any other is data.
        /// </summary>
        internal static string Unlayout(string html)
        {
            var open = new Stack<Table>();
            var layout = new List<Table>();
            foreach (Match tag in TableTag.Matches(html))
            {
                bool closing = tag.Groups[1].Length > 0;
                string name = tag.Groups[2].Value.ToLowerInvariant();
                if (name == "table" && !closing)
                {
                    if (open.Count > 0) open.Peek().Holds = true;
                    var table = new Table { Presentation = Presentation.IsMatch(tag.Value), Inside = open.Count > 0 };
                    table.Tags.Add(tag);
                    open.Push(table);
                    continue;
                }
                if (open.Count == 0) continue;   // a stray cell: NoteHtml reads it as a paragraph
                var current = open.Peek();
                current.Tags.Add(tag);
                if (closing && name == "table")
                {
                    open.Pop();
                    if (IsLayout(current)) layout.Add(current);
                    continue;
                }
                if (closing) continue;
                switch (name)
                {
                    case "tr": current.Rows++; current.Cells = 0; break;
                    case "td" or "th":
                        if (current.Rows == 0) current.Rows = 1;   // a cell before any row starts one, as a browser does
                        current.Widest = Math.Max(current.Widest, ++current.Cells);
                        if (name == "th") current.Headed = true;
                        break;
                    case "thead" or "caption": current.Headed = true; break;
                }
            }
            // A table left open at the end of a fragment is judged on what it has.
            foreach (var table in open) if (IsLayout(table)) layout.Add(table);
            if (layout.Count == 0) return html;

            var plain = new HashSet<int>(layout.SelectMany(t => t.Tags).Select(m => m.Index));
            var text = new StringBuilder(html.Length);
            int at = 0;
            foreach (Match tag in TableTag.Matches(html))
            {
                if (!plain.Contains(tag.Index)) continue;
                text.Append(html, at, tag.Index - at).Append(tag.Groups[1].Length > 0 ? "</div>" : "<div>");
                at = tag.Index + tag.Length;
            }
            return text.Append(html, at, html.Length - at).ToString();
        }

        private static bool IsLayout(Table table) =>
            table.Presentation || (!table.Headed && (table.Holds || table.Inside || table.Rows <= 1 || table.Widest <= 1));
    }
}
