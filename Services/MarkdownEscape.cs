using System;
using System.Linq;
using System.Text;

namespace KillerNotes.Services
{
    /// <summary>Keeps plain words plain when they are written as markdown. Used by the writer for the
    /// Windows editor's documents (MarkdownConvert.cs) and by the one for stored notes (NoteMarkdown.cs).</summary>
    internal static class MarkdownEscape
    {
        // Escapes only what would turn this text into markdown it was not. A backslash stays
        // literal unless ASCII punctuation follows it, a run of * or _ is escaped only where it
        // can open or close emphasis, and [ only when a ] follows it. Escaping every special
        // character turned rules like "Sign-off: ____" into a wall of backslashes. A [[wiki link]]
        // is written as typed, because an escaped one is no longer a link to the readers that
        // follow them and to the vault export, which rewrites them.
        internal static string Text(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '[' && WikiLinkEnd(s, i) is int wikiEnd and > 0)
                {
                    sb.Append(s, i, wikiEnd - i);
                    i = wikiEnd - 1;
                    continue;
                }
                if (c is '*' or '_')
                {
                    int end = i;
                    while (end < s.Length && s[end] == c) end++;
                    bool openBefore = i == 0 || char.IsWhiteSpace(s[i - 1]) || char.IsPunctuation(s[i - 1]);
                    bool openAfter = end == s.Length || char.IsWhiteSpace(s[end]) || char.IsPunctuation(s[end]);
                    // * can make emphasis inside a word; _ only at a word edge.
                    bool live = c == '*'
                        ? !(i == 0 || char.IsWhiteSpace(s[i - 1])) || !(end == s.Length || char.IsWhiteSpace(s[end]))
                        : openBefore != openAfter;
                    for (int k = i; k < end; k++) { if (live) sb.Append('\\'); sb.Append(c); }
                    i = end - 1;
                    continue;
                }
                if (c == '`'
                    || (c == '[' && s.IndexOf(']', i + 1) >= 0)
                    || (c == '\\' && i + 1 < s.Length && s[i + 1] < 128
                        && (char.IsPunctuation(s[i + 1]) || char.IsSymbol(s[i + 1]))))
                    sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }

        // Escapes a marker that would turn a plain line into a heading, list item, quote or rule
        // when it is read back: "# 3 tickets", "- x", "> x", "1. x", "---". Only the first
        // character needs it, and only when the rest of the line makes it a marker.
        internal static string LineStart(string line)
        {
            int i = 0;
            while (i < line.Length && line[i] == ' ') i++;
            if (i >= line.Length) return line;
            string rest = line.Substring(i);
            bool spaceAfter(int at) => at >= rest.Length || rest[at] is ' ' or '\t';
            char c = rest[0];
            bool marker = c switch
            {
                '#' => spaceAfter(rest.TakeWhile(ch => ch == '#').Count()),
                '>' => true,
                '-' or '+' or '*' or '_' or '=' => spaceAfter(1) || IsRule(rest),
                _ => false,
            };
            if (!marker && char.IsDigit(c))
            {
                int d = 0;
                while (d < rest.Length && d < 9 && char.IsDigit(rest[d])) d++;
                if (d < rest.Length && rest[d] is '.' or ')' && spaceAfter(d + 1))
                    return line.Substring(0, i) + rest.Substring(0, d) + "\\" + rest.Substring(d);
            }
            return marker ? line.Substring(0, i) + "\\" + rest : line;
        }

        private static bool IsRule(string s)
        {
            string t = s.Replace(" ", "").Replace("\t", "");
            return t.Length >= 3 && t.All(ch => ch == t[0]);
        }

        // The end of a [[target]] or [[target|label]] that starts at i, or -1. The same shape
        // WikiLinks indexes: no brackets or line breaks inside, and a bounded length.
        private static int WikiLinkEnd(string s, int i)
        {
            if (i + 1 >= s.Length || s[i + 1] != '[') return -1;
            int j = i + 2;
            while (j < s.Length && j - i - 2 <= 200 && s[j] is not ('[' or ']' or '\r' or '\n')) j++;
            int length = j - i - 2;
            return length is >= 1 and <= 200 && j + 1 < s.Length && s[j] == ']' && s[j + 1] == ']' ? j + 2 : -1;
        }

        /// <summary>The destination to write for an allowed link: the string the note holds, or the
        /// escaped form when that has a space or angle bracket, which ends a destination early
        /// (Uri.ToString gives the display form). Null when the app would not open the target.</summary>
        internal static string? LinkHref(Uri? uri)
        {
            if (LinkPolicy.AllowedHref(uri) is not string escaped) return null;
            string original = uri!.OriginalString;
            return original.Length > 0 && !original.Any(c => char.IsWhiteSpace(c) || c is '<' or '>') ? original : escaped;
        }
    }
}
