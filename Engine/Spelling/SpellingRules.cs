using System.Globalization;
using System.Text;

namespace KillerNotes.Spelling
{
    /// <summary>The rules of a dictionary: what its .aff file says. Only what decides whether a word is right is read;
    /// the rest of such a file is for suggesting another word.</summary>
    internal sealed class SpellingRules
    {
        internal Encoding Encoding { get; private set; } = Strict("ISO8859-1");
        internal CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;
        internal string Ignored { get; private set; } = "";
        internal SpellingAffixes Front { get; } = new(true);
        internal SpellingAffixes Back { get; } = new(false);
        internal IEnumerable<SpellingAffix> AllAffixes => Front.All.Concat(Back.All);
        /// <summary>Flags of affixes that go on a word with an affix.</summary>
        internal HashSet<char> OnAffixes { get; } = [];
        internal List<string> Breaks { get; private set; } = ["-", "^-", "-$"];

        internal char NeedsAffix, Forbidden, KeepsCase, Circumfix, OnlyJoined, NotJoined, JoinsInside, JoinsAnywhere, JoinsFirst, JoinsMiddle, JoinsLast;
        internal bool FullStrip, FrontTwice, SharpS, NoDoubles, NoCapitalInside, NoTriple, TripleIsDouble, NoMisspelledJoins;
        internal int ShortestPart = 3, MostParts, MostSyllables;
        internal string Vowels = "";
        internal List<(string End, char EndFlag, string Start, char StartFlag)> NeverMeet { get; } = [];
        internal List<(string Wrong, string Right)> Mistakes { get; } = [];
        internal List<(char Flag, char Times)[]> JoinRules { get; } = [];

        internal bool Joins => JoinsAnywhere != 0 || JoinsFirst != 0 || JoinRules.Count > 0;

        private enum FlagForm { Byte, Long, Number, Letter }
        private FlagForm _form;
        private readonly List<char[]> _sets = [];   // flags that lines name by number
        private bool _hasSets;
        private readonly Dictionary<string, string> _conversions = [];
        private int _longestConversion;

        private static readonly char[] Blanks = [' ', '\t'];

        /// <summary>Flags are bytes in most dictionaries and text is in the dictionary's encoding, so the file is read as
        /// bytes, one to a character, and text is decoded where it is used.</summary>
        internal static SpellingRules Read(byte[] file)
        {
            var rules = new SpellingRules();
            var content = file.AsSpan();
            if (content.StartsWith(Encoding.UTF8.Preamble)) content = content[3..];
            string[][] lines = [.. Encoding.Latin1.GetString(content).Split('\n').Select(line => line.Trim('\r', ' ', '\t'))
                .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split(Blanks, StringSplitOptions.RemoveEmptyEntries))];
            // These three say how to read the others.
            foreach (var line in lines)
                if (line.Length > 1)
                    switch (line[0])
                    {
                        case "SET": rules.Encoding = Strict(line[1]); break;
                        case "FLAG": rules._form = line[1].ToLowerInvariant() switch { "long" => FlagForm.Long, "num" => FlagForm.Number, "utf-8" => FlagForm.Letter, _ => FlagForm.Byte }; break;
                        case "IGNORE": rules.Ignored = rules.Text(line[1]); break;
                    }
            foreach (var line in lines)
                if (line[0] == "AF")
                {
                    if (rules._hasSets) rules._sets.Add(line.Length > 1 ? rules.Flags(line[1], true) : []);
                    rules._hasSets = true;   // the first line is how many there are
                }

