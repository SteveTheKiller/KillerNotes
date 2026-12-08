using System.Collections.Generic;
using System.Windows;

namespace KillerNotes.Services
{
    /// <summary>
    /// Which way a piece of the user's own text reads. A note, a title or a line of Markdown is
    /// content, not interface: an English line keeps reading left to right in an Arabic interface,
    /// and a Hebrew line reads right to left in an English one. The first letter decides, as the
    /// Unicode bidi algorithm's first-strong rule does; digits, punctuation, symbols and Markdown
    /// markers say nothing. The interface direction itself is LayoutDirection.cs.
    /// </summary>
    internal static class TextDirection
    {
        // Explicit embeddings. WPF's text engine predates the Unicode isolates, but honors these.
        private const char LeftToRightEmbedding = '‪', RightToLeftEmbedding = '‫', PopDirectional = '‬';

        /// <summary>The direction of the first letter in <paramref name="text"/>, or null when it has none.</summary>
        internal static FlowDirection? Of(string? text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (char c in text!)
            {
                if (!char.IsLetter(c)) continue;
                return IsRightToLeftScript(c) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            }
            return null;
        }

        /// <summary>Each line's direction: its own first letter's, else the line above it, else
        /// <paramref name="fallback"/> (the interface's, so a fresh note in an Arabic interface
        /// starts on the right).</summary>
        internal static FlowDirection[] Resolve(IReadOnlyList<string?> lines, FlowDirection fallback)
            => Resolve(lines, null, fallback);

        /// <summary>As above, except that a <paramref name="pinned"/> line (code) reads left to right
        /// whatever it holds and does not decide the lines after it.</summary>
        internal static FlowDirection[] Resolve(IReadOnlyList<string?> lines, IReadOnlyList<bool>? pinned, FlowDirection fallback)
        {
            var result = new FlowDirection[lines.Count];
            FlowDirection carried = fallback;
            for (int i = 0; i < lines.Count; i++)
            {
                if (pinned != null && pinned[i]) { result[i] = FlowDirection.LeftToRight; continue; }
                carried = Of(lines[i]) ?? carried;
                result[i] = carried;
            }
            return result;
        }

        /// <summary>Which Markdown lines are code: a ``` or ~~~ fence line and everything up to the
        /// fence that closes it. An unclosed fence runs to the end, as Markdown renders it.</summary>
        internal static bool[] MarkdownFences(IReadOnlyList<string?> lines)
        {
            var result = new bool[lines.Count];
            string? open = null;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = (lines[i] ?? "").TrimStart();
                string? fence = line.StartsWith("```", System.StringComparison.Ordinal) ? "```"
                    : line.StartsWith("~~~", System.StringComparison.Ordinal) ? "~~~" : null;
                if (open == null)
                {
                    if (fence != null) { open = fence; result[i] = true; }
                }
                else
                {
                    result[i] = true;
                    if (fence == open) open = null;
                }
            }
            return result;
        }

        /// <summary><paramref name="text"/> wrapped so it reads in its own direction inside a line
        /// laid out the other way (<paramref name="line"/>): the line keeps its alignment and the text
        /// its order. Text that already reads the line's way, or has no letter, comes back as it is.</summary>
        internal static string Isolate(string? text, FlowDirection line)
        {
            if (Of(text) is not { } direction || direction == line) return text ?? "";
            char open = direction == FlowDirection.RightToLeft ? RightToLeftEmbedding : LeftToRightEmbedding;
            return open + text + PopDirectional;
        }

        // The right-to-left blocks: Hebrew, Arabic (with Persian and Urdu letters), Syriac, Thaana,
        // NKo, Samaritan, Mandaic, Arabic Extended and the Hebrew and Arabic presentation forms.
        private static bool IsRightToLeftScript(char c) =>
            (c >= '֐' && c <= 'ࣿ') || (c >= 'יִ' && c <= '﷿') || (c >= 'ﹰ' && c <= '﻿');
    }
}
