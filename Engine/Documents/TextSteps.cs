using System.Globalization;

namespace KillerNotes.Documents
{
    /// <summary>
    /// What counts as one character to somebody using the arrow keys. An emoji made of several parts
    /// is one, and so is a letter with its accents. .NET Framework and .NET disagree on emoji, so the
    /// joining is done here and is the same everywhere.
    /// </summary>
    internal static class TextSteps
    {
        private const char Joiner = '‍';

        internal static int Next(string text, int at)
        {
            if (at >= text.Length) return text.Length;
            int end = Element(text, at);
            while (end < text.Length)
            {
                bool flag = IsFlagLetter(text, at) && end - at == 2 && IsFlagLetter(text, end);
                if (text[end - 1] == Joiner || flag) end = Element(text, end);
                else if (Extends(text, end)) end += char.IsSurrogatePair(text, end) ? 2 : 1;
                else break;
            }
            return end;
        }

        internal static int Previous(string text, int at)
        {
            // Steps forward from a place that is surely a boundary: the end of the last plain character.
            int from = Math.Min(at, text.Length) - 1;
            while (from > 0 && !(text[from] < 0x300 && text[from - 1] < 0x300)) from--;
            from = Math.Max(0, from);
            for (int next; (next = Next(text, from)) < at; from = next) { }
            return from;
        }

        /// <summary>Where Backspace deletes to: a whole emoji, but only the last mark of a letter that
        /// carries several, so one wrong accent does not cost the letter.</summary>
        internal static int Backspace(string text, int at)
        {
            int start = Previous(text, at);
            for (int i = start; i < at; i++)
                if (text[i] == Joiner || text[i] == '️' || char.IsSurrogate(text[i])) return start;
            return text[at - 1] == '\n' ? start : at - 1;
        }

        // A letter with its combining marks, or one surrogate pair.
        private static int Element(string text, int at)
        {
            int end = at + (char.IsSurrogatePair(text, at) ? 2 : 1);
            while (end < text.Length && CharUnicodeInfo.GetUnicodeCategory(text, end) is
                UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark)
                end += char.IsSurrogatePair(text, end) ? 2 : 1;
            return end;
        }

        private static bool Extends(string text, int at) => text[at] == Joiner || text[at] == '️' ||
            (char.IsSurrogatePair(text, at) && char.ConvertToUtf32(text, at) is >= 0x1F3FB and <= 0x1F3FF or >= 0xE0020 and <= 0xE007F);

        private static bool IsFlagLetter(string text, int at) =>
            at >= 0 && char.IsSurrogatePair(text, at) && char.ConvertToUtf32(text, at) is >= 0x1F1E6 and <= 0x1F1FF;
    }
}
