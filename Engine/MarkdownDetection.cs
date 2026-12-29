using System;
using System.Text.RegularExpressions;

namespace KillerNotes.Services
{
    /// <summary>Whether a note's text reads as markdown or HTML, for the badge and the preview.</summary>
    internal static class MarkdownDetection
    {
        private const string Tags = "html|head|body|title|div|p|span|h[1-6]|ul|ol|li|table|thead|tbody|tfoot|tr|th|td|a|b|strong|i|em|u|s|del|strike|ins|cite|var|sub|sup|kbd|samp|tt|blockquote|pre|code|br|hr|img|input|section|article|header|footer|main|nav|aside|figure|figcaption|dl|dt|dd|details|summary|style|script|iframe|object|embed|svg|math|button|textarea|select";
        internal static readonly Regex HtmlTag = new(@"^</?(?:" + Tags + @")(?=\s|/?>)", RegexOptions.IgnoreCase);
        internal static readonly Regex Tokens = new(
            @"(?m)^ {0,3}(?<fence>`{3,}|~{3,})[^\r\n]*\r?\n[\s\S]*?^ {0,3}\k<fence>[^\r\n]*$|(?<ticks>`+)[^`]*(?:`(?!\k<ticks>)[^`]*)*\k<ticks>|</?[a-zA-Z][a-zA-Z0-9]*(?:\s[^<>]*)?/?>");

        internal static bool HasHtml(string source)
        {
            foreach (Match token in Tokens.Matches(source))
                if (HtmlTag.IsMatch(token.Value)) return true;
            return false;
        }

        // Lists alone are ordinary plain-text checklists. Require a strong source signal.
        private static readonly Regex Strong = new(@"(?m)^#{1,6}\s|\[[^\]]+\]\([^)]+\)|\*\*[^*]+\*\*|^>\s|^\|.+\|\s*$");

        /// <summary>The list asks this about every note each time it is read, so the regexes, which take most of its
        /// time, only see a text with the characters they need.</summary>
        internal static bool IsMarkdown(string source)
        {
            bool fence = source.IndexOf("```", StringComparison.Ordinal) >= 0;
            if (!fence && source.IndexOfAny(['#', '>', '|']) < 0 && source.IndexOf("**", StringComparison.Ordinal) < 0 &&
                source.IndexOf("](", StringComparison.Ordinal) < 0) return false;
            return (fence || Strong.IsMatch(source)) && !(source.IndexOf('<') >= 0 && HasHtml(source));
        }
    }
}
