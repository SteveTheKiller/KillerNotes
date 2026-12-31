using System.Text.RegularExpressions;

namespace KillerNotes.Services
{
    /// <summary>What was heard in a recording, and whether that is all of it.</summary>
    internal sealed record Heard(string Text, bool IsWhole);

    /// <summary>A recording of any length on its way to text. It is heard in pieces that begin and end where
    /// nobody speaks, so the words show up as they come, it can be stopped between two of them, and never more
    /// than one piece has to be in memory for the engine.</summary>
    internal static class LongSpeech
    {
        /// <summary>A part of a recording, in milliseconds. What lies between two of them is silence.</summary>
        internal readonly record struct Piece(int From, int To, bool StartsParagraph);

        private const int FrameMs = 20;

        /// <summary>So long a pause ends a paragraph.</summary>
        internal const int ParagraphMs = 3000;

        /// <summary>The engine always looks at 30 seconds, so a piece a little under that costs the least.</summary>
        internal const int WantedMs = 28_000;

        // In frames: the shortest pause for a cut, a dip where the background is loud, and what is kept of a long pause.
        private const int Pause = 240 / FrameMs, Dip = 200 / FrameMs, Margin = 300 / FrameMs;

        /// <summary>Where to cut. A long pause always is a cut. Between those a piece ends in the longest pause
        /// near its wanted length, and where somebody speaks on without one it gets longer instead of losing
        /// half a word. Only after the most that one may have it ends at the quietest moment.</summary>
        internal static List<Piece> Pieces(byte[] wav, int wantedMs = WantedMs, int mostMs = 5 * 60_000)
        {
            var levels = Levels(wav);
            var pieces = new List<Piece>();
            if (levels.Length == 0) return pieces;
            int length = WavEdit.DurationMs(wav), wanted = wantedMs / FrameMs, most = mostMs / FrameMs;
            var pauses = Pauses(levels);

            int spoken = 0;   // where speech goes on after the last long pause
            foreach (var (start, end) in pauses.Where(p => p.End - p.Start >= ParagraphMs / FrameMs).Concat([(levels.Length, levels.Length)]))
            {
                if (start > spoken) Split(Math.Max(0, spoken - Margin), Math.Min(levels.Length, start + Margin));
                spoken = end;
            }
            return pieces;

            void Split(int a, int b)
            {
                bool isFirst = true;
                while (b - a > wanted)
                {
                    int cut = Longest(pauses, a + wanted / 2, a + wanted) ?? Dent(levels, a + wanted / 2, a + wanted) ??
                        Next(pauses, a + wanted, Math.Min(b, a + most)) ?? (b - a > most ? Quietest(levels, a + most - Math.Min(most / 2, 30_000 / FrameMs), a + most).At : b);
                    if (cut >= b) break;
                    Add(a, cut);
                    a = cut;
                }
                Add(a, b);

                void Add(int x, int y)
                {
                    pieces.Add(new(x * FrameMs, y == levels.Length ? length : y * FrameMs, isFirst && pieces.Count > 0));
                    isFirst = false;
                }
            }
        }

        /// <summary>Hears a recording from its beginning to its end. What is said comes in the order it was spoken
        /// and only has to be put together: a space or an empty line is at its start where one belongs. With it comes
        /// how far into the recording it reaches, in milliseconds. The step gets the percentage and says whether to
        /// go on. True when all of it was heard.</summary>
        internal static bool Hear(IListener listener, byte[] wav, string language, Action<string, int> said, Func<int, bool> step)
        {
            double length = Math.Max(1, WavEdit.DurationMs(wav));
            bool isEmpty = true, startsParagraph = false;
            foreach (var piece in Pieces(wav))
            {
                bool Went(int percent) => step((int)((piece.From + (piece.To - piece.From) * (percent / 100.0)) * 100 / length));
                if (!Went(0)) return false;
                startsParagraph |= piece.StartsParagraph;
                if (WavEdit.Extract(wav, piece.From, piece.To) is not { } sound || SpeechModels.Samples(sound) is not { } samples) continue;
                // The engine passes over what is shorter than a second.
                if (samples.Length < WavEdit.SampleRate * 3 / 2) Array.Resize(ref samples, WavEdit.SampleRate * 3 / 2);
                if (listener.Hear(samples, language, Went) is not { } heard) return false;
                string text = WithoutEcho(listener, samples, language, heard.Replace("[BLANK_AUDIO]", "").TrimEnd(), _ => Went(100));
                if (text.Trim().Length > 0)
                {
                    // Each part starts with the space that belongs before it, in languages that have spaces.
                    said(isEmpty ? text.TrimStart() : startsParagraph ? "\n\n" + text.TrimStart() : text, piece.To);
                    (isEmpty, startsParagraph) = (false, false);
                }
                if (!Went(100)) return false;
            }
            return true;
        }

        /// <summary>The words of a recording that was stopped, for whoever reads them later. The line says where it
        /// was stopped and how long the recording is, in the app's language.</summary>
        internal static string Cut(string words, string line) => words.TrimEnd() + "\n\n[" + line + "]";

        /// <summary>Whether words that were kept end before the recording does. The line is known by its two times,
        /// because it can be in any language.</summary>
        internal static bool IsCut(string? words) => words != null && CutLine.IsMatch(words);

        private static readonly Regex CutLine = new(@"\n\n\[[^\[\]\n]*?(\d+(?::\d\d)+)[^\[\]\n]*?(\d+(?::\d\d)+)[^\[\]\n]*\]$", RegexOptions.CultureInvariant);

