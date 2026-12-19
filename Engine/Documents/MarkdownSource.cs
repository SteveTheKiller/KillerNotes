using System.Globalization;
using System.Text.RegularExpressions;

namespace KillerNotes.Documents
{
    /// <summary>A link in markdown source, in the line it is on.</summary>
    internal sealed record MarkdownLink(int Block, int Start, int Length, string Label, string Address);

    /// <summary>
    /// The format tools in a note that keeps markdown source: they type the signs. Services/MarkdownEditing.cs does
    /// the same in the RichTextBox. Each call is one undo step.
    /// </summary>
    internal static class MarkdownSource
    {
        private static string Line(NoteEditor editor, int block) => NoteInlines.Text(editor.Blocks[block].Node);

        private static IEnumerable<int> SelectedLines(NoteEditor editor) =>
            Enumerable.Range(editor.Start.Block, editor.LastSelected - editor.Start.Block + 1).Where(i => editor.Blocks[i].IsParagraph).ToList();

        private static void Retype(NoteEditor editor, int block, int from, int to, string text)
        {
            editor.Select(new(block, from), new(block, to));
            editor.Insert(text);
        }

        // ---- Signs around text ----

        /// <summary>Puts the sign on both sides of the selected part of every selected line, or takes it off.</summary>
        internal static void ToggleInline(NoteEditor editor, string sign)
        {
            if (editor.IsReadOnly) return;
            bool empty = !editor.HasSelection;
            var (start, end) = (editor.Start, editor.End);
            var lines = SelectedLines(editor);
            editor.Group(() =>
            {
                var last = end;
                foreach (int i in lines)
                {
                    int from = i == start.Block ? start.Offset : 0, to = i == end.Block ? end.Offset : editor.Blocks[i].Length;
                    string text = Line(editor, i).Substring(from, to - from);
                    if (!empty && text.Length == 0) continue;
                    string now = sign == "`" ? Code(text) : Toggled(text, sign);
                    Retype(editor, i, from, to, now);
                    last = new(i, from + now.Length);
                }
                if (empty) editor.MoveTo(new(start.Block, start.Offset + sign.Length)); else editor.Select(start, last);
            });
        }

        private static string Toggled(string text, string sign) =>
            text.Length >= sign.Length * 2 && text.StartsWith(sign, StringComparison.Ordinal) && text.EndsWith(sign, StringComparison.Ordinal)
                ? text.Substring(sign.Length, text.Length - sign.Length * 2) : sign + text + sign;

        // Code can hold backticks as long as the fence around it has more of them in a row.
        private static string Code(string text)
        {
            bool Ends(string with) => text.StartsWith(with, StringComparison.Ordinal) && text.EndsWith(with, StringComparison.Ordinal);
            var code = Regex.Match(text, @"^(`+)([\s\S]*?)\1$");
            if (code.Success)
            {
                text = code.Groups[2].Value;
                return Ends(" ") && text.Trim().Length > 0 ? text.Substring(1, text.Length - 2) : text;
            }
            string fence = new('`', Regex.Matches(text, "`+").Cast<Match>().Select(m => m.Length).DefaultIfEmpty(0).Max() + 1);
            string gap = text.StartsWith("`", StringComparison.Ordinal) || text.EndsWith("`", StringComparison.Ordinal) || (Ends(" ") && text.Trim().Length > 0) ? " " : "";
            return fence + gap + text + gap + fence;
        }

        // ---- Whole lines ----

        /// <summary>Rewrites every selected line. The caret keeps its distance from the end of its line.</summary>
        internal static void EachLine(NoteEditor editor, Func<string, string> change)
        {
            if (editor.IsReadOnly) return;
            int caret = editor.Caret.Block, fromEnd = editor.Blocks[caret].Length - editor.Caret.Offset;
            var lines = SelectedLines(editor);
            editor.Group(() =>
            {
                foreach (int i in lines)
                {
                    string line = Line(editor, i), now = change(line);
                    if (now != line) Retype(editor, i, 0, line.Length, now);
                }
                editor.MoveTo(new(caret, Math.Max(0, editor.Blocks[caret].Length - fromEnd)));
            });
        }

