using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    public sealed class SpeechStoreTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("kn-speech-").FullName;

        public void Dispose() => Directory.Delete(_folder, true);

        private static void Put(SpeechStore models, params string[] files)
        {
            Directory.CreateDirectory(models.Folder);
            foreach (string file in files) File.WriteAllText(Path.Combine(models.Folder, file), "a model");
        }

        [Fact]
        public Task SpeechIsInTheAppsLanguageUntilAnotherIsChosen() => Phone.Run(_folder, phone =>
        {
            var models = phone.App.Speech;
            Assert.Equal(("en", "base"), (models.Language, models.Size));
            phone.App.Settings["Locale"] = "NbNO";
            phone.App.Restyle();
            Assert.Equal("no", models.Language);
            phone.App.Settings[SpeechStore.LanguageSetting] = "de-DE";
            Assert.Equal("de", models.Language);
        });

        [Fact]
        public Task AModelThatDoesNotKnowTheLanguageIsNotUsed() => Phone.Run(_folder, phone =>
        {
            var models = phone.App.Speech;
            Assert.Null(models.Model);
            Put(models, "ggml-base.en.bin");
            Assert.Equal(Path.Combine(models.Folder, "ggml-base.en.bin"), models.Model);
            phone.App.Settings[SpeechStore.LanguageSetting] = "de-DE";
            Assert.Null(models.Model);
            Put(models, "ggml-tiny.bin");
            Assert.Equal(Path.Combine(models.Folder, "ggml-tiny.bin"), models.Model);
        });

        [Fact]
        public Task AFileThatIsNotThePublishedModelIsThrownAway() => Phone.Run(_folder, async phone =>
        {
            var models = phone.App.Speech;
            phone.Host.Web = _ => (new MemoryStream(new byte[500_000]), 500_000);
            string? said = await models.Download("ggml-tiny.en.bin");
            Assert.Equal("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.en.bin?download=true", Assert.Single(phone.Host.Asked));
            Assert.Contains("did not match its published checksum", said);
            Assert.Empty(Directory.GetFiles(models.Folder));
            Assert.Null(models.Downloading);
        });

        [Fact]
        public Task ADownloadThatBreaksOffSaysSoAndLeavesNothing() => Phone.Run(_folder, async phone =>
        {
            var models = phone.App.Speech;
            phone.Host.Web = _ => (new MemoryStream(new byte[1000]), 5000);
            Assert.Contains("was not fully downloaded", await models.Download("ggml-tiny.en.bin"));
            phone.Host.Web = _ => throw new HttpRequestException("No address for huggingface.co");
            Assert.Equal("No address for huggingface.co", await models.Download("ggml-tiny.en.bin"));
            Assert.Empty(Directory.GetFiles(models.Folder));
        });

        [Fact]
        public Task StoppingADownloadLetsGoAtOnceEvenWhenNothingArrives() => Phone.Run(_folder, async phone =>
        {
            var models = phone.App.Speech;
            using var silent = new Silent();
            phone.Host.Web = _ => (silent, 1000);
            var download = models.Download("ggml-tiny.en.bin");
            await phone.Until(() => silent.IsRead);
            Assert.Equal("ggml-tiny.en.bin", models.Downloading);
            models.Stop();
            Assert.Null(models.Downloading);
            await phone.Until(() => download.IsCompleted);
            Assert.Equal("Download canceled.", await download);
            Assert.Empty(Directory.GetFiles(models.Folder));
        });

        [Fact]
        public Task WhatAnEndedAppLeftOfADownloadGoesAway() => Phone.Run(_folder, phone =>
        {
            var models = phone.App.Speech;
            Put(models, "ggml-small.bin.part", "ggml-tiny.en.bin");
            models.Tidy();
            Assert.Equal("ggml-tiny.en.bin", Path.GetFileName(Assert.Single(Directory.GetFiles(models.Folder))));
        });

        /// <summary>A connection that stays open and sends nothing.</summary>
        private sealed class Silent : MemoryStream
        {
            private readonly ManualResetEventSlim _closed = new();
            internal bool IsRead { get; private set; }
            public override int Read(byte[] buffer, int offset, int count) { IsRead = true; _closed.Wait(); throw new ObjectDisposedException("stream"); }
            protected override void Dispose(bool disposing) { _closed.Set(); base.Dispose(disposing); }
        }
    }
}