            bool breaksRead = false;
            var counted = new HashSet<string>();
            var tables = new HashSet<(string, string)>();
            bool Entry(string table) => !counted.Add(table);
            foreach (var line in lines)
            {
                string first = line.Length > 1 ? line[1] : "";
                char Flag() => rules.Flags(first, true) is [char flag, ..] ? flag : '\0';
                int Number() => int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
                switch (line[0])
                {
                    case "PFX" or "SFX" when line.Length > 3:
                        if (tables.Add((line[0], first))) rules._crosses[(line[0], first)] = line[2] is "Y" or "y";
                        else rules.AddAffix(line);
                        break;
                    case "LANG": rules.Culture = first.Split('_', '-')[0] is "tr" or "az" or "crh" ? CultureInfo.GetCultureInfo("tr-TR") : CultureInfo.InvariantCulture; break;
                    case "NEEDAFFIX" or "PSEUDOROOT": rules.NeedsAffix = Flag(); break;
                    case "FORBIDDENWORD": rules.Forbidden = Flag(); break;
                    case "KEEPCASE": rules.KeepsCase = Flag(); break;
                    case "CIRCUMFIX": rules.Circumfix = Flag(); break;
                    case "ONLYINCOMPOUND": rules.OnlyJoined = Flag(); break;
                    case "COMPOUNDFLAG": rules.JoinsAnywhere = Flag(); break;
                    case "COMPOUNDBEGIN": rules.JoinsFirst = Flag(); break;
                    case "COMPOUNDMIDDLE": rules.JoinsMiddle = Flag(); break;
                    case "COMPOUNDEND" or "COMPOUNDLAST": rules.JoinsLast = Flag(); break;
                    case "COMPOUNDPERMITFLAG": rules.JoinsInside = Flag(); break;
                    case "COMPOUNDFORBIDFLAG": rules.NotJoined = Flag(); break;
                    case "COMPOUNDMIN": rules.ShortestPart = Math.Max(1, Number()); break;
                    case "COMPOUNDWORDMAX": rules.MostParts = Number(); break;
                    case "COMPOUNDSYLLABLE": rules.MostSyllables = Number(); rules.Vowels = line.Length > 2 ? rules.Text(line[2]) : "aeiouAEIOU"; break;
                    case "FULLSTRIP": rules.FullStrip = true; break;
                    case "COMPLEXPREFIXES": rules.FrontTwice = true; break;
                    case "CHECKSHARPS": rules.SharpS = true; break;
                    case "CHECKCOMPOUNDDUP": rules.NoDoubles = true; break;
                    case "CHECKCOMPOUNDCASE": rules.NoCapitalInside = true; break;
                    case "CHECKCOMPOUNDTRIPLE": rules.NoTriple = true; break;
                    case "SIMPLIFIEDTRIPLE": rules.TripleIsDouble = true; break;
                    case "CHECKCOMPOUNDREP": rules.NoMisspelledJoins = true; break;
                    case "REP" when Entry("REP") && line.Length > 2: rules.Mistakes.Add((rules.Text(line[1]), rules.Text(line[2]).Replace('_', ' '))); break;
                    case "CHECKCOMPOUNDPATTERN" when Entry("PATTERN") && line.Length > 2:
                        var (end, endFlag) = rules.TextAndFlag(line[1]);
                        var (start, startFlag) = rules.TextAndFlag(line[2]);
                        rules.NeverMeet.Add((end, endFlag, start, startFlag));
                        break;
                    case "COMPOUNDRULE" when Entry("RULE"): rules.JoinRules.Add(rules.JoinRule(first)); break;
                    case "ICONV" when Entry("ICONV") && line.Length > 2:
                        string from = rules.Text(line[1]).Trim('_');   // an underscore stands for an end of the word
                        if (from.Length == 0) break;
                        rules._conversions[from] = rules.Text(line[2]);
                        rules._longestConversion = Math.Max(rules._longestConversion, from.Length);
                        break;
                    case "BREAK":
                        if (!breaksRead) rules.Breaks = []; else if (first.Trim('^', '$').Length > 0) rules.Breaks.Add(rules.Text(first));
                        breaksRead = true;
                        break;
                }
            }
            return rules;
        }

        private readonly Dictionary<(string Kind, string Flag), bool> _crosses = [];

        private void AddAffix(string[] line)
        {
            bool front = line[0] == "PFX";
            if (Flags(line[1], true) is not [char flag, ..]) return;
            int slash = line[3].IndexOf('/');
            string added = slash < 0 ? line[3] : line[3][..slash];
            char[] flags = slash < 0 ? [] : Flags(line[3][(slash + 1)..]);
            OnAffixes.UnionWith(flags);
            (front ? Front : Back).Add(new SpellingAffix(front, flag, _crosses[(line[0], line[1])], line[2] == "0" ? "" : WithoutIgnored(Text(line[2])),
                added == "0" ? "" : WithoutIgnored(Text(added)), flags, line.Length > 4 ? Text(line[4]) : "."));
        }

        private (string, char) TextAndFlag(string field)
        {
            int slash = field.IndexOf('/');
            return slash < 0 ? (Text(field), '\0') : (Text(field[..slash]), Flags(field[(slash + 1)..], true) is [char flag, ..] ? flag : '\0');
        }

