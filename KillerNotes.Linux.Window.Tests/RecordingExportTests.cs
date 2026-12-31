using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KillerNotes.Controls;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A note with a recording leaves the app: with its sound or with what it says, from the shortcut to the file.</summary>
    public sealed class RecordingExportTests
    {
        private const string Words = "Bring the drill and the long bits.";

        // A recording that is in the note on the screen and not saved yet.
        private static Attachment Record(RealWindow real, byte last, string? words, byte[]? sound = null)
        {
            var recording = new Attachment(AttachmentKind.Recording, sound ?? [.. "RIFF"u8, 1, 2, 3, last], 12_000);
            real.WriteNote("said ");
            typeof(MainWindow).GetMethod("Remember", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [recording]);
            if (words != null) NoteStore.KeepTranscript(recording, words);
            byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
            real.Editor.Engine.InsertInline(NoteNode.Create(NodeKind.InlineUIContainer,
                NoteNode.Image(new NotePicture(png, "png")).With("ToolTip", "kn-rec:" + recording.Hash).With("Width", "1").With("Height", "1")));
            real.Settle();
            return recording;
        }

        /// <summary>Exports the open note with F8 under a name, and answers what is asked with the button that says this.</summary>
        private static async Task<string> Export(RealWindow real, string name, Func<ConfirmDialog, Button> answer, string shot)
        {
            string folder = Directory.CreateTempSubdirectory("kn-rec-").FullName, file = Path.Combine(folder, name);
            var answered = new HashSet<Avalonia.Controls.Window>();
            var answers = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            answers.Tick += async (_, _) =>
            {
                foreach (var dialog in RealWindow.Windows.Where(w => w.IsVisible && w is FileDialog or ConfirmDialog).ToList())
                {
                    if (!answered.Add(dialog)) continue;
                    if (dialog is FileDialog picker)
                    {
                        await picker.NavigateDirectoryAsync(folder);
                        picker.FindControl<TextBox>("FileNameBox")!.Text = name;
                        picker.FindControl<Button>("AcceptButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        continue;
                    }
                    await Task.Delay(400);   // faded in
                    RealWindow.Shoot(shot, dialog);
                    answer((ConfirmDialog)dialog).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            };
            answers.Start();
            try
            {
                real.Press(Key.F8);
                await real.Until(() => File.Exists(file), "the file");
                return File.ReadAllText(file);
            }
            finally
            {
                answers.Stop();
                Directory.Delete(folder, recursive: true);
                real.Window.Activate();
                real.Settle();
            }
        }

        private static Button Saying(ConfirmDialog dialog, string text) =>
            dialog.FindControl<Panel>("ButtonRow")!.Children.OfType<Button>().Single(b => b.Content as string == text);

        [Fact]
        public Task APageGetsTheSoundOrTheWordsAndTheLastChoiceComesFirst() => RealWindow.Run(async real =>
        {
            var recording = Record(real, 1, Words);
            string page = await Export(real, "a.html", d => Saying(d, "As sound"), "recording-choice");
            Assert.Contains("<audio controls=\"controls\" src=\"data:audio/wav;base64," + Convert.ToBase64String(recording.Payload), page);

            page = await Export(real, "b.html", d => Saying(d, "As text"), "recording-choice-2");
            Assert.Contains("said <br/>Recording, 0:12<br/>" + Words, page);
            Assert.DoesNotContain("<audio", page);

            page = await Export(real, "c.html", d => d.FindControl<Button>("OkButton")!, "recording-choice-3");
            Assert.Contains(Words, page);
        });

        [Fact]
        public Task AMarkdownFileHasTheSoundBesideItOrTheWords() => RealWindow.Run(async real =>
        {
            Record(real, 2, Words);
            Assert.Contains("[Recording 0:12](a.assets/recording-", await Export(real, "a.md", d => Saying(d, "As sound"), "recording-beside"));
            Assert.Contains("Recording, 0:12  \r\n" + Words, await Export(real, "b.md", d => Saying(d, "As text"), "recording-beside-2"));
        });

        [Fact]
        public Task PlainAndRichTextGetTheWordsWithoutAQuestion() => RealWindow.Run(async real =>
        {
            Record(real, 3, Words);
            Assert.Contains(Words, await Export(real, "a.txt", _ => throw new InvalidOperationException("Nothing is to be asked."), "none"));
            Assert.Contains(Words, await Export(real, "a.rtf", _ => throw new InvalidOperationException("Nothing is to be asked."), "none"));
        });

        /// <summary>The footer has the percentage and Stop. What was heard until then is kept, and the next export offers
        /// to transcribe it again.</summary>
        [Fact]
        public Task StoppingTheTranscriptionCallsTheExportOffAndKeepsTheWords() => RealWindow.Run(async real =>
        {
            var recording = new Attachment(AttachmentKind.Recording, WavEdit.FromPcm(new byte[64_000]), 12_000);
            real.WriteNote("said ");
            typeof(MainWindow).GetMethod("Remember", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [recording]);
            using var busy = new ManualResetEventSlim();
            MainWindow.Recognize = (_, said, step) => { step(10); said("Bring the drill.", 6_000); step(50); busy.Wait(20_000); return new("Bring the drill.", step(60)); };
            try
            {
                var work = (Task<string?>)typeof(MainWindow).GetMethod("TranscribeAll", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [new List<Attachment> { recording }])!;
                var stop = real.Window.FindControl<Button>("JobCancelBtn")!;
                await real.Until(() => real.Window.FindControl<TextBlock>("StatusText")!.Text!.EndsWith("50%"), "the percentage");
                Assert.Equal(("Stop transcribing", true), (stop.Content as string, stop.IsVisible));
                real.Shoot("export-transcribing");
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await real.Until(() => work.IsCompleted, "Stop");   // while the engine is still busy
                Assert.Null(await work);
                Assert.Equal(("Cancel", false), (stop.Content as string, stop.IsVisible));
                Assert.Equal("Stopped at 0:06 of 0:12. The words up to there are kept.", real.Window.FindControl<TextBlock>("StatusText")!.Text);
                Assert.Equal("Bring the drill.\n\n[Stopped at 0:06 of 0:12]", recording.Transcript);
                Assert.True(recording.NeedsWords);
            }
            finally { busy.Set(); MainWindow.Recognize = null; }
        });

        /// <summary>The lock closes the notepad in the same moment, so the words have to be in it before.</summary>
        [Fact]
        public Task LockingWhileItIsTranscribedKeepsTheWords() => RealWindow.Run(async real =>
        {
            const string password = "locked while it works";
            var recording = Record(real, 6, null, WavEdit.FromPcm(new byte[64_000]));
            var security = (KillerNotes.Features.Security.SecurityController)typeof(MainWindow).GetField("_security", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(real.Window)!;
            using var busy = new ManualResetEventSlim();
            MainWindow.Recognize = (_, said, step) => { said("Bring the drill.", 6_000); step(50); busy.Wait(20_000); return new("Bring the drill.", step(60)); };
            NoteStore.SetPassword(password);
            try
            {
                Task<string?> work = null!;
                // Not at the priority the lock comes at, as in the app: then what waits for the end goes on after the lock.
                await Dispatcher.UIThread.InvokeAsync(() => { work = (Task<string?>)typeof(MainWindow).GetMethod("TranscribeAll", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [new List<Attachment> { recording }])!; }, DispatcherPriority.Background);
                await real.Until(() => real.Window.FindControl<TextBlock>("StatusText")!.Text!.EndsWith("50%"), "the percentage");
                Assert.True(security.LockNow(automatic: false));
                await real.Until(() => work.IsCompleted, "the end of it");
                Assert.True(security.Unlock(password));
                Assert.Equal("Bring the drill.\n\n[Stopped at 0:06 of 0:12]", NoteStore.GetAttachment(recording.Hash)!.Transcript);
            }
            finally
            {
                busy.Set();
                MainWindow.Recognize = null;
                security.Unlock(password);
                NoteStore.SetPassword(null);
                real.Settle();
            }
        });

        [Fact]
        public Task TheCommandLineExportsThemEitherWay() => RealWindow.Run(real =>
        {
            Record(real, 5, null);
            string folder = Directory.CreateTempSubdirectory("kn-rec-").FullName;
            string Command(string name, params string[] more) => (string)typeof(MainWindow).GetMethod("ExecuteMcpCommand", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(real.Window, [(string[])["export", "--id", real.NoteId.ToString(), "--output", Path.Combine(folder, name), .. more]])!;
            string Refused(string name, string how) => Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => Command(name, "--recordings", how)).InnerException).Message;
            try
            {
                Assert.DoesNotContain("warning\":\"", Command("a.html"));
                Assert.Contains("<audio", File.ReadAllText(Path.Combine(folder, "a.html")));
                Assert.Contains("Recordings without a transcription", Command("b.html", "--recordings", "text"));
                Assert.Contains("Recording, 0:12, not transcribed", File.ReadAllText(Path.Combine(folder, "b.html")));
                Command("a.txt");
                Assert.Contains("Recording, 0:12, not transcribed", File.ReadAllText(Path.Combine(folder, "a.txt")));
                Assert.Contains(".html and .md", Refused("a.rtf", "sound"));
                Assert.Contains("sound or text", Refused("c.html", "loud"));
                Assert.Contains(".knote", Refused("a.knote", "text"));
            }
            finally { Directory.Delete(folder, recursive: true); }
        });

        [Fact]
        public Task OneWithoutWordsCanGoAsItsLength() => RealWindow.Run(async real =>
        {
            Record(real, 4, null);
            Assert.Contains("Recording, 0:12, not transcribed", await Export(real, "a.txt", d => Saying(d, "Export anyway"), "recording-missing"));
        });
    }
}
