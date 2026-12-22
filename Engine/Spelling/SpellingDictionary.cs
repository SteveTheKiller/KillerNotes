using System.Collections;
using System.Globalization;
using System.Text;

namespace KillerNotes.Spelling
{
    /// <summary>
    /// A spelling dictionary in the format of Hunspell, which is what Linux systems keep theirs in: a list of words
    /// (.dic) and the endings, beginnings and joins they can take (.aff). It says whether a word is right.
    ///
    /// The word list stays in memory as the bytes of its file, with a table of where each word starts. The largest have
    /// more than a million words, and a string for each would take many times the size of the file.
    /// </summary>
    internal sealed class SpellingDictionary
    {
        private readonly byte[] _words;
        private readonly int[] _places;   // an open hash table of line starts in _words, each plus one
        private readonly SpellingRules _rules;
        private readonly BitArray _letters = new(char.MaxValue + 1);

        internal static SpellingDictionary Load(string rulesFile, string wordsFile) =>
            new(SpellingRules.Read(File.ReadAllBytes(rulesFile)), File.ReadAllBytes(wordsFile));

        private SpellingDictionary(SpellingRules rules, byte[] words)
        {
            _rules = rules;
            if (rules.Ignored.Length > 0) words = rules.Encoding.GetBytes(rules.WithoutIgnored(rules.Encoding.GetString(words)));
            _words = words;
            int lines = words.AsSpan().Count((byte)'\n') + 1, size = 16;
            while (size < lines * 2L) size *= 2;
            _places = new int[size];
            var seen = new bool[256];   // of an encoding with one byte for each letter
            bool utf8 = rules.Encoding is UTF8Encoding;
            // The first line is how many words there are.
            for (int at = NextLine(0); at < words.Length; at = NextLine(at))
            {
                var word = WordAt(at);
                if (word.Length == 0) continue;
                uint slot = Hash(word);
                while (_places[slot & (size - 1)] != 0) slot++;
                _places[slot & (size - 1)] = at + 1;
                for (int i = 0; i < word.Length;)
                {
                    if (!utf8 || word[i] < 0x80) { seen[word[i++]] = true; continue; }
                    Rune.DecodeFromUtf8(word[i..], out var letter, out int length);
                    if (letter.IsBmp) Know((char)letter.Value);
                    i += length;
                }
            }
            for (int i = 0; i < 256; i++)
                if (seen[i])
                    foreach (char letter in rules.Encoding.GetString([(byte)i])) Know(letter);
            foreach (var affix in rules.AllAffixes)
                foreach (char letter in affix.Added) Know(letter);
        }

        private void Know(char letter) =>
            _letters[letter] = _letters[char.ToUpperInvariant(letter)] = _letters[char.ToLowerInvariant(letter)] = true;

        private int NextLine(int at)
        {
            int end = _words.AsSpan(at).IndexOf((byte)'\n');
            return end < 0 ? _words.Length : at + end + 1;
        }

        /// <summary>The word on a line, which ends at its flags or at the notes after it. A space can be in a word.</summary>
        private ReadOnlySpan<byte> WordAt(int at)
        {
            var line = _words.AsSpan(at);
            for (int i = 0; i < line.Length; i++)
            {
                byte b = line[i];
                if (b is (byte)'\n' or (byte)'\r' or (byte)'\t' || (b == '/' && i > 0)) return line[..i];
                if (b == ' ' && i + 3 < line.Length && line[i + 3] == ':') return line[..i];
            }
            return line;
        }

        private static uint Hash(ReadOnlySpan<byte> word)
        {
            uint hash = 2166136261;
            foreach (byte b in word) hash = (hash ^ b) * 16777619;
            return hash ^ (hash >> 15);
        }