        /// <summary>A rule is flags with * for any number of times and ? for once or not at all. Flags longer than a
        /// character are in parentheses.</summary>
        private (char, char)[] JoinRule(string rule)
        {
            var steps = new List<(char, char)>();
            if (_form == FlagForm.Letter) rule = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(rule));
            for (int i = 0; i < rule.Length; i++)
            {
                if (rule[i] is '*' or '?') { if (steps.Count > 0) steps[^1] = (steps[^1].Item1, rule[i]); continue; }
                int close = rule[i] == '(' ? rule.IndexOf(')', i) : -1;
                if (close < 0) { steps.Add((rule[i], '\0')); continue; }
                if (Flags(rule[(i + 1)..close], true) is [char flag, ..]) steps.Add((flag, '\0'));
                i = close;
            }
            return [.. steps];
        }

        private static Encoding Strict(string name)
        {
            if (name.Equals("UTF-8", StringComparison.OrdinalIgnoreCase)) return new UTF8Encoding(false);
            name = name.StartsWith("microsoft-cp", StringComparison.OrdinalIgnoreCase) ? "windows-" + name[12..]
                : name.StartsWith("ISO8859-", StringComparison.OrdinalIgnoreCase) ? "iso-8859-" + name[8..]
                : name.StartsWith("ISCII-", StringComparison.OrdinalIgnoreCase) ? "x-iscii-de" : name;
            var strict = new EncoderExceptionFallback();
            return CodePagesEncodingProvider.Instance.GetEncoding(name, strict, DecoderFallback.ReplacementFallback)
                ?? Encoding.GetEncoding(name, strict, DecoderFallback.ReplacementFallback);
        }

        private string Text(string bytes) => Encoding.GetString(Encoding.Latin1.GetBytes(bytes));

        internal string WithoutIgnored(string text) => Ignored.Length == 0 ? text : string.Concat(text.Where(c => !Ignored.Contains(c)));

        /// <summary>The flags a line has after its word.</summary>
        /// <param name="named">They are the flags themselves, also where others are numbers of a set.</param>
        internal char[] Flags(string bytes, bool named = false)
        {
            if (_hasSets && !named && int.TryParse(bytes, NumberStyles.None, CultureInfo.InvariantCulture, out int set)) return set > 0 && set <= _sets.Count ? _sets[set - 1] : [];
            return _form switch
            {
                FlagForm.Long => [.. Enumerable.Range(0, bytes.Length / 2).Select(i => (char)(bytes[i * 2] << 8 | bytes[i * 2 + 1]))],
                FlagForm.Number => [.. bytes.Split(',').Select(n => ushort.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out ushort flag) ? (char)flag : '\0').Where(flag => flag != 0)],
                FlagForm.Letter => Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(bytes)).ToCharArray(),
                _ => bytes.ToCharArray(),
            };
        }

        /// <summary>A word as the dictionary writes it.</summary>
        internal string Converted(string word)
        {
            if (!word.IsNormalized()) word = word.Normalize();
            if (_longestConversion > 0)
            {
                var text = new StringBuilder();
                var conversions = _conversions.GetAlternateLookup<ReadOnlySpan<char>>();
                for (int at = 0; at < word.Length;)
                {
                    int length = Math.Min(_longestConversion, word.Length - at);
                    string? to = null;
                    while (length > 0 && !conversions.TryGetValue(word.AsSpan(at, length), out to)) length--;
                    if (length == 0) text.Append(word[at++]); else { text.Append(to); at += length; }
                }
                word = text.ToString();
            }
            return WithoutIgnored(word);
        }
    }

    /// <summary>An ending or a beginning: what it takes off a word, what it puts on, and which words it goes on.</summary>
    internal sealed class SpellingAffix
    {
        private readonly bool _front;
        private readonly string _taken;
        private readonly List<(string Letters, bool Not)> _condition = [];

        internal SpellingAffix(bool front, char flag, bool crosses, string taken, string added, char[] flags, string condition)
        {
            (_front, Flag, Crosses, _taken, Added, Flags) = (front, flag, crosses, taken, added, flags);
            for (int i = 0; i < condition.Length; i++)
            {
                int close = condition[i] == '[' ? condition.IndexOf(']', i) : -1;
                if (close < 0) { _condition.Add(condition[i] == '.' ? ("", true) : (condition[i].ToString(), false)); continue; }
                string letters = condition[(i + 1)..close];
                _condition.Add(letters.StartsWith('^') ? (letters[1..], true) : (letters, false));
                i = close;
            }
            if (condition == ".") _condition.Clear();
        }

        internal char Flag { get; }
        /// <summary>It can be on a word that has one at the other end too.</summary>
        internal bool Crosses { get; }
        internal string Added { get; }
        internal char[] Flags { get; }

        internal string Without(string word) => _front ? _taken + word[Added.Length..] : word[..^Added.Length] + _taken;

        internal bool GoesOn(string stem)
        {
            if (stem.Length < _condition.Count) return false;
            int from = _front ? 0 : stem.Length - _condition.Count;
            for (int i = 0; i < _condition.Count; i++)
                if (_condition[i].Letters.Contains(stem[from + i]) == _condition[i].Not) return false;
            return true;
        }
    }

    /// <summary>All the endings of a dictionary, or all the beginnings, found by what they put on a word.</summary>
    internal sealed class SpellingAffixes(bool front)
    {
        private readonly Dictionary<string, List<SpellingAffix>> _byText = [];
        private int _longest;

        internal IEnumerable<SpellingAffix> All => _byText.Values.SelectMany(list => list);

        internal void Add(SpellingAffix affix)
        {
            if (!_byText.TryGetValue(affix.Added, out var list)) _byText[affix.Added] = list = [];
            list.Add(affix);
            _longest = Math.Max(_longest, affix.Added.Length);
        }

        /// <summary>Those the word can have.</summary>
        internal IEnumerable<SpellingAffix> On(string word)
        {
            for (int length = 0; length <= Math.Min(_longest, word.Length); length++)
                if (_byText.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(front ? word.AsSpan(0, length) : word.AsSpan(word.Length - length), out var list))
                    foreach (var affix in list)
                        if (affix.GoesOn(affix.Without(word))) yield return affix;
        }
    }
}
