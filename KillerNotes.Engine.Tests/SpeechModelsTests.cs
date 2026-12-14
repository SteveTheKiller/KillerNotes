using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Which speech model a language needs, and a recording as a model wants to hear it.</summary>
    public sealed class SpeechModelsTests
    {
        [Theory]
        [InlineData("en-US", "en")]
        [InlineData("de-DE", "de")]
        [InlineData("ar", "ar")]
        [InlineData("nb-NO", "no")]
        [InlineData("zh-CN", "zh")]
        [InlineData("zh-TW", "zh")]
        [InlineData("he-IL", "he")]
        public void TheAppsLanguageNamesTheSpokenOne(string app, string spoken) => Assert.Equal(spoken, SpeechModels.LanguageFor(app));

        [Theory]
        [InlineData("base", "en", "ggml-base.en.bin")]
        [InlineData("base", "de", "ggml-base.bin")]
        [InlineData("tiny", "ja", "ggml-tiny.bin")]
        [InlineData("small", "auto", "ggml-small.bin")]
        public void OnlyEnglishHasModelsOfItsOwn(string size, string language, string file) => Assert.Equal(file, SpeechModels.FileFor(size, language));

        [Fact]
        public void EveryModelThatCanBeChosenHasItsOwnPinnedHash()
        {
            var hashes = SpeechModels.Sizes.SelectMany(s => new[] { "en", "de" }, (s, l) => SpeechModels.HashFor(SpeechModels.FileFor(s.Id, l))).ToList();
            Assert.All(hashes, h => Assert.Matches("^[0-9a-f]{64}$", h));
            Assert.Equal(6, hashes.Distinct().Count());
            Assert.Throws<ArgumentException>(() => SpeechModels.HashFor("ggml-large.bin"));
        }

        // A canonical header and then these samples.
        private static byte[] Wav(int rate, short channels, params short[] samples)
        {
            var wav = new byte[44 + samples.Length * 2];
            BitConverter.GetBytes(channels).CopyTo(wav, 22);
            BitConverter.GetBytes(rate).CopyTo(wav, 24);
            BitConverter.GetBytes((short)16).CopyTo(wav, 34);
            BitConverter.GetBytes(samples.Length * 2).CopyTo(wav, 40);
            Buffer.BlockCopy(samples, 0, wav, 44, samples.Length * 2);
            return wav;
        }

        [Fact]
        public void ARecordingOfTheAppIsOnlyMadeIntoFractions() =>
            Assert.Equal([0f, 0.5f, -1f], SpeechModels.Samples(Wav(16000, 1, 0, 16384, -32768))!);

        [Fact]
        public void TwoChannelsBecomeOne() => Assert.Equal([0.25f, 0f], SpeechModels.Samples(Wav(16000, 2, 0, 16384, -8192, 8192))!);

        [Fact]
        public void AnotherRateIsMadeTheModelsOwn()
        {
            Assert.Equal(16000, SpeechModels.Samples(Wav(48000, 1, new short[48000]))!.Length);
            Assert.Equal([0f, 0.125f, 0.25f, 0.25f], SpeechModels.Samples(Wav(8000, 1, 0, 8192))!);
        }

        [Fact]
        public void WhatIsNoRecordingGivesNothing() => Assert.Null(SpeechModels.Samples(new byte[10]));
    }
}
