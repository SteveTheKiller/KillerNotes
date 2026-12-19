using System.Globalization;
using KillerNotes.Documents;
using KillerNotes.Services;
using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace KillerNotes.Screens
{
    using Inline = Markdig.Syntax.Inlines.Inline;   // in here, where it wins over the Linux app's own Inline

    /// <summary>
    /// Markdown as the note it describes, only to be looked at. It is read by the same rules as in the
    /// Windows app (Services/MarkdownConvert.cs): HTML stays text, pictures are named and never fetched,
    /// and only links that may be opened are links.
    /// </summary>
    internal static class MarkdownView
    {
        private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().DisableHtml().Build();

        // Heading sizes as multiples of the body's, as in Services/Headings.cs.
        private static readonly double[] Scale = [1.85, 1.55, 1.32, 1.16, 1.06, 1.0];

        private const string Under = "0,0,0,8", Line = "#60808080", Ground = "#30808080", CodeFont = "Consolas";
        private const double Step = 24;   // how far each level of a checklist is moved in

        private static readonly (string, string)[] Plain = [];

        /// <param name="toKeep">For a note that is stored, not only looked at: code is then one paragraph, as the
        /// Windows app stores it.</param>
        internal static NoteNode ToNote(string markdown, bool toKeep = false)
        {
            List<NoteNode> blocks;
            try { blocks = [.. Markdown.Parse(markdown, Pipeline).SelectMany(Blocks)]; }
            // Such as quotes in quotes a few hundred times. The words are still there to read.
            catch (Exception ex) when (ex is not OutOfMemoryException) { blocks = [Lines(markdown.ReplaceLineEndings("\n").Split('\n'))]; }
            if (blocks.Count == 0) blocks.Add(NoteNode.Paragraph());
            return NoteNode.Create(NodeKind.Section, [.. toKeep ? blocks.Select(Kept) : blocks]);
        }

        private static NoteNode Kept(NoteNode block) =>
            block.Kind == NodeKind.Paragraph ? block :
            block.Kind == NodeKind.Section && block["Background"] == Ground ? block.Children[0].With("Padding", "8,6,8,6").With("Margin", Under) :
            block.WithChildren([.. block.Children.Select(Kept)]);

        private static string Size(double scale) => Math.Round(NoteEditor.BodySize * scale, 2).ToString(CultureInfo.InvariantCulture);

        private static NoteNode Lines(IEnumerable<string> lines) =>
            NoteNode.Paragraph([.. lines.SelectMany((line, i) => i == 0 ? new[] { NoteNode.Run(line) } : [NoteNode.Create(NodeKind.LineBreak), NoteNode.Run(line)])]);

        // ---- Blocks ----

        private static IEnumerable<NoteNode> Blocks(Block block)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    return [Paragraph(heading).With("FontSize", Size(Scale[Math.Clamp(heading.Level, 1, 6) - 1])).With("FontWeight", "Bold").With("Margin", heading.Level == 1 ? "0,2,0,4" : "0,8,0,4")];
                case CodeBlock code:
                    var text = Lines(code.Lines.Lines.Take(code.Lines.Count).Select(line => line.Slice.ToString())).With("FontFamily", CodeFont).With("FontSize", Size(0.95));
                    return [NoteNode.Create(NodeKind.Section, text).With("Background", Ground).With("Padding", "8,6,8,6").With("Margin", Under)];
                case QuoteBlock quote:
                    return [NoteNode.Create(NodeKind.Section, Inside(quote)).With("BorderThickness", "3,0,0,0").With("BorderBrush", Line).With("Padding", "10,0,0,0").With("Margin", Under)];
                case ListBlock list when IsChecklist(list):
                    return Checks(list, 0);
                case ListBlock list:
                    var items = NoteNode.Create(NodeKind.List, [.. list.OfType<ListItemBlock>().Select(item => NoteNode.Create(NodeKind.ListItem, Inside(item)))]);
                    items = items.With("MarkerStyle", list.IsOrdered ? "Decimal" : "Disc");
                    return [list.IsOrdered && int.TryParse(list.OrderedStart, NumberStyles.None, CultureInfo.InvariantCulture, out int start) && start > 1
                        ? items.With("StartIndex", start.ToString(CultureInfo.InvariantCulture)) : items];
                case ThematicBreakBlock:
                    return [NoteNode.Paragraph().With("FontSize", "2").With("Margin", "0,4,0,12").With("BorderThickness", "0,0,0,1").With("BorderBrush", Line)];
                case Table table:
                    var rows = NoteNode.Create(NodeKind.TableRowGroup, [.. table.OfType<TableRow>().Select(Row)]);
                    return [NoteNode.Create(NodeKind.Table, rows).With("CellSpacing", "0").With("Margin", Under).With("BorderBrush", Line).With("BorderThickness", "1,1,0,0")];
                case ContainerBlock others:
                    return others.SelectMany(Blocks);
                case LeafBlock { Inline: not null } leaf:
                    return [Paragraph(leaf).With("Margin", Under)];
                default:
                    return [];
            }
        }

        private static NoteNode[] Inside(ContainerBlock holder) => holder.SelectMany(Blocks).ToArray() is { Length: > 0 } blocks ? blocks : [NoteNode.Paragraph()];

        private static NoteNode Row(TableRow row) => NoteNode.Create(NodeKind.TableRow, [.. row.OfType<TableCell>().Select(cell =>
            NoteNode.Create(NodeKind.TableCell, [.. Inside(cell).Select(block => block.With("Margin", "0"))])
                .With("BorderBrush", Line).With("BorderThickness", "0,0,1,1").With("Padding", "8,3,8,3").With("FontWeight", row.IsHeader ? "Bold" : null))]);

        /// <summary>The lines of a checklist open with a box, as in a note, and not with a bullet too.</summary>
        private static IEnumerable<NoteNode> Checks(ListBlock list, int level)
        {
            foreach (var part in list.OfType<ListItemBlock>().SelectMany(item => item))
                if (part is ListBlock nested && IsChecklist(nested)) foreach (var line in Checks(nested, level + 1)) yield return line;
                else foreach (var block in Blocks(part))
                    yield return level > 0 && block.Kind == NodeKind.Paragraph ? block.With("Margin", FormattableString.Invariant($"{level * Step},0,0,8")) : block;
        }

        private static bool IsChecklist(ListBlock list) => list.Count > 0 && list.All(item => item is ListItemBlock { Count: > 0 } one && one[0] is LeafBlock { Inline.FirstChild: TaskList });

        // ---- What is in a line ----

        private static NoteNode Paragraph(LeafBlock leaf) => NoteNode.Paragraph(leaf.Inline == null ? [] : [.. leaf.Inline.SelectMany(inline => Inlines(inline, Plain))]);

        /// <param name="look">The formatting around it, which every run has to say itself.</param>
        private static IEnumerable<NoteNode> Inlines(Inline inline, (string Name, string Value)[] look)
        {
            NoteNode Run(string text) => look.Aggregate(NoteNode.Run(text), (run, one) => run.With(one.Name, one.Value));
            switch (inline)
            {
                case LiteralInline literal: return [Run(literal.Content.ToString())];
                case TaskList box: return [Run((box.Checked ? NoteEditor.CheckedBox : NoteEditor.EmptyBox).ToString())];
                case CodeInline code: return [Run(code.Content).With("FontFamily", CodeFont)];
                case HtmlEntityInline entity: return [Run(entity.Transcoded.ToString())];
                case MathInline math: return [Run(new string(math.Delimiter, math.DelimiterCount) + math.Content + new string(math.Delimiter, math.DelimiterCount))];
                case FootnoteLink footnote: return footnote.IsBackLink ? [] : [Run($"[{footnote.Footnote.Order}]")];
                case LineBreakInline end: return [end.IsHard ? NoteNode.Create(NodeKind.LineBreak) : Run(" ")];
                case AutolinkInline address: return Link((address.IsEmail ? "mailto:" : "") + address.Url, [Run(address.Url)]);
                case LinkInline { IsImage: true } picture:
                    string words = string.Concat(picture.SelectMany(one => Inlines(one, Plain)).Select(run => run.Text));
                    return [Run($"[{(words.Length > 0 ? words : "image")}] ({picture.Url})")];
                case LinkInline link:
                    var inner = link.SelectMany(one => Inlines(one, look)).ToArray();
                    return Link(link.Url, inner.Length > 0 ? inner : [Run(link.Url ?? "")]);
                case EmphasisInline emphasis:
                    (string, string)[]? more = (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
                    {
                        ('~', 2) => [("TextDecorations", "Strikethrough")],
                        ('*' or '_', 1) => [("FontStyle", "Italic")],
                        ('*' or '_', 2) => [("FontWeight", "Bold")],
                        ('*' or '_', _) => [("FontWeight", "Bold"), ("FontStyle", "Italic")],
                        _ => null,
                    };
                    if (more != null) return emphasis.SelectMany(one => Inlines(one, [.. look, .. more]));
                    // Raised, lowered and marked text has no look in a note, so it stays as it was written.
                    var marker = Run(new string(emphasis.DelimiterChar, emphasis.DelimiterCount));
                    return [marker, .. emphasis.SelectMany(one => Inlines(one, look)), marker];
                case ContainerInline others: return others.SelectMany(one => Inlines(one, look));
                default: return [];
            }
        }

        private static IEnumerable<NoteNode> Link(string? address, NoteNode[] words) =>
            LinkPolicy.AllowedHref(Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null) is { } href
                ? [NoteNode.Create(NodeKind.Hyperlink, words).With("NavigateUri", href)] : words;
    }
}
