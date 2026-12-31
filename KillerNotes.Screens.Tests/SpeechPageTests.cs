using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>From a recording to text in the note, and the models that takes.</summary>
    public sealed class SpeechPageTests : WithDatabase
    {
        private const double Width = 360, Height = 720;
        private const string Heard = "Buy milk and strings.";

        private long Start(string theme = "Black", string language = "EnUS", params string[] models)
        {
            long id = Add("Rack", NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("cables ")), NoteNode.Paragraph(NoteNode.Run("the end"))));
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id, ["Theme"] = theme, ["Locale"] = language, ["BlackAccent"] = "Green" };
            Directory.CreateDirectory(Path.Combine(Folder, "speech"));
            foreach (string model in models) File.WriteAllText(Path.Combine(Folder, "speech", model), "a model");
            return id;
        }

        // Three seconds behind "cables", and the pad is still open.
        private static void Record(Phone phone)
        {
            var w = phone.App.Kit.W;
            phone.App.Note.Editor!.MoveTo(new(0, 7));
            phone.App.Note.OpenDictation();
            phone.Settle();
            phone.Tap(w["Dict_Record"]);
            phone.Host.Ears.Say(3000, 0.8);
            phone.Tap(w["Dict_Stop"]);
        }

        private static string[] Lines(Phone phone) => [.. phone.App.Note.Editor!.Blocks.Select(b => NoteInlines.Text(b.Node).Trim('￼', ' '))];

        // What the notepad knows about the recording behind "cables".
        private static string? Said(Phone phone) =>
            Attachments.TryParseMarker(phone.App.Note.Editor!.PictureAt(new(0, 7))!["ToolTip"], out _, out string hash) ? NoteStore.GetAttachment(hash)?.Transcript : null;

        [Fact]
        public async Task ItsWordsAreKeptWithoutPrintingThem()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                Record(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("Transcribed."));
                phone.App.Close((Page)phone.App.Front!);
                phone.Settle();
                phone.App.Note.SaveNow();
                Assert.Equal(["cables", "the end"], Lines(phone));
                Assert.Equal(Heard, Said(phone));
            }, Width, Height);
        }

        private static TextBox Box(Phone phone) => phone.App.Front!.GetVisualDescendants().OfType<TextBox>().Single();

        [Fact]
        public async Task ARecordingBecomesTextThatIsEditedAndPrintedBelowIt()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                using var busy = new ManualResetEventSlim();
                phone.Host.Listener!.Hears = (_, _, step) => { step(40); busy.Wait(); return " " + Heard; };
                Record(phone);
                phone.Picture("50-pad");
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("40%"));
                Assert.True(phone.Host.IsAwake);
                phone.Picture("50-working");
                busy.Set();
                await phone.Until(() => phone.Shows("Transcribed."));
                Assert.False(phone.Host.IsAwake);
                phone.Picture("50-done");
                Assert.Equal(Heard, Box(phone).Text);
                Box(phone).Text = "Buy milk and two sets of strings.";
                phone.Tap("Print to note");
                Assert.Null(phone.App.Front);
                Assert.Equal(["cables", "Buy milk and two sets of strings.", "the end"], Lines(phone));
                Assert.NotNull(phone.App.Note.Editor!.PictureAt(new(0, 7)));   // the recording stays
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal("Buy milk and two sets of strings.", Said(phone));   // and knows what it says
                phone.Picture("50-printed");
                Assert.Equal("ggml-base.en.bin", Assert.Single(phone.Host.Listener.Models));
                Assert.Empty(phone.Host.Problems);
            }, Width, Height);
        }

        [Fact]
        public async Task TheMenuOfARecordingOffersItToo()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                Record(phone);
                phone.Tap("Embed recording");
                await Task.Delay(600);
                var surface = phone.App.Note.Surface!;
                var (from, to) = (surface.CaretRect(new(0, 7)), surface.CaretRect(new(0, 8)));
                phone.Tap(surface.TranslatePoint(new((from.X + to.X) / 2, to.Center.Y), phone.Window)!.Value);
                phone.Picture("51-menu");
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("Transcribed."));
                phone.Tap("Print to note");
                Assert.Equal(["cables", Heard, "the end"], Lines(phone));
            }, Width, Height);
        }

        [Fact]
        public async Task CancelingLetsGoAtOnceAndChangesNothing()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                using var busy = new ManualResetEventSlim();
                phone.Host.Listener!.Hears = (_, _, step) => { step(10); busy.Wait(); return step(20) ? Heard : null; };
                Record(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("10%"));
                phone.Tap("Stop transcribing");
                Assert.Null(phone.App.Front);
                Assert.False(phone.Host.IsAwake);
                busy.Set();
                await phone.Until(() => phone.Host.Listener.Open == 0);
                Assert.Equal(["cables", "the end"], Lines(phone));
            }, Width, Height);
        }

        // Two parts of twenty seconds with a long pause between them.
        private static void RecordLong(Phone phone)
        {
            var w = phone.App.Kit.W;
            phone.App.Note.Editor!.MoveTo(new(0, 7));
            phone.App.Note.OpenDictation();
            phone.Settle();
            phone.Tap(w["Dict_Record"]);
            phone.Host.Ears.Say(20_000, 0.8);
            phone.Host.Ears.Say(4_000, 0);
            phone.Host.Ears.Say(20_000, 0.8);
            phone.Tap(w["Dict_Stop"]);
        }

        [Theory]
        [InlineData("Dark", "EnUS")]
        [InlineData("Light", "Ar")]
        public async Task WordsShowUpAsTheyComeAndStopKeepsThem(string theme, string language)
        {
            Start(theme, language, "ggml-base.en.bin", "ggml-base.bin");
            await Phone.Run(Folder, async phone =>
            {
                var w = phone.App.Kit.W;
                using var busy = new ManualResetEventSlim();
                int part = 0;
                phone.Host.Listener!.Hears = (_, _, step) => { if (++part == 1) return " Call the dentist."; busy.Wait(); return step(20) ? " Too late." : null; };
                RecordLong(phone);
                phone.Tap(w["Dict_Transcribe"]);
                await phone.Until(() => phone.Shows("53%") &&Box(phone).Text!.Length > 0);
                Assert.True(phone.Host.IsAwake);
                Assert.Equal("Call the dentist.", Box(phone).Text);
                phone.Picture($"55-{theme}-words");
                Box(phone).Text = "Call my dentist.";   // put right while the rest is on its way
                phone.Tap(w["Dict_StopWords"]);
                Assert.True(phone.Shows(w.Of("Dict_Stopped", "0:20", "0:44")));
                Assert.False(phone.Host.IsAwake);
                phone.Picture($"55-{theme}-stopped");
                busy.Set();
                await phone.Until(() => phone.Host.Listener.Open == 0);
                Assert.Equal("Call my dentist.", Box(phone).Text);
                phone.Tap(w["Dict_Print"]);
                Assert.Equal(["cables", "Call my dentist.", "the end"], Lines(phone));
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal("Call my dentist.\n\n[" + w.Of("Dict_CutAt", "0:20", "0:44") + "]", Said(phone));
            }, Width, Height);
        }

        /// <summary>One box with an hour of text takes seconds for each touch, so a long text is in several.</summary>
        [Fact]
        public async Task ALongTextIsInSeveralBoxesAndReadsAsOne()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                string first = string.Join(" ", Enumerable.Range(1, 100).Select(i => $"Call number {i}."));
                using var busy = new ManualResetEventSlim();
                int part = 0;
                phone.Host.Listener!.Hears = (_, _, _) => { if (++part == 1) return " " + first; busy.Wait(); return " Then the bank."; };
                RecordLong(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => Box(phone).Text?.Length > 0);
                busy.Set();
                await phone.Until(() => phone.Shows("Transcribed."));
                var boxes = phone.App.Front!.GetVisualDescendants().OfType<TextBox>().ToArray();
                Assert.Equal([first, "Then the bank."], boxes.Select(b => b.Text));
                phone.Picture("56-long-top");
                var scroll = phone.App.Front!.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Extent.Height > s.Viewport.Height + 100);
                phone.Swipe(new(180, 600), new(180, 300));   // with the finger on the text
                Assert.InRange(scroll.Offset.Y, 200, 1000);
                Assert.False(boxes[0].IsFocused);   // no keyboard for that
                scroll.ScrollToEnd();
                phone.Settle();
                phone.Picture("56-long-end");
                phone.Tap(boxes[1].TranslatePoint(new(20, 8), phone.Window)!.Value);
                Assert.True(boxes[1].IsFocused);   // and not the first one of the field
                boxes[1].Text = "Then my bank.";
                phone.Tap("Print to note");
                Assert.Equal(["cables", first, "", "Then my bank.", "the end"], Lines(phone));
                Assert.True(phone.App.Note.SaveNow());
                Assert.Equal(first + "\n\nThen my bank.", Said(phone));
                Assert.Empty(phone.Host.Problems);
            }, Width, Height);
        }

        [Fact]
        public async Task OneThatIsUnfinishedWhenTheAppIsLeftKeepsItsWordsAndGoesOn()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                using var busy = new ManualResetEventSlim();
                int part = 0;
                phone.Host.Listener!.Hears = (_, _, _) => { if (++part == 1) return " Call the dentist."; busy.Wait(); return " Then the bank."; };
                RecordLong(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => Box(phone).Text?.Length > 0);
                phone.App.Left();
                phone.Settle();
                Assert.StartsWith("Call the dentist.\n\n[Stopped at", Said(phone));   // in case the system ends the app now
                busy.Set();
                await Task.Delay(100);
                phone.App.Returned();
                await phone.Until(() => phone.Shows("Transcribed."));
                Assert.Equal("Call the dentist.\n\nThen the bank.", Box(phone).Text);
                Assert.Equal("Call the dentist.\n\nThen the bank.", Said(phone));
                phone.Tap("Print to note");
                Assert.Equal(["cables", "Call the dentist.", "", "Then the bank.", "the end"], Lines(phone));
            }, Width, Height);
        }

        [Fact]
        public async Task TextIsNotLostWhenTheAppIsLeft()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                Record(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("Transcribed."));
                phone.App.Left();
                phone.Settle();
                Assert.Equal(["cables", Heard, "the end"], Lines(phone));
                phone.App.Returned();
                phone.Settle();
                Assert.Null(phone.App.Front);   // or it could be printed twice
                Assert.Equal(["cables", Heard, "the end"], Lines(phone));
            }, Width, Height);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GoingBackKeepsOnlyWhatWasTyped(bool typed)
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                Record(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("Transcribed."));
                if (typed) Box(phone).Text = "Mine.";
                phone.App.Back();
                phone.Settle();
                Assert.Equal(typed ? ["cables", "Mine.", "the end"] : ["cables", "the end"], Lines(phone));
            }, Width, Height);
        }

        [Fact]
        public async Task ItSaysWhenThereWasNothingToHearOrItFailed()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                phone.Host.Listener!.Hears = (_, _, _) => "  ";
                Record(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("No speech was recognized"));
                phone.Picture("52-nothing");
                phone.App.Back();
                phone.Host.Listener.Hears = (_, _, _) => throw new InvalidOperationException("out of order");
                Record(phone);
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("Transcription failed."));
            }, Width, Height);
        }

        [Fact]
        public async Task WithoutAModelForTheLanguageItAsksForOneFirst()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                phone.App.Settings[SpeechStore.LanguageSetting] = "de-DE";
                Record(phone);
                phone.Tap("Transcribe");
                Assert.IsType<SpeechPage>(phone.App.Front);
                Assert.Empty(phone.Host.Listener!.Models);
                phone.Picture("53-models");
                phone.Tap("Spoken language");
                phone.Tap("English (United States)");
                await phone.Until(() => phone.Shows("Transcribed."));   // it goes on by itself
                Assert.Equal("ggml-base.en.bin", Assert.Single(phone.Host.Listener.Models));
            }, Width, Height);
        }

        [Fact]
        public async Task ModelsAreDownloadedChosenAndDeletedInTheSettings()
        {
            Start(models: ["ggml-base.en.bin", "ggml-tiny.en.bin"]);
            await Phone.Run(Folder, async phone =>
            {
                using var held = new Held();
                phone.Host.Web = _ => (held, 200);
                phone.App.Show(new SettingsPage(phone.App));
                phone.Settle();
                phone.Tap("Speech model");
                var models = phone.App.Speech;
                Assert.Equal("base", models.Size);
                phone.Tap("Fast");
                Assert.Equal("tiny", models.Size);

                phone.Tap("Download: Most accurate");
                Assert.Equal("ggml-small.en.bin", models.Downloading);
                await phone.Until(() => phone.Shows("50%"));
                phone.Picture("54-downloading");
                phone.App.Back();   // it goes on
                phone.Settle();
                Assert.Equal("ggml-small.en.bin", models.Downloading);
                phone.Tap("Speech model");
                Assert.True(phone.Shows("50%"));
                phone.Tap("Cancel: Most accurate");
                Assert.Null(models.Downloading);
                await phone.Until(() => phone.Shows("Download canceled."));

                phone.Tap("Remove: Fast, English");
                phone.Tap("Remove");
                await phone.Until(() => !models.Has("ggml-tiny.en.bin"));
                Assert.EndsWith("ggml-base.en.bin", models.Model);
            }, Width, Height);
        }

        [Fact]
        public async Task EveryModelOnThePhoneIsListedWithItsLanguageAndSize()
        {
            Start(models: ["ggml-base.en.bin", "ggml-small.bin"]);
            string small = Path.Combine(Folder, "speech", "ggml-small.bin");
            using (var file = File.Create(small)) file.SetLength(5 * 1048576);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.Show(new SpeechPage(phone.App));   // in English, and the other one still shows
                phone.Settle();
                Assert.True(phone.Shows("Voice models"));
                Assert.True(phone.Shows("Total: \u20665 MB\u2069"));
                await phone.Until(() => phone.Shows("All languages, \u20665 MB\u2069, broken"));   // it isn't what was published
                phone.Picture("56-voice-models");

                using (SpeechModels.Use(small))   // a recording that was stopped can take some seconds to let go
                {
                    phone.Tap("Remove: Most accurate, All languages");
                    Assert.True(File.Exists(small));
                    Assert.True(phone.Shows("Most accurate: in use"));
                }
                Assert.True(phone.Shows("A broken model can't be used. Remove it and download it again."));
                phone.Tap("Remove: Most accurate, All languages");
                Assert.True(phone.Shows("Remove this model?"));
                phone.Tap("Cancel");
                Assert.True(File.Exists(small));
                phone.Tap("Remove: Most accurate, All languages");
                phone.Picture("57-remove-model");
                phone.Tap("Remove");
                await phone.Until(() => !File.Exists(small));
                Assert.True(phone.Shows("Freed: \u20665 MB\u2069"));
                phone.Tap("Remove: Recommended, English");
                phone.Tap("Remove");
                await phone.Until(() => phone.Shows("None downloaded"));
                Assert.False(phone.Shows("A broken model can't be used. Remove it and download it again."));
            }, Width, Height);
        }

        [Fact]
        public async Task APhoneWithoutTheEngineDoesNotOfferIt()
        {
            Start(models: "ggml-base.en.bin");
            await Phone.Run(Folder, phone =>
            {
                phone.Host.Listener = null;
                Record(phone);
                Assert.Throws<InvalidOperationException>(() => phone.Find("Transcribe"));
                phone.App.Back();
                phone.App.Show(new SettingsPage(phone.App));
                phone.Settle();
                Assert.False(phone.Shows("Speech model"));
            }, Width, Height);
        }

        [Theory]
        [InlineData("TrashPolka", "EnUS", 360, 720)]
        [InlineData("Light", "HeIL", 360, 720)]
        [InlineData("98SE", "De", 720, 360)]
        public async Task ItFitsThemesAndLanguages(string theme, string language, double width, double height)
        {
            Start(theme, language, "ggml-tiny.bin", "ggml-base.en.bin");
            await Phone.Run(Folder, async phone =>
            {
                var w = phone.App.Kit.W;
                using var busy = new ManualResetEventSlim();
                phone.Host.Listener!.Hears = (_, _, step) => { step(40); busy.Wait(); return string.Join(" ", Enumerable.Repeat(Heard, 12)); };
                Record(phone);
                phone.Picture($"55-{theme}-pad");
                phone.Tap(w["Dict_Transcribe"]);
                await phone.Until(() => phone.Shows("40%"));
                phone.Picture($"55-{theme}-working");
                busy.Set();
                await phone.Until(() => phone.Shows(w["Dict_Done"]));
                phone.Picture($"55-{theme}-done");
                phone.App.Back();
                phone.App.Show(new SpeechPage(phone.App));
                phone.Picture($"55-{theme}-models");
            }, width, height);
        }

        /// <summary>Sends half of 200 bytes and then nothing more.</summary>
        private sealed class Held : MemoryStream
        {
            private readonly ManualResetEventSlim _closed = new();
            private bool _sent;
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (!_sent) { _sent = true; return 100; }
                _closed.Wait();
                throw new ObjectDisposedException("stream");
            }
            protected override void Dispose(bool disposing) { _closed.Set(); base.Dispose(disposing); }
        }
    }
}