        /// <summary>How far into the recording its words go, in seconds: all the way when it wasn't stopped, and less
        /// than its beginning without any. Of the two times in the line it is the earlier one in every language.</summary>
        internal static long Reached(string? words)
        {
            if (string.IsNullOrEmpty(words)) return -1;
            var line = CutLine.Match(words);
            return line.Success ? Math.Min(Seconds(line.Groups[1].Value), Seconds(line.Groups[2].Value)) : long.MaxValue;

            static long Seconds(string time) => time.Split(':').Aggregate(0L, (sum, part) => long.TryParse(part, out long n) && n < 1_000_000 ? sum * 60 + n : sum * 60);
        }

        // Sometimes the engine says that a sentence ended while its last word is still to be heard, and then takes the
        // rest of that word for another one: "on the balcony. balcony."
        private static readonly Regex Echo = new(@"([\p{L}\p{M}\p{N}'’-]{2,}(?: [\p{L}\p{M}\p{N}'’-]+){0,3})[.!?…。！？]+(\s*\1[.!?…。！？]*)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Somebody can also say a thing twice. So the end is heard once more by itself, and only what isn't there twice goes.
        private static string WithoutEcho(IListener listener, float[] samples, string language, string text, Func<int, bool> step)
        {
            if (Echo.Match(text) is not { Success: true } echo) return text;
            var end = new float[Math.Min(samples.Length, WavEdit.SampleRate * 6)];
            Array.Copy(samples, samples.Length - end.Length, end, 0, end.Length);
            if (listener.Hear(end, language, step)?.TrimEnd() is not { Length: > 0 } again || Echo.IsMatch(again)) return text;
            string words = Bare(echo.Groups[1].Value), heard = Bare(again);
            return heard.EndsWith(words, StringComparison.Ordinal) && !heard.EndsWith(words + words, StringComparison.Ordinal) ? text[..echo.Groups[2].Index] : text;

            static string Bare(string s) => new([.. s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
        }

        // How loud each frame is on average.
        private static int[] Levels(byte[] wav)
        {
            var levels = new int[wav.Length > WavEdit.HeaderBytes ? WavEdit.DurationMs(wav) / FrameMs : 0];
            int start = WavEdit.HeaderBytes;
            for (int f = 0; f < levels.Length; f++)
            {
                int end = WavEdit.HeaderBytes + WavEdit.OffsetOf(wav, (f + 1) * FrameMs);
                long sum = 0;
                for (int i = start; i + 1 < end; i += 2) sum += Math.Abs((int)(short)(wav[i] | wav[i + 1] << 8));
                levels[f] = (int)(sum / Math.Max(1, (end - start) / 2));
                start = end;
            }
            return levels;
        }

        // Every stretch in which only the background is heard. How loud that is comes from the recording itself.
        private static List<(int Start, int End)> Pauses(int[] levels)
        {
            const int silence = 10;   // of 32768, where even a good microphone hears only itself
            var sorted = levels.ToArray();
            Array.Sort(sorted);
            double background = sorted[sorted.Length / 10], loud = sorted[(int)(sorted.Length * 0.995)];
            double quiet = Math.Max(silence, Math.Min(background * 2.5, loud * 0.15));
            var pauses = new List<(int Start, int End)>();
            int start = -1;
            for (int f = 0; f <= levels.Length; f++)
            {
                if (f < levels.Length && levels[f] <= quiet) { if (start < 0) start = f; continue; }
                if (start >= 0 && f - start >= Pause) pauses.Add((start, f));
                start = -1;
            }
            // A click between two pauses is no word.
            for (int i = pauses.Count - 1; i > 0; i--)
                if (pauses[i].Start - pauses[i - 1].End < 80 / FrameMs)
                {
                    pauses[i - 1] = (pauses[i - 1].Start, pauses[i].End);
                    pauses.RemoveAt(i);
                }
            return pauses;
        }

        private static int? Longest(List<(int Start, int End)> pauses, int from, int to)
        {
            (int Start, int End) best = default;
            foreach (var p in pauses)
                if (Middle(p) >= from && Middle(p) <= to && p.End - p.Start >= best.End - best.Start) best = p;
            return best.End > 0 ? Middle(best) : null;
        }

        private static int? Next(List<(int Start, int End)> pauses, int from, int to)
        {
            foreach (var p in pauses) if (Middle(p) > from && Middle(p) <= to) return Middle(p);
            return null;
        }

        private static int Middle((int Start, int End) pause) => (pause.Start + pause.End) / 2;

        // In a loud place nothing counts as a pause, but between two words it still gets a lot quieter.
        private static int? Dent(int[] levels, int from, int to)
        {
            double sum = 0;
            for (int f = from; f < to; f++) sum += levels[f];
            var (at, level) = Quietest(levels, from, to);
            return level < sum / (to - from) * 0.35 ? at : null;
        }

        private static (int At, double Level) Quietest(int[] levels, int from, int to)
        {
            double sum = 0, least = double.MaxValue;
            int at = to;
            for (int f = from; f < to; f++)
            {
                sum += levels[f];
                if (f - from >= Dip) sum -= levels[f - Dip];
                if (f - from >= Dip - 1 && sum < least) (least, at) = (sum, f + 1 - Dip / 2);
            }
            return (at, least / Dip);
        }
    }
}
