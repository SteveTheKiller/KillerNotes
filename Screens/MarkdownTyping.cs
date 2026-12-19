using KillerNotes.Documents;

namespace KillerNotes.Screens
{
    /// <summary>The format bar in a markdown note: it types the signs. The phone and the Linux app share it.</summary>
    internal static class MarkdownTyping
    {
        internal static void Around(NoteEditor editor, string sign)
        {
            if (!editor.HasSelection)
            {
                editor.Insert(sign + sign);
                editor.MoveTo(new(editor.Caret.Block, editor.Caret.Offset - sign.Length));
                return;
            }
            if (editor.Start.Block != editor.End.Block) return;
            var (start, end) = (editor.Start, editor.End);
            string line = NoteInlines.Text(editor.Blocks[start.Block].Node), text = line[start.Offset..end.Offset];
            bool isMarked = text.Length > 2 * sign.Length && text.StartsWith(sign, StringComparison.Ordinal) && text.EndsWith(sign, StringComparison.Ordinal);
            string now = isMarked ? text[sign.Length..^sign.Length] : sign + text + sign;
            editor.Insert(now);
            editor.Select(start, new(start.Block, start.Offset + now.Length));
        }

        internal static void Link(NoteEditor editor, string address)
        {
            string text = editor.HasSelection && editor.Start.Block == editor.End.Block
                ? NoteInlines.Text(editor.Blocks[editor.Start.Block].Node)[editor.Start.Offset..editor.End.Offset] : address;
            if (editor.Start.Block == editor.End.Block) editor.Insert($"[{text}]({address})");
        }

        internal static void Before(NoteEditor editor, string sign) => EachLine(editor, line => line.StartsWith(sign, StringComparison.Ordinal) ? line[sign.Length..] : sign + line);

        internal static void Heading(NoteEditor editor) => EachLine(editor, line =>
        {
            int level = line.TakeWhile(c => c == '#').Count();
            string text = line[level..].TrimStart();
            return level >= 3 ? text : new string('#', level + 1) + " " + text;
        });

        /// <summary>Rewrites every selected line as one undo step. The caret keeps its distance from the line's end.</summary>
        internal static void EachLine(NoteEditor editor, Func<string, string> change)
        {
            int first = editor.Start.Block, last = editor.LastSelected;
            int fromEnd = editor.Blocks[editor.Caret.Block].Length - editor.Caret.Offset, caret = editor.Caret.Block;
            editor.Group(() =>
            {
                for (int i = first; i <= last; i++)
                {
                    if (!editor.Blocks[i].IsParagraph) continue;
                    string line = NoteInlines.Text(editor.Blocks[i].Node), now = change(line);
                    editor.Select(new(i, 0), new(i, line.Length));
                    if (now.Length == 0) editor.DeleteSelection(); else editor.Insert(now);
                }
                editor.MoveTo(new(caret, Math.Max(0, editor.Blocks[caret].Length - fromEnd)));
            });
        }
    }
}