        /// <summary>Makes the selected lines a list, or takes the signs off when all of them have one.</summary>
        internal static void ToggleList(NoteEditor editor, bool numbered)
        {
            var sign = new Regex(numbered ? @"^[ \t]*\d+[.)]\s+" : @"^[ \t]*[-+*]\s+");
            bool remove = SelectedLines(editor).All(i => sign.IsMatch(Line(editor, i)));
            int number = 1;
            EachLine(editor, line =>
            {
                var old = Regex.Match(line, @"^([ \t]*)(?:[-+*]|\d+[.)])\s+");
                string indent = old.Success ? old.Groups[1].Value : Regex.Match(line, @"^[ \t]*").Value;
                string text = line.Substring(old.Success ? old.Length : indent.Length);
                return indent + (remove ? "" : numbered ? (number++).ToString(CultureInfo.InvariantCulture) + ". " : "- ") + text;
            });
        }

        /// <summary>Puts lines of their own under the caret's line, with an empty one before and after them.</summary>
        internal static void InsertBlock(NoteEditor editor, string source)
        {
            if (editor.IsReadOnly) return;
            int at = editor.Caret.Block;
            bool isEmpty = editor.Blocks[at].Length == 0;
            string gap = !isEmpty ? "\n\n" : at > 0 && editor.Blocks[at - 1].Length > 0 ? "\n" : "";
            editor.Group(() =>
            {
                editor.MoveTo(new(at, int.MaxValue));
                editor.Insert(gap + source + "\n\n");
            });
        }

        // ---- Links ----

        private static readonly Regex Links = new(@"(?<!!)\[(?<label>(?:\\.|[^\]\\\r\n])*)\]\((?<url><[^>\r\n]*>|[^()\r\n]*(?:\([^()\r\n]*\)[^()\r\n]*)*)\)");

        /// <summary>The link that holds all of the selection, or the caret. Null when there is none.</summary>
        internal static MarkdownLink? LinkAt(NoteEditor editor)
        {
            var (start, end) = (editor.Start, editor.End);
            if (start.Block != end.Block || !editor.Blocks[start.Block].IsParagraph) return null;
            foreach (Match match in Links.Matches(Line(editor, start.Block)))
                if (start.Offset >= match.Index && end.Offset <= match.Index + match.Length)
                    return new(start.Block, match.Index, match.Length, match.Groups["label"].Value, match.Groups["url"].Value.Trim('<', '>'));
            return null;
        }

        // ---- Checklists, in either kind of note ----

        /// <summary>Enter on a line with a checkbox: the next line gets an empty one, and a line with nothing but its
        /// box ends the list. False for any other line, which Enter breaks as it does everywhere.</summary>
        internal static bool ContinueChecklist(NoteEditor editor, bool markdown)
        {
            int at = editor.Caret.Block;
            if (editor.IsReadOnly || !editor.Blocks[at].IsParagraph || BoxLength(Line(editor, at), markdown) is not (> 0 and var box)) return false;
            if (Line(editor, at).Trim().Length <= box)
            {
                Retype(editor, at, 0, Math.Min(box, editor.Blocks[at].Length), "");
                return true;
            }
            editor.Group(() =>
            {
                editor.BreakParagraph();
                if (BoxLength(Line(editor, editor.Caret.Block), markdown) == 0) editor.Insert(markdown ? "- [ ] " : NoteEditor.EmptyBox + " ");
            });
            return true;
        }

        private static int BoxLength(string line, bool markdown)
        {
            if (markdown) return Regex.IsMatch(line, @"^- \[[ xX]\] ") ? 6 : 0;
            return line.Length == 0 || line[0] is not (NoteEditor.EmptyBox or NoteEditor.CheckedBox) ? 0 : line.Length > 1 && line[1] == ' ' ? 2 : 1;
        }
    }
}
