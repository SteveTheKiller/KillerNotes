using System.Collections.Concurrent;

namespace KillerNotes.Spelling
{
    /// <summary>Finds the misspelled words of a line. It leaves the same things alone as the checker in Windows does:
    /// words in capitals or with digits, and addresses.</summary>
    internal sealed class SpellingChecker(IReadOnlyList<SpellingDictionary> dictionaries)
    {
        private const int MostKept = 50_000;
        private readonly ConcurrentDictionary<string, bool> _known = new(StringComparer.Ordinal);

        internal List<(int Start, int Length)> Misspelled(string text)
        {
            var found = new List<(int, int)>();
            if (dictionaries.Count == 0) return found;
            for (int at = 0; at < text.Length;)
            {
                if (IsGap(text[at])) { at++; continue; }
                int end = at;
                while (end < text.Length && !IsGap(text[end])) end++;
                if (!IsAddress(text.AsSpan(at, end - at))) Words(text, at, end, found);
                at = end;
            }
            return found;
        }

        private static bool IsGap(char c) => char.IsWhiteSpace(c) || c == '\uFFFC';

        private static bool IsAddress(ReadOnlySpan<char> text)
        {
            text = text.TrimStart("(\"'[<");
            return text.Contains('@') || text.Contains("://", StringComparison.Ordinal) || text.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                || text.Contains('\\') || (text.Length > 1 && text[0] == '#' && char.IsLetter(text[1]));
        }

        private static bool IsJoint(char c) => c is '\'' or '\u2019' or '-';

        private static bool IsInWord(char c) => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is
            System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.Surrogate
            || c is '\u200C' or '\u200D';   // join letters in Persian and Hindi

        private void Words(string text, int at, int to, List<(int, int)> found)
        {
            while (at < to)
            {
                if (!IsInWord(text[at])) { at++; continue; }
                int end = at;
                // An apostrophe or a hyphen belongs to the word when there is more of it behind.
                while (end < to && (IsInWord(text[end]) || (IsJoint(text[end]) && end + 1 < to && IsInWord(text[end + 1])))) end++;
                if (!IsRight(text[at..end]))
                {
                    // Of words with hyphens only the wrong ones are marked.
                    for (int part = at; part < end;)
                    {
                        int hyphen = text.IndexOf('-', part, end - part);
                        if (hyphen < 0) hyphen = end;
                        if (hyphen > part && !IsRight(text[part..hyphen])) found.Add((part, hyphen - part));
                        part = hyphen + 1;
                    }
                }
                at = end;
            }
        }

        private bool IsRight(string word)
        {
            if (word.Length < 2 || word.Any(char.IsDigit) || (word.Any(char.IsUpper) && !word.Any(char.IsLower))) return true;
            if (_known.TryGetValue(word, out bool right)) return right;
            var able = dictionaries.Where(d => d.Covers(word)).ToList();
            right = able.Count == 0 || able.Exists(d => d.IsRight(word));
            if (_known.Count > MostKept) _known.Clear();
            _known[word] = right;
            return right;
        }
    }
}