        /// <summary>The flags of every line that has this very word.</summary>
        private List<char[]> Find(string word)
        {
            var found = new List<char[]>();
            byte[] bytes;
            try { bytes = _rules.Encoding.GetBytes(word); }
            catch (EncoderFallbackException) { return found; }   // a letter the dictionary cannot even write
            if (bytes.Length == 0) return found;
            for (uint slot = Hash(bytes); _places[slot & (_places.Length - 1)] is int place and not 0; slot++)
            {
                if (!WordAt(place - 1).SequenceEqual(bytes)) continue;
                var rest = _words.AsSpan(place - 1 + bytes.Length);
                int end = rest.IndexOfAny("\r\n\t "u8);
                found.Add(rest is [(byte)'/', ..] ? _rules.Flags(Encoding.Latin1.GetString(rest[1..(end < 0 ? rest.Length : end)])) : []);
            }
            return found;
        }

        // ---- Whole words ----

        /// <summary>False for a word with letters this language does not use, which says nothing about its
        /// spelling.</summary>
        internal bool Covers(string word)
        {
            foreach (char letter in _rules.Converted(word))
                if (char.IsLetter(letter) && !_letters[letter]) return false;
            return true;
        }

        internal bool IsRight(string word) => word.Length is 0 or > 100 || IsRight(_rules.Converted(word), []);

        /// <summary>Whether a word, or every part between its hyphens, is right. The cuts share most of their parts, so
        /// each part is looked up once.</summary>
        private bool IsRight(string word, Dictionary<string, bool> known)
        {
            if (word.Length == 0) return true;
            if (known.TryGetValue(word, out bool right)) return right;
            known[word] = false;   // until it turns out right
            return known[word] = IsWord(word) || IsRightInParts(word, known);
        }

        private bool IsRightInParts(string word, Dictionary<string, bool> known)
        {
            foreach (string mark in _rules.Breaks)
            {
                if (mark[0] == '^') { if (word.Length > mark.Length - 1 && word.StartsWith(mark[1..], StringComparison.Ordinal) && IsRight(word[(mark.Length - 1)..], known)) return true; }
                else if (mark[^1] == '$') { if (word.Length > mark.Length - 1 && word.EndsWith(mark[..^1], StringComparison.Ordinal) && IsRight(word[..^(mark.Length - 1)], known)) return true; }
                else
                    for (int at = word.IndexOf(mark, 1, StringComparison.Ordinal); at > 0 && at + mark.Length < word.Length; at = word.IndexOf(mark, at + 1, StringComparison.Ordinal))
                        if (IsRight(word[..at], known) && IsRight(word[(at + mark.Length)..], known)) return true;
            }
            return false;
        }

        private bool IsWord(string word)
        {
            if (Stands(word, false) is { } answer) return answer;
            var culture = _rules.Culture;
            if (word.Length > 1 && word.Any(char.IsLetter) && word == word.ToUpper(culture))
            {
                string low = word.ToLower(culture);
                return Stands(low, true) == true || Stands(char.ToUpper(low[0], culture) + low[1..], true) == true
                    || (_rules.SharpS && SharpS(low, 0));
            }
            return char.IsUpper(word[0]) && Stands(char.ToLower(word[0], culture) + word[1..], true) == true;
        }

        /// <summary>Two capitals can stand for a sharp s, and for themselves.</summary>
        private bool SharpS(string word, int from)
        {
            int at = word.IndexOf("ss", from, StringComparison.Ordinal);
            if (at < 0) return word.Contains('ß') && Stands(word, true) == true;
            return SharpS(word[..at] + "ß" + word[(at + 2)..], at + 1) || SharpS(word, at + 2);
        }

        /// <summary>Whether the word is right in just this case. Null when the dictionary does not say.</summary>
        private bool? Stands(string word, bool otherCase)
        {
            if (Find(word).Exists(flags => flags.Contains(_rules.Forbidden))) return false;
            if (Takes(word, Place.Alone, otherCase) != null) return true;
            if (!_rules.Joins) return null;
            int budget = 20_000;
            if (Joined(word, 0, 0, null, null, ref budget) || JoinedByRule(word)) return true;
            return budget <= 0 ? true : null;   // too much to try, and a wrong mark is worse than none
        }

        private enum Place { Alone, First, Middle, Last }

