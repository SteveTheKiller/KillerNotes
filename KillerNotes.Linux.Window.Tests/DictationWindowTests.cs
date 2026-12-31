using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using KillerFamily.Windowing;
using KillerNotes.Controls.Dictation;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A long recording on its way to text in the dictation pad: its words, Stop, its size, and closing it.</summary>
    public sealed class DictationWindowTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int Length = 3_600_000;   // it says it is an hour long

        private static byte[] Wav(byte mark)
        {
            var pcm = new byte[64_000];
            Array.Fill(pcm, mark);
            return WavEdit.FromPcm(pcm);
        }

        private static T Field<T>(object of, string name) => (T)of.GetType().GetField(name, Inside)!.GetValue(of)!;
        private static Button Button(DictationWindow pad, string field) => Field<Button>(pad, field);
        private static TextBox Box(DictationWindow pad) => pad.GetVisualDescendants().OfType<TextBox>().Single();
        private static string Status(DictationWindow pad) => Field<TextBlock>(pad, "_status").Text!;
        private static string Name(Button button) => AutomationProperties.GetName(button)!;
        private static void Click(Button button)
        {
            Assert.True(button.IsEnabled);
            button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        }

        /// <summary>What the notepad knows about the recording that was put into the note, once that is saved.</summary>
        private static string? Kept(RealWindow real, string? hash)
        {
            Assert.NotNull(hash);
            Assert.True((bool)typeof(MainWindow).GetMethod("SaveCurrentNote", Inside)!.Invoke(real.Window, [true])!);
            return NoteStore.GetAttachment(hash)!.Transcript;
        }

        /// <summary>Whether the open note has this recording in it.</summary>
        private static bool Holds(RealWindow real, string hash) => real.Editor.Engine.Note.Descendants().Any(n => n["ToolTip"]?.StartsWith("kn-rec:" + hash, StringComparison.Ordinal) == true);

        private static string? Hash(DictationWindow pad) => typeof(DictationWindow).GetField("_editHash", Inside)!.GetValue(pad) as string;

        /// <summary>What the engine would say, handed over one piece at a time.</summary>
        private sealed class Speaker
        {
            private readonly SemaphoreSlim _next = new(0);
            private readonly Queue<(string Words, int To)> _words = [];
            internal volatile bool Ended;

            internal void Say(string words, int to) { lock (_words) _words.Enqueue((words, to)); _next.Release(); }
            internal void End() => _next.Release();

            internal Heard? Hear(byte[] wav, Action<string, int> said, Func<int, bool> step)
            {
                string all = "";
                try
                {
                    while (true)
                    {
                        _next.Wait(TimeSpan.FromSeconds(60));
                        (string Words, int To) now;
                        lock (_words) if (!_words.TryDequeue(out now)) return new(all, step(100));
                        said(now.Words, now.To);
                        all += now.Words;
                        if (!step((int)(now.To * 100L / Length))) return new(all, false);
                    }
                }
                finally { Ended = true; }
            }
        }

        private static async Task Wait(Func<bool> ready, string what)
        {
            for (int i = 0; i < 400 && !ready(); i++) await Task.Delay(20);
            Assert.True(ready(), "Waited for " + what);
        }

        /// <summary>The pad with a new recording that isn't in the note yet.</summary>
        private static async Task Pad(RealWindow real, byte mark, Func<DictationWindow, Speaker, Task> what)
        {
            var speaker = new Speaker();
            var screens = WorkAreaFit.Monitors;
            MainWindow.Recognize = speaker.Hear;
            try
            {
                WorkAreaFit.Monitors = _ => [new(new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 1)];
                await real.InDialog<DictationWindow>(() => typeof(MainWindow).GetMethod("OpenDictation", Inside)!.Invoke(real.Window, null), async pad =>
                {
                    await Task.Delay(500);
                    typeof(DictationWindow).GetField("_wav", Inside)!.SetValue(pad, Wav(mark));
                    typeof(DictationWindow).GetField("_durationMs", Inside)!.SetValue(pad, Length);
                    Button(pad, "_embedBtn").IsEnabled = Button(pad, "_transcribeBtn").IsEnabled = true;
                    await what(pad, speaker);
                });
            }
            finally
            {
                speaker.End();
                MainWindow.Recognize = null;
                WorkAreaFit.Monitors = screens;
            }
        }

        [Fact]
        public Task WordsComeAsTheyAreHeardAndStopKeepsThem() => RealWindow.Run(async real => await Pad(real, 1, async (pad, speaker) =>
        {
            Click(Button(pad, "_transcribeBtn"));
            Assert.Equal("Stop transcribing", Name(Button(pad, "_transcribeBtn")));
            Assert.False(Button(pad, "_recordBtn").IsEnabled);
            speaker.Say("Call the dentist.", 1_800_000);
            await Wait(() => Box(pad).Text == "Call the dentist." && Status(pad).EndsWith("50%"), "the first words");
            Box(pad).Text = "Call my dentist.";   // put right meanwhile
            speaker.Say("\n\nThen the bank.", 2_160_000);
            await Wait(() => Box(pad).Text!.EndsWith("bank."), "the next words");
            Assert.Equal("Call my dentist.\n\nThen the bank.", Box(pad).Text);
            RealWindow.Shoot("dictation-working", pad);

            Click(Button(pad, "_transcribeBtn"));
            Assert.Equal("Transcribe", Name(Button(pad, "_transcribeBtn")));
            Assert.Equal("Stopped at 36:00 of 1:00:00. The words up to there are kept.", Status(pad));
            RealWindow.Shoot("dictation-stopped", pad);
            speaker.Say(" Too late.", 2_500_000);
            await Wait(() => speaker.Ended, "the engine to stop");
            await Task.Delay(100);
            Assert.Equal("Call my dentist.\n\nThen the bank.", Box(pad).Text);

            Click(Button(pad, "_embedBtn"));
            Assert.Equal("Call my dentist.\n\nThen the bank.\n\n[Stopped at 36:00 of 1:00:00]", Kept(real, Hash(pad)));
        }));

        [Theory]
        [InlineData(false, "Typed. Call the dentist.\n\nThen the bank.")]
        [InlineData(true, "Typed. Call my dentist. Call the dentist.\n\nThen the bank.")]   // corrected words stay
        public Task TranscribingAgainAfterStopDoesNotDoubleTheWords(bool isCorrected, string expected) => RealWindow.Run(async real => await Pad(real, (byte)(isCorrected ? 6 : 7), async (pad, speaker) =>
        {
            Box(pad).Text = "Typed.";
            Click(Button(pad, "_transcribeBtn"));
            speaker.Say("Call the dentist.", 1_800_000);
            await Wait(() => Box(pad).Text == "Typed. Call the dentist.", "the first words");
            Click(Button(pad, "_transcribeBtn"));
            speaker.End();
            await Wait(() => speaker.Ended, "the engine to stop");
            if (isCorrected) Box(pad).Text = "Typed. Call my dentist.";

            Click(Button(pad, "_transcribeBtn"));
            speaker.Say("Call the dentist.", 1_800_000);
            speaker.Say("\n\nThen the bank.", 2_160_000);
            await Wait(() => Box(pad).Text!.EndsWith("bank."), "the words of the second try");
            Assert.Equal(expected, Box(pad).Text);
        }));

        [Fact]
        public Task ClosingItWhileItWorksPutsTheRecordingInTheNote() => RealWindow.Run(async real =>
        {
            string? hash = null;
            await Pad(real, 2, async (pad, speaker) =>
            {
                Click(Button(pad, "_transcribeBtn"));
                speaker.Say("Call the dentist.", 1_800_000);
                await Wait(() => Box(pad).Text!.Length > 0, "the first words");
                pad.Close();   // the engine is still busy
                hash = Hash(pad);
            });
            Assert.Equal("Call the dentist.\n\n[Stopped at 30:00 of 1:00:00]", Kept(real, hash));
        });

        /// <summary>Only Save changes puts a cut into the note. Closing never did, and the recording is in the note already.</summary>
        [Fact]
        public Task ClosingItWhileACutRecordingIsTranscribedLeavesTheNotesOwn() => RealWindow.Run(async real =>
        {
            string? first = null, after = null;
            await Pad(real, 8, async (pad, speaker) =>
            {
                Click(Button(pad, "_embedBtn"));
                first = Hash(pad);
                typeof(DictationWindow).GetMethod("ApplyEdit", Inside)!.Invoke(pad, [Wav(9), 0.0]);
                Click(Button(pad, "_transcribeBtn"));
                speaker.Say("Call the dentist.", 500);
                await Wait(() => Box(pad).Text!.Length > 0, "the first words");
                pad.Close();
                after = Hash(pad);
            });
            Assert.NotNull(first);
            Assert.Equal(first, after);
            Assert.True(Holds(real, first));
        });

        private sealed class Microphone : IMicrophone
        {
            public double DelayMs => 0;
            public void Dispose() { }
            public string? Read(byte[] data) { Array.Fill(data, (byte)7); Thread.Sleep(5); return null; }
        }

        /// <summary>Another note can be open by the time a long take is transcribed. Nobody pressed Embed, so it goes where it was made.</summary>
        [Fact]
        public Task ClosingItPutsANewTakeInTheNoteItWasMadeIn() => RealWindow.Run(async real =>
        {
            var microphone = DictationRecorder.OpenMicrophone;
            DictationRecorder.OpenMicrophone = () => (new Microphone(), null);
            string? hash = null;
            long other = 0;
            try
            {
                real.WriteNote("where it was said ");
                long made = real.NoteId;
                await Pad(real, 10, async (pad, speaker) =>
                {
                    Click(Button(pad, "_recordBtn"));
                    await Task.Delay(300);
                    Click(Button(pad, "_recordBtn"));   // which transcribes it
                    await Wait(() => pad.IsTranscribing, "the transcription");
                    speaker.Say("Call the dentist.", 100);
                    await Wait(() => Box(pad).Text!.Length > 0, "the first words");
                    real.WriteNote("something else ");
                    other = real.NoteId;
                    pad.Close();
                    hash = Hash(pad);
                });
                Assert.NotNull(hash);
                Assert.Equal(made, real.NoteId);
                Assert.True(Holds(real, hash));
                Assert.Equal("something else", NoteStore.LoadPlain(other).Trim());
                Assert.StartsWith("Call the dentist.", Kept(real, hash));
            }
            finally { DictationRecorder.OpenMicrophone = microphone; }
        });

        [Fact]
        public Task ItGrowsWithTheTextUpToTheScreenAndASizeOfYourOwnWins() => RealWindow.Run(async real =>
        {
            const string setting = "DictationSize";
            string paragraph = string.Concat(Enumerable.Repeat("Bring the drill and the long bits, and call the dentist. ", 6));
            App.SetSetting(setting, "");
            try
            {
                await Pad(real, 3, async (pad, speaker) =>
                {
                    double small = pad.ClientSize.Height;
                    Assert.Equal(360, small, 1);
                    Click(Button(pad, "_transcribeBtn"));
                    speaker.Say("Call the dentist.", 100_000);
                    await Wait(() => Box(pad).Text!.Length > 0, "the first words");
                    await Task.Delay(300);
                    Assert.Equal(small, pad.ClientSize.Height, 1);   // a short one stays small
                    speaker.Say("\n\n" + paragraph, 200_000);
                    await Wait(() => pad.ClientSize.Height > small + 20, "it to grow");
                    await Task.Delay(300);
                    RealWindow.Shoot("dictation-grown", pad);
                    double some = pad.ClientSize.Height;
                    for (int i = 0; i < 12; i++) speaker.Say("\n\n" + paragraph, 300_000 + i * 1000);
                    await Wait(() => pad.ClientSize.Height > some + 200, "it to grow more");
                    await Task.Delay(500);
                    RealWindow.Shoot("dictation-full", pad);
                    Assert.InRange(pad.ClientSize.Height, 1000, 1040);
                    Assert.InRange(pad.Position.Y, 0, 1040 - (int)pad.ClientSize.Height);
                    Click(Button(pad, "_transcribeBtn"));
                });
                Assert.True(string.IsNullOrEmpty(App.GetSetting(setting)));   // that was nobody's choice

                await Pad(real, 4, async (pad, speaker) =>
                {
                    Assert.Equal(360, pad.ClientSize.Height, 1);
                    (pad.Width, pad.Height) = (640, 480);   // as by hand
                    await Task.Delay(300);
                    Click(Button(pad, "_transcribeBtn"));
                    for (int i = 0; i < 6; i++) speaker.Say("\n\n" + paragraph, 100_000 + i);
                    await Wait(() => Box(pad).Text!.Length > 5 * paragraph.Length, "the words");
                    await Task.Delay(300);
                    Assert.Equal(480, pad.ClientSize.Height, 1);
                    Click(Button(pad, "_transcribeBtn"));
                });
                Assert.Equal("640,480", App.GetSetting(setting));
                await Pad(real, 5, (pad, _) =>
                {
                    Assert.Equal(new Size(640, 480), pad.ClientSize);
                    return Task.CompletedTask;
                });
            }
            finally { App.SetSetting(setting, ""); }
        });
    }
}
