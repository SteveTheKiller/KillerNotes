using System.Text;
using System.Xml.Linq;

namespace KillerNotes.Documents
{
    /// <summary>
    /// The content of one paragraph as a row of positions. A character is one position wide, and so
    /// is anything that is not text: a line break, a picture, a floated picture. Spans and links add
    /// nothing of their own.
    /// </summary>
    internal static class NoteInlines
    {
        /// <summary>Stands for anything that is not text in what Text returns.</summary>
        internal const char Object = '￼';

        internal static bool IsSpan(NodeKind kind) => kind is NodeKind.Span or NodeKind.Bold or NodeKind.Italic or
            NodeKind.Underline or NodeKind.Hyperlink;

        internal static int Length(NoteNode node) =>
            node.Kind == NodeKind.Run ? node.Text.Length :
            node.Kind == NodeKind.Paragraph || IsSpan(node.Kind) ? Length(node.Children) : 1;

        internal static int Length(IReadOnlyList<NoteNode> nodes)
        {
            int length = 0;
            for (int i = 0; i < nodes.Count; i++) length += Length(nodes[i]);
            return length;
        }

        /// <summary>One character for each position.</summary>
        internal static string Text(NoteNode paragraph)
        {
            var text = new StringBuilder();
            void Walk(NoteNode node)
            {
                if (node.Kind == NodeKind.Run) text.Append(node.Text);
                else if (node.Kind == NodeKind.Paragraph || IsSpan(node.Kind)) foreach (var child in node.Children) Walk(child);
                else text.Append(Object);
            }
            Walk(paragraph);
            return text.ToString();
        }

        /// <summary>Cuts a row in two. A span or link that straddles the cut continues on both sides.</summary>
        internal static (List<NoteNode> Before, List<NoteNode> After) Split(IReadOnlyList<NoteNode> nodes, int at)
        {
            List<NoteNode> before = [], after = [];
            int start = 0;
            foreach (var node in nodes)
            {
                int end = start + Length(node);
                if (end <= at) before.Add(node);
                else if (start >= at) after.Add(node);
                else if (node.Kind == NodeKind.Run)
                {
                    before.Add(node.WithText(node.Text.Substring(0, at - start)));
                    after.Add(node.WithText(node.Text.Substring(at - start)));
                }
                else
                {
                    var (left, right) = Split(node.Children, at - start);
                    before.Add(node.WithChildren(left));
                    after.Add(node.WithChildren(right));
                }
                start = end;
            }
            return (before, after);
        }

        internal static List<NoteNode> Slice(IReadOnlyList<NoteNode> nodes, int from, int to) =>
            Split(Split(nodes, to).Before, from).After;

        /// <summary>Puts rows end to end. Runs that meet with the same formatting become one, and an
        /// empty run stays only when there is nothing else to hold its formatting.</summary>
        internal static List<NoteNode> Join(params IReadOnlyList<NoteNode>[] rows)
        {
            var joined = new List<NoteNode>();
            foreach (var node in rows.SelectMany(r => r))
            {
                if (joined.Count > 0)
                {
                    var last = joined[joined.Count - 1];
                    if (IsEmptyRun(node)) continue;
                    if (IsEmptyRun(last)) joined.RemoveAt(joined.Count - 1);
                    else if (last.Kind == NodeKind.Run && node.Kind == NodeKind.Run && SameFormat(last, node))
                    {
                        joined[joined.Count - 1] = last.WithText(last.Text + node.Text);
                        continue;
                    }
                    else if (IsSpan(last.Kind) && last.Kind == node.Kind && SameFormat(last, node))
                    {
                        joined[joined.Count - 1] = last.WithChildren(Join(last.Children, node.Children));   // a span or link cut in two
                        continue;
                    }
                }
                joined.Add(node);
            }
            return joined;
        }

        private static bool IsEmptyRun(NoteNode node) => node.Kind == NodeKind.Run && node.Text.Length == 0;

        internal static bool SameFormat(NoteNode a, NoteNode b)
        {
            if (ReferenceEquals(a.Attributes, b.Attributes) && ReferenceEquals(a.Properties, b.Properties)) return true;
            return a.Attributes.Count == b.Attributes.Count && a.Properties.Count == b.Properties.Count &&
                a.Attributes.All(x => b.Attributes.Contains(x)) &&
                a.Properties.Zip(b.Properties, (x, y) => XNode.DeepEquals(x.Element, y.Element)).All(same => same);
        }

        /// <summary>Puts text in. It takes the formatting of the character before it, or of the one
        /// after it at the start. Text typed at either edge of a link stays outside the link.</summary>
        internal static List<NoteNode> Insert(IReadOnlyList<NoteNode> nodes, int at, string text)
        {
            if (nodes.Count == 0) return [NoteNode.Run(text)];
            var result = nodes.ToList();
            int start = 0, i = 0;
            // The node holding the character before the caret, or the first one.
            while (i < nodes.Count - 1 && start + Length(nodes[i]) < at) start += Length(nodes[i++]);
            var node = nodes[i];
            int inside = at - start, length = Length(node);

            if (node.Kind == NodeKind.Run) result[i] = node.WithText(node.Text.Insert(inside, text));
            else if (node.Kind == NodeKind.Hyperlink && (inside == 0 || inside == length))
            {
                if (inside > 0 && i + 1 < nodes.Count && nodes[i + 1].Kind == NodeKind.Run)
                    result[i + 1] = nodes[i + 1].WithText(text + nodes[i + 1].Text);
                else result.Insert(inside == 0 ? i : i + 1, Runs(node).LastOrDefault() is { } run
                    ? run.WithText(text).With("Foreground", null).With("TextDecorations", null) : NoteNode.Run(text));
            }
            else if (IsSpan(node.Kind)) result[i] = node.WithChildren(Insert(node.Children, inside, text));
            else
            {
                // Beside a line break or a picture.
                int next = inside == 0 ? i : i + 1;
                if (next < nodes.Count && nodes[next].Kind == NodeKind.Run) result[next] = nodes[next].WithText(text + nodes[next].Text);
                else result.Insert(next, (Runs(nodes.Take(i)).LastOrDefault() ?? NoteNode.Run("")).WithText(text));
            }
            return result;
        }

        /// <summary>Puts a run with formatting of its own in. It stays in a link it is put into the middle of, and
        /// cuts any other span in two, whose formatting it may not want.</summary>
        internal static List<NoteNode> InsertRun(IReadOnlyList<NoteNode> nodes, int at, NoteNode run)
        {
            for (int i = 0, start = 0, length; i < nodes.Count; i++, start += length)
            {
                length = Length(nodes[i]);
                if (nodes[i].Kind == NodeKind.Hyperlink && at > start && at < start + length)
                    return [.. nodes.Take(i), nodes[i].WithChildren(InsertRun(nodes[i].Children, at - start, run)), .. nodes.Skip(i + 1)];
            }
            var (before, after) = Split(nodes, at);
            return Join(before, [run], after);
        }

        /// <summary>Every run in a row, however deep in spans.</summary>
        internal static IEnumerable<NoteNode> Runs(IEnumerable<NoteNode> nodes) => nodes.SelectMany(Runs);

        internal static IEnumerable<NoteNode> Runs(NoteNode node) =>
            node.Kind == NodeKind.Run ? [node] :
            node.Kind == NodeKind.Paragraph || IsSpan(node.Kind) ? Runs(node.Children) : [];
    }
}