        /// <summary>The flags of a word and its endings if it can stand at a place, or null. Up to two endings and one
        /// beginning come off, or the other way around in languages that build words from the front.</summary>
        private char[]? Takes(string word, Place place, bool otherCase = false)
        {
            foreach (char[] flags in Find(word))
                if (!Has(flags, _rules.NeedsAffix) && Fits(flags, flags, place, otherCase, null, null)) return flags;

            foreach (var front in _rules.Front.On(word).Prepend<SpellingAffix?>(null))
            {
                string middle = front == null ? word : front.Without(word);
                foreach (var back in _rules.Back.On(middle).Prepend<SpellingAffix?>(null))
                {
                    if (front == null && back == null) continue;
                    if (front != null && back != null && !(front.Crosses && back.Crosses)) continue;
                    if (Has(front?.Flags, _rules.Circumfix) != Has(back?.Flags, _rules.Circumfix)) continue;
                    string stem = back == null ? middle : back.Without(middle);
                    if (stem.Length == 0 && !_rules.FullStrip) continue;

                    bool alone = front == null || back == null;
                    if (!(alone && Has((front ?? back)!.Flags, _rules.NeedsAffix)))
                        foreach (char[] flags in Find(stem))
                            if (Allows(front, flags, back?.Flags) && Allows(back, flags, front?.Flags)
                                && Fits(flags, [.. flags, .. front?.Flags ?? [], .. back?.Flags ?? []], place, otherCase, front, back) is true)
                                return [.. flags, .. back?.Flags ?? []];

                    // One more comes off under an affix that goes on another.
                    var outer = _rules.FrontTwice ? front : back;
                    if (outer == null || !_rules.OnAffixes.Contains(outer.Flag)) continue;
                    foreach (var inner in (_rules.FrontTwice ? _rules.Front : _rules.Back).On(stem))
                    {
                        if (!Has(inner.Flags, outer.Flag) || (front != null && back != null && !inner.Crosses)) continue;
                        string root = inner.Without(stem);
                        if (root.Length == 0 && !_rules.FullStrip) continue;
                        var other = _rules.FrontTwice ? back : front;
                        foreach (char[] flags in Find(root))
                            if (Allows(inner, flags, other?.Flags) && Allows(other, flags, [.. inner.Flags, .. outer.Flags])
                                && Fits(flags, [.. flags, .. inner.Flags, .. outer.Flags], place, otherCase, front, back))
                                return [.. flags, .. outer.Flags];
                    }
                }
            }
            return null;
        }

        private static bool Allows(SpellingAffix? affix, char[] word, char[]? other) => affix == null || Has(word, affix.Flag) || Has(other, affix.Flag);

        private static bool Has(char[]? flags, char flag) => flag != 0 && flags != null && Array.IndexOf(flags, flag) >= 0;

        private bool Fits(char[] word, char[] all, Place place, bool otherCase, SpellingAffix? front, SpellingAffix? back)
        {
            if (Has(all, _rules.Forbidden) || (otherCase && Has(word, _rules.KeepsCase))) return false;
            if (place == Place.Alone) return !Has(all, _rules.OnlyJoined);
            if (Has(front?.Flags, _rules.NotJoined) || Has(back?.Flags, _rules.NotJoined)) return false;
            // Inside a joined word an affix needs leave to be there.
            if (front != null && place != Place.First && !Has(front.Flags, _rules.JoinsInside)) return false;
            if (back != null && place != Place.Last && !Has(back.Flags, _rules.JoinsInside)) return false;
            return Has(all, _rules.JoinsAnywhere) || Has(all, place switch { Place.First => _rules.JoinsFirst, Place.Last => _rules.JoinsLast, _ => _rules.JoinsMiddle });
        }

        // ---- Words made of words ----

