using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Sound from a microphone becomes a file, and a file becomes the picture of its sound.</summary>
    public sealed class WavEditTests
    {
        private static byte[] Sound(params short[] samples)
        {
            var pcm = new byte[samples.Length * 2];
            Buffer.BlockCopy(samples, 0, pcm, 0, pcm.Length);
            return pcm;
        }

        [Fact]
        public void WhatTheMicrophoneHeardIsAFileThatEveryPartOfTheAppReads()
        {
            byte[] wav = WavEdit.FromPcm(new byte[32000]);   // one second of 16 bits, 16000 times a second

            Assert.Equal(AudioCodec.Format.Wav, AudioCodec.Sniff(wav));
            Assert.Same(wav, PcmWave.Normalize(wav));
            Assert.Equal(1000, WavEdit.DurationMs(wav));
            Assert.Equal(1000, AudioCodec.DurationMs(wav));
        }

        [Fact]
        public void ARecordingFromElsewhereKeepsItsRateAndChannels()
        {
            byte[] wav = WavEdit.FromPcm(new byte[44100 * 4], 44100, 2);

            Assert.Same(wav, PcmWave.Normalize(wav));
            Assert.Equal((1000, 4), (WavEdit.DurationMs(wav), WavEdit.BlockAlign(wav)));
        }

        [Fact]
        public void TheEnvelopeHoldsTheLoudestMomentOfEachPart()
        {
            byte[] wav = WavEdit.FromPcm(Sound(0, 16384, 0, 0, -8192, 0, short.MinValue, 100));

            Assert.Equal([0.5f, 0f, 0.25f, 1f], WavEdit.Envelope(wav, 4));
        }

        [Fact]
        public void NothingHeardHasNoEnvelope() => Assert.Empty(WavEdit.Envelope(WavEdit.FromPcm([]), 10));
    }
}
