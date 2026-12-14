using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    public sealed class TranscriptionTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("kn-hear-").FullName;

        public void Dispose() => Directory.Delete(_folder, true);

        private static byte[] Wav(int seconds) => WavEdit.FromPcm(TestSound.Tone(seconds * 1000, 0.5));

        [Fact]
        public Task ALongRecordingIsHeardInPiecesAndReadsAsOneText() => Phone.Run(_folder, async phone =>
        {
            var heard = new List<(double Seconds, string Language)>();
            var percents = new List<int>();
            phone.Host.Listener!.Hears = (seconds, language, step) =>
            {
                heard.Add((seconds, language));
                step(50);
                return heard.Count == 1 ? " First part. " : " Second part.\n";
            };
            var work = Transcription.Start(phone.App, Wav(400), "ggml-tiny.bin", "de");
            work.Moved += () => percents.Add(work.Percent);
            await phone.Until(() => work.IsDone);
            Assert.Equal("First part. Second part.", work.Text);
            Assert.False(work.HasFailed);
            Assert.Equal(2, heard.Count);
            Assert.All(heard, h => Assert.Equal("de", h.Language));
            Assert.Equal(400, heard.Sum(h => h.Seconds), 0.1);
            Assert.Equal("ggml-tiny.bin", Assert.Single(phone.Host.Listener.Models));   // read once for both
            Assert.Equal(percents.Order(), percents);
            Assert.Contains(percents, p => p is > 0 and < 100);
            Assert.Equal(0, phone.Host.Listener.Open);
        });

        [Fact]
        public Task StoppingLetsGoAtOnceAndTheNextOneWaitsForTheEngine() => Phone.Run(_folder, async phone =>
        {
            using var busy = new ManualResetEventSlim();
            bool isIn = false;
            phone.Host.Listener!.Hears = (_, _, step) => { Volatile.Write(ref isIn, true); busy.Wait(); return step(0) ? "too late" : null; };
            var first = Transcription.Start(phone.App, Wav(2), "ggml-tiny.bin", "de");
            await phone.Until(() => Volatile.Read(ref isIn));
            int moved = 0;
            first.Stop();
            first.Moved += () => moved++;
            Assert.True(first.IsDone);

            phone.Host.Listener.Hears = (_, _, _) => "The second one.";
            var second = Transcription.Start(phone.App, Wav(2), "ggml-tiny.bin", "de");
            await Task.Delay(150);
            phone.Settle();
            Assert.False(second.IsDone);
            busy.Set();
            await phone.Until(() => second.IsDone);
            Assert.Equal("The second one.", second.Text);
            Assert.Equal(("", 0), (first.Text, moved));
            Assert.False(phone.Host.Listener.Overlapped);
        });

        [Fact]
        public Task AnEngineThatFailsSaysSoAndTheNextOneStillRuns() => Phone.Run(_folder, async phone =>
        {
            phone.Host.Listener!.Hears = (_, _, _) => throw new InvalidOperationException("out of order");
            var work = Transcription.Start(phone.App, Wav(2), "ggml-tiny.bin", "de");
            await phone.Until(() => work.IsDone);
            Assert.True(work.HasFailed);
            Assert.Equal("out of order", Assert.Single(phone.Host.Problems).Message);
            phone.Host.Listener.Hears = (_, _, _) => "Fine.";
            var next = Transcription.Start(phone.App, Wav(2), "ggml-tiny.bin", "de");
            await phone.Until(() => next.IsDone);
            Assert.Equal("Fine.", next.Text);
        });
    }
}
