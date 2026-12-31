using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>A long recording is cut where nobody speaks, and what is heard in the pieces reads as one text.</summary>
    public sealed class LongSpeechTests
    {
        private const int Rate = 1000;

        // Sound at 1000 samples a second. Speech is loud and each pause has some background in it.
        private static byte[] Wav(int background, params (double Seconds, bool IsSpeech)[] parts)
        {
            var samples = new List<short>();
            foreach (var (seconds, isSpeech) in parts)
                for (int i = 0; i < seconds * Rate; i++) samples.Add((short)((i % 2 == 0 ? 1 : -1) * (isSpeech ? 9000 : background)));
            var pcm = new byte[samples.Count * 2];
            Buffer.BlockCopy(samples.ToArray(), 0, pcm, 0, pcm.Length);
            return WavEdit.FromPcm(pcm, Rate);
        }

        private sealed class Listener(Func<int, string?> says) : IListener
        {
            internal readonly List<int> Lengths = [];
            public string? Hear(float[] samples, string language, Func<int, bool> step)
            {
                Lengths.Add(samples.Length);
                return says(Lengths.Count);
            }
            public void Dispose() { }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(60)]     // a quiet room
        [InlineData(1200)]   // a fan beside the microphone
        public void APieceEndsInTheLongestPauseNearItsLength(int background)
        {
            var wav = Wav(background, (8, true), (0.3, false), (10, true), (0.9, false), (6, true), (0.3, false), (20, true));
            var pieces = LongSpeech.Pieces(wav);
            Assert.Equal(2, pieces.Count);
            Assert.InRange(pieces[0].To, 18_300, 19_200);
            Assert.Equal((0, pieces[0].To, 45_500), (pieces[0].From, pieces[1].From, pieces[1].To));   // nothing is left out
            Assert.All(pieces, p => Assert.False(p.StartsParagraph));
        }

        [Fact]
        public void ALongPauseStartsAParagraphAndIsNotListenedTo()
        {
            var pieces = LongSpeech.Pieces(Wav(20, (5, true), (12, false), (1, true), (1.5, false), (4, true), (4, false)));
            Assert.Equal(2, pieces.Count);
            Assert.Equal((0, false, true), (pieces[0].From, pieces[0].StartsParagraph, pieces[1].StartsParagraph));
            Assert.InRange(pieces[0].To, 5_100, 5_500);
            Assert.InRange(pieces[1].From, 16_500, 16_900);
            Assert.InRange(pieces[1].To, 23_600, 24_000);
        }

        [Fact]
        public void WhoSpeaksOnWithoutAPauseIsNotCutInTheMiddleOfAWord()
        {
            var pieces = LongSpeech.Pieces(Wav(20, (70, true), (0.4, false), (10, true)));
            Assert.Equal(2, pieces.Count);
            Assert.InRange(pieces[0].To, 70_000, 70_400);
        }

        [Fact]
        public void SomethingWithoutAnyPauseStillEndsBeforeItGetsTooLarge()
        {
            var pieces = LongSpeech.Pieces(Wav(0, (400, true)));
            Assert.Equal(2, pieces.Count);
            Assert.InRange(pieces[0].To, 270_000, 300_000);
            Assert.Equal((pieces[0].To, 400_000), (pieces[1].From, pieces[1].To));
        }

        [Fact]
        public void NothingIsHeardInSilence()
        {
            Assert.Empty(LongSpeech.Pieces(Wav(0, (40, false))));
            Assert.Empty(LongSpeech.Pieces(Wav(0)));
            Assert.Empty(LongSpeech.Pieces(new byte[10]));
        }

        [Fact]
        public void ThePiecesReadAsOneText()
        {
            var wav = Wav(20, (20, true), (0.5, false), (20, true), (4, false), (0.4, true), (4, false), (6, true));
            var listener = new Listener(n => n switch { 1 => " First part,", 2 => " and more of it. ", 3 => "[BLANK_AUDIO]", _ => " A new thought.\n" });
            string text = "";
            var percents = new List<int>();
            var reached = new List<int>();
            Assert.True(LongSpeech.Hear(listener, wav, "en", (t, to) => { text += t; reached.Add(to); }, p => { percents.Add(p); return true; }));
            Assert.Equal(3, reached.Count);
            Assert.InRange(reached[0], 20_000, 20_500);
            Assert.Equal(54_900, reached[2]);
            Assert.Equal("First part, and more of it.\n\nA new thought.", text);
            Assert.Equal(percents.OrderBy(p => p), percents);
            Assert.Equal((0, 100), (percents[0], percents[percents.Count - 1]));
            Assert.All(listener.Lengths, l => Assert.True(l >= 24_000));   // the engine passes over less than a second
        }

        /// <summary>The engine can hear the end of the last word a second time. Whoever really said it twice keeps both.</summary>
        [Theory]
        [InlineData(" It is on the hotel balcony. balcony.", " bell on the hotel balcony.", "It is on the hotel balcony.")]
        [InlineData(" It is on the balcony. The balcony!", " on the balcony. The balcony!", "It is on the balcony. The balcony!")]
        [InlineData(" She said no. No.", " She said no. No.", "She said no. No.")]
        [InlineData(" She said no. No.", " said no, no.", "She said no. No.")]
        [InlineData(" She said no. No.", " Thank you.", "She said no. No.")]
        [InlineData(" She said no. No.", null, "She said no. No.")]
        [InlineData("他在阳台。阳台。", "他在阳台。", "他在阳台。")]
        [InlineData(" That was all.", null, "That was all.")]
        public void AWordIsNotHeardTwice(string heard, string? again, string expected)
        {
            string text = "";
            var listener = new Listener(n => n == 1 ? heard : again);
            LongSpeech.Hear(listener, Wav(20, (10, true), (0.5, false)), "en", (t, _) => text += t, _ => true);
            Assert.Equal(expected, text);
            Assert.All(listener.Lengths.Skip(1), l => Assert.Equal(6 * WavEdit.SampleRate, l));
        }

        [Fact]
        public void StoppingKeepsWhatWasHeardSoFar()
        {
            var wav = Wav(20, (20, true), (0.5, false), (20, true), (0.5, false), (20, true));
            string text = "";
            Assert.False(LongSpeech.Hear(new Listener(n => " Part " + n + "."), wav, "en", (t, _) => text += t, _ => text.Length == 0));
            Assert.Equal("Part 1.", text);
            text = "";
            Assert.False(LongSpeech.Hear(new Listener(n => n == 1 ? " One." : null), wav, "en", (t, _) => text += t, _ => true));   // the engine itself was stopped
            Assert.Equal("One.", text);
        }

        [Theory]
        [InlineData("Stopped at {0} of {1}")]
        [InlineData("停止于 {0}，共 {1}")]
        [InlineData("{1} میں سے {0} پر روکا گیا")]
        public void StoppedWordsAreKnownInEveryLanguage(string line)
        {
            string kept = LongSpeech.Cut("Bring the drill.\n", string.Format(line, "2:05", "1:02:10"));
            Assert.StartsWith("Bring the drill.\n\n[", kept);
            Assert.True(LongSpeech.IsCut(kept));
            Assert.Equal(125, LongSpeech.Reached(kept));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("Bring the drill.")]
        [InlineData("We meet from 9:30 to 10:15.")]
        [InlineData("[Stopped at 2:05 of 3:00]\n\nand then more")]
        public void OtherWordsAreNotTakenForStoppedOnes(string? words) => Assert.False(LongSpeech.IsCut(words));
    }
}