        private bool Joined(string word, int from, int count, string? before, char[]? beforeFlags, ref int budget)
        {
            int least = _rules.ShortestPart;
            for (int at = from + least; at <= word.Length - least + (_rules.TripleIsDouble ? 1 : 0); at++)
            {
                if (--budget <= 0) return false;
                if (Takes(word[from..at], count == 0 ? Place.First : Place.Middle) is not { } flags) continue;
                string part = word[from..at];
                if (before != null && !Meet(before, beforeFlags!, part, flags)) continue;
                if (JoinsWith(word, at, at, count, part, flags, ref budget)) return true;
                // Of three of the same letter in a row, one is left out.
                if (_rules.TripleIsDouble && part.Length > 1 && part[^1] == part[^2] && JoinsWith(word, at, at - 1, count, part, flags, ref budget)) return true;
            }
            return false;
        }

        private bool JoinsWith(string word, int at, int next, int count, string part, char[] flags, ref int budget)
        {
            string last = word[next..];
            if (last.Length < _rules.ShortestPart) return false;
            if (next == at && _rules.NoTriple && Triple(word, at)) return false;
            if (_rules.NoCapitalInside && (char.IsUpper(word[at - 1]) || char.IsUpper(word[at])) && word[at - 1] != '-' && word[at] != '-') return false;
            if (Takes(last, Place.Last) is { } end && Meet(part, flags, last, end)
                && (_rules.MostParts == 0 || count + 2 <= _rules.MostParts || (_rules.MostSyllables > 0 && word.Count(_rules.Vowels.Contains) <= _rules.MostSyllables))
                && !(_rules.NoMisspelledJoins && LooksMisspelled(word))) return true;
            return (_rules.MostParts == 0 || count + 3 <= _rules.MostParts || _rules.MostSyllables > 0) && Joined(word, next, count + 1, part, flags, ref budget);
        }

        private static bool Triple(string word, int at) =>
            word[at - 1] == word[at] && ((at > 1 && word[at - 2] == word[at]) || (at + 1 < word.Length && word[at + 1] == word[at]));

        private bool Meet(string before, char[] beforeFlags, string after, char[] afterFlags)
        {
            if (_rules.NoDoubles && before == after) return false;
            foreach (var (end, endFlag, start, startFlag) in _rules.NeverMeet)
                if (before.EndsWith(end, StringComparison.Ordinal) && after.StartsWith(start, StringComparison.Ordinal)
                    && (endFlag == 0 || Has(beforeFlags, endFlag)) && (startFlag == 0 || Has(afterFlags, startFlag))) return false;
            return true;
        }

        /// <summary>A joined word that one usual mistake away is a word of its own is most likely that mistake.</summary>
        private bool LooksMisspelled(string word)
        {
            foreach (var (wrong, right) in _rules.Mistakes)
                for (int at = word.IndexOf(wrong, StringComparison.Ordinal); at >= 0; at = word.IndexOf(wrong, at + 1, StringComparison.Ordinal))
                    if (Takes(word[..at] + right + word[(at + wrong.Length)..], Place.Alone) != null) return true;
            return false;
        }

        private bool JoinedByRule(string word)
        {
            int budget = 20_000;
            foreach (var rule in _rules.JoinRules)
                if (Follows(rule, 0, word, 0, 0, ref budget)) return true;
            return false;
        }

        private bool Follows((char Flag, char Times)[] rule, int step, string word, int from, int count, ref int budget)
        {
            if (from == word.Length) return count > 1 && rule.AsSpan(step).IndexOfAnyExcept(Skippable(rule, step)) < 0;
            if (step == rule.Length || --budget <= 0) return false;
            var (flag, times) = rule[step];
            if (times != '\0' && Follows(rule, step + 1, word, from, count, ref budget)) return true;
            for (int at = from + _rules.ShortestPart; at <= word.Length; at++)
                if (Find(word[from..at]).Exists(flags => Has(flags, flag)) && Follows(rule, times == '*' ? step : step + 1, word, at, count + 1, ref budget)) return true;
            return false;
        }

        // What is left of a rule at the end of the word may only be steps that can be left out.
        private static (char, char)[] Skippable((char Flag, char Times)[] rule, int step) => [.. rule.Skip(step).Where(s => s.Times != '\0')];
    }
}
