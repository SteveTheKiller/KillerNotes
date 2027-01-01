using Avalonia.Controls;
using Avalonia.Input.Platform;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>A note with recordings leaves the phone: with their sound where a page can play it, and otherwise with
    /// what they say.</summary>
    public sealed class RecordingChoiceTests : WithDatabase
    {
        private const string Words = "Bring the drill and the long bits.";
        private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static Attachment Recording(int seconds) => new(AttachmentKind.Recording, WavEdit.FromPcm(TestSound.Tone(seconds * 1000, 0.5)), seconds * 1000);

        // "Runbook" with a line, the recordings, and the settings that open it.
        private long Start(params Attachment[] recordings)
        {
            var chips = recordings.Select(r => NoteNode.Paragraph(NoteNode.Create(NodeKind.InlineUIContainer,
                NoteNode.Image(new NotePicture(Png, "png")).With("ToolTip", Attachments.Marker(r.Kind, r.Hash)).With("Width", "1").With("Height", "1"))));
            long id = NoteStore.Create("Runbook");
            var note = NoteNode.Create(NodeKind.Section, [NoteNode.Paragraph(NoteNode.Run("Call first.")), .. chips]);
            NoteStore.SaveEditorState(id, "Runbook", NotePackage.Write(note), NoteText.Of(note), [], recordings);
            _ = new Settings(Path.Combine(Folder, "settings.json")) { ["LastNote"] = NoteStore.ActiveDbFile + "|" + id };
            Directory.CreateDirectory(Path.Combine(Folder, "speech"));
            File.WriteAllText(Path.Combine(Folder, "speech", "ggml-base.en.bin"), "a model");
            return id;
        }

        private static MemoryStream Export(Phone phone, long id, string kind)
        {
            var file = new MemoryStream();
            phone.Host.Picks = _ => file;
            Sheets.Note(phone.App, NoteStore.GetNote<NoteRecord>(id)!);
            phone.Settle();
            phone.Tap("Share");
            phone.Tap(kind);
            phone.Settle();
            return file;
        }

        private static string Text(MemoryStream file) => System.Text.Encoding.UTF8.GetString(file.ToArray());

        [Fact]
        public async Task APageGetsTheSoundOrTheWordsAndTheLastChoiceIsMarked()
        {
            var recording = Recording(2);
            NoteStore.KeepTranscript(recording, Words);
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                var file = Export(phone, id, "Web page (*.html)");
                phone.Picture("80-choice");
                phone.Tap(phone.App.Kit.Chosen("As sound"));   // so nobody has to change it
                await phone.Until(() => phone.Shows("Exported to Runbook.html"));
                Assert.Contains("<audio controls=\"controls\" src=\"data:audio/wav;base64," + Convert.ToBase64String(recording.Payload), Text(file));
                Assert.DoesNotContain(Words, Text(file));

                file = Export(phone, id, "Web page (*.html)");
                phone.Tap("As text");
                await phone.Until(() => file.ToArray().Length > 0);
                Assert.Contains("Recording, 0:02<br/>" + Words, Text(file));
                Assert.DoesNotContain("<audio", Text(file));
                Assert.Equal("text", phone.App.Settings["ExportRecordings"]);
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Theory]
        [InlineData("Text file (*.txt)")]
        [InlineData("Rich text (*.rtf)")]
        [InlineData("Markdown (*.md)")]
        public async Task TheOthersGetTheWordsWithoutAQuestion(string kind)
        {
            var recording = Recording(2);
            NoteStore.KeepTranscript(recording, Words);
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                var file = Export(phone, id, kind);
                await phone.Until(() => phone.Shows("Exported to Runbook."));
                Assert.False(phone.Shows("images skipped"));
                Assert.Contains("Recording, 0:02", Text(file));
                Assert.Contains(Words, Text(file));
            }, 360, 720);
        }

        [Fact]
        public async Task OnesWithoutWordsAreTranscribedFirst()
        {
            long id = Start(Recording(2), Recording(3));
            await Phone.Run(Folder, async phone =>
            {
                int heard = 0;
                using var busy = new ManualResetEventSlim();
                phone.Host.Listener!.Hears = (_, _, step) => { step(40); busy.Wait(); return ++heard == 1 ? "The first one." : "The second one."; };
                var file = Export(phone, id, "Text file (*.txt)");
                Assert.True(phone.Shows("Recordings without a transcription: 2"));
                phone.Picture("80-missing");
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("1/2 40%"));
                phone.Picture("80-working");
                Assert.True(phone.Host.IsAwake);
                busy.Set();
                await phone.Until(() => phone.Shows("Exported to Runbook.txt"));
                Assert.False(phone.Host.IsAwake);
                Assert.Contains("Recording, 0:02\r\nThe first one.\r\nRecording, 0:03\r\nThe second one.", Text(file));

                file = Export(phone, id, "Text file (*.txt)");   // they are kept, so nobody is asked again
                await phone.Until(() => file.ToArray().Length > 0);
                Assert.Equal(2, heard);
            }, 360, 720);
        }

        [Fact]
        public async Task TheyCanGoWithoutAndTheFileSaysSo()
        {
            long id = Start(Recording(2));
            await Phone.Run(Folder, async phone =>
            {
                var file = Export(phone, id, "Text file (*.txt)");
                phone.Tap("Export anyway");
                await phone.Until(() => phone.Shows("Exported to Runbook.txt"));
                Assert.Contains("Recording, 0:02, not transcribed", Text(file));
            }, 360, 720);
        }

        [Fact]
        public async Task CallingItOffWritesNothing()
        {
            long id = Start(Recording(2));
            await Phone.Run(Folder, async phone =>
            {
                using var busy = new ManualResetEventSlim();
                phone.Host.Listener!.Hears = (_, _, step) => { busy.Wait(); return step(20) ? Words : null; };
                var file = Export(phone, id, "Text file (*.txt)");
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("Transcribing"));
                phone.Tap("Stop transcribing");
                busy.Set();
                await phone.Until(() => phone.Host.Listener.Open == 0 && !phone.Host.IsAwake);
                Assert.Null(phone.App.Front);
                Assert.Empty(file.ToArray());
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        /// <summary>A PC stores its recordings as FLAC, which only Android itself can read here. That can take a while,
        /// and there is something to see and to stop meanwhile.</summary>
        [Fact]
        public async Task ARecordingFromAPcIsReadBehindThePercentage()
        {
            var recording = new Attachment(AttachmentKind.Recording, [.. "fLaC"u8, 1, 2, 3], 2000);
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                using var read = new ManualResetEventSlim();
                (phone.Host.Ears.Reads, phone.Host.Ears.Decoded) = (read, WavEdit.FromPcm(TestSound.Tone(2000, 0.5)));
                phone.Host.Listener!.Hears = (_, _, _) => Words;
                var editor = phone.App.Note.Editor!;
                phone.App.Note.Transcribe(new(1, 0), editor.PictureAt(new(1, 0))!, recording);
                phone.Settle();
                Assert.True(phone.Shows("Transcribing... 0%"));
                phone.Tap("Stop transcribing");
                Assert.Null(phone.App.Front);
                read.Set();

                var file = Export(phone, id, "Text file (*.txt)");
                phone.Tap("Transcribe");
                await phone.Until(() => file.ToArray().Length > 0);
                Assert.Contains(Words, Text(file));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Fact]
        public async Task StoppingALongOneKeepsItsWordsAndItIsOfferedAgain()
        {
            byte[] speech = TestSound.Tone(20_000, 0.5);
            byte[] wav = WavEdit.FromPcm([.. speech, .. new byte[4 * 32_000], .. speech]);
            var recording = new Attachment(AttachmentKind.Recording, wav, WavEdit.DurationMs(wav));
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                using var busy = new ManualResetEventSlim();
                int part = 0;
                phone.Host.Listener!.Hears = (_, _, step) => { if (++part == 1) return "The first part."; busy.Wait(); return step(20) ? "The second part." : null; };
                var file = Export(phone, id, "Text file (*.txt)");
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("53%"));   // where the second part begins
                phone.Tap("Stop transcribing");
                busy.Set();
                await phone.Until(() => phone.Host.Listener.Open == 0);
                Assert.Empty(file.ToArray());
                Assert.Equal("The first part.\n\n[Stopped at 0:20 of 0:44]", phone.App.Note.Current!.Held(recording.Hash)?.Transcript ?? NoteStore.GetAttachment(recording.Hash)!.Transcript);

                part = 0;
                file = Export(phone, id, "Text file (*.txt)");
                Assert.True(phone.Shows("Recordings without a transcription: 1"));
                phone.Tap("Transcribe");
                await phone.Until(() => file.ToArray().Length > 0);
                Assert.Contains("The first part.\r\n\r\nThe second part.", Text(file));
                Assert.DoesNotContain("Stopped", Text(file));
            }, 360, 720);
        }

        /// <summary>Its words so far are stored before the notepad is closed. Leaving counts too, because the system may
        /// end the app then.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task LockingOrLeavingWhileALongOneIsTranscribedKeepsItsWords(bool locks)
        {
            byte[] speech = TestSound.Tone(20_000, 0.5);
            byte[] wav = WavEdit.FromPcm([.. speech, .. new byte[4 * 32_000], .. speech]);
            var recording = new Attachment(AttachmentKind.Recording, wav, WavEdit.DurationMs(wav));
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                NoteStore.SetPassword("correct horse");
                using var busy = new ManualResetEventSlim();
                int part = 0;
                phone.Host.Listener!.Hears = (_, _, step) => { if (++part == 1) return "The first part."; busy.Wait(20_000); return step(20) ? "The second part." : null; };
                try
                {
                    var file = Export(phone, id, "Text file (*.txt)");
                    phone.Tap("Transcribe");
                    await phone.Until(() => phone.Shows("53%"));
                    if (locks) phone.App.Lock(); else phone.App.Left();
                    if (locks) NoteStore.Open("correct horse");
                    Assert.Equal("The first part.\n\n[Stopped at 0:20 of 0:44]", NoteStore.GetAttachment(recording.Hash)!.Transcript);
                    Assert.Empty(file.ToArray());
                    Assert.Empty(phone.Host.Problems);
                }
                finally { busy.Set(); }
            }, 360, 720);
        }

        /// <summary>The process can stay when the window goes, so nothing may go on listening to the recording then.</summary>
        [Fact]
        public async Task ATranscriptionEndsWithItsWindow()
        {
            long id = Start(Recording(2));
            await Phone.Run(Folder, async phone =>
            {
                bool over = false;
                var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                phone.Host.Listener!.Hears = (_, _, step) =>
                {
                    while (step(40) && !Volatile.Read(ref over)) Thread.Sleep(5);
                    if (!Volatile.Read(ref over)) ended.TrySetResult();
                    return null;
                };
                Export(phone, id, "Text file (*.txt)");
                phone.Tap("Transcribe");
                await phone.Until(() => phone.Shows("40%"));
                phone.Gone();
                try { await ended.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
                finally { Volatile.Write(ref over, true); }
                for (int i = 0; i < 250 && phone.Host.IsAwake; i++) await Task.Delay(20);
                Assert.False(phone.Host.IsAwake);
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        /// <summary>The page with the speech models closes with the lock. Nothing of the export may come up in front of the
        /// password then, or write the note.</summary>
        [Fact]
        public async Task LockingWhileASpeechModelIsChosenEndsTheExport()
        {
            long id = Start(Recording(2));
            File.Delete(Path.Combine(Folder, "speech", "ggml-base.en.bin"));
            await Phone.Run(Folder, phone =>
            {
                NoteStore.SetPassword("correct horse");
                var file = Export(phone, id, "Text file (*.txt)");
                phone.Tap("Transcribe");
                Assert.IsType<SpeechPage>(phone.App.Front);
                phone.App.Lock();
                phone.Settle();
                Assert.IsType<UnlockPage>(phone.App.Front);
                Assert.Empty(file.ToArray());
            }, 360, 720);
        }

        // The file that is picked: says which thread writes it, waits, and goes wrong.
        private sealed class Picked(Exception? problem = null) : MemoryStream
        {
            internal ManualResetEventSlim Go { get; } = new();
            internal int Thread { get; private set; }

            // A MemoryStream that somebody derives from sends its other Write through this one.
            public override void Write(byte[] buffer, int offset, int count)
            {
                Thread = Environment.CurrentManagedThreadId;
                Go.Wait(5_000);
                if (problem != null) throw problem;
                base.Write(buffer, offset, count);
            }
        }

        private static async Task<Picked> ExportSound(Phone phone, long id, Picked file)
        {
            phone.Host.Picks = _ => file;
            Sheets.Note(phone.App, NoteStore.GetNote<NoteRecord>(id)!);
            phone.Settle();
            phone.Tap("Share");
            phone.Tap("Web page (*.html)");
            phone.Tap(phone.App.Kit.Chosen("As sound"));
            await phone.Until(() => file.Thread != 0);
            return file;
        }

        /// <summary>An hour of sound takes a phone a while. The screen says so meanwhile, and a lock waits for the file.</summary>
        [Fact]
        public async Task APageWithSoundIsWrittenBesideTheScreen()
        {
            var recording = Recording(3);
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                NoteStore.SetPassword("correct horse");
                var file = await ExportSound(phone, id, new());
                Assert.NotEqual(Environment.CurrentManagedThreadId, file.Thread);
                Assert.True(phone.Shows(phone.App.Kit.W["Phone_Working"]));
                phone.App.Lock();
                Assert.True(NoteStore.IsOpen);
                file.Go.Set();
                await phone.Until(() => phone.App.Front is UnlockPage);
                Assert.EndsWith("</body></html>", Text(file));
                Assert.Contains(Convert.ToBase64String(recording.Payload), Text(file));
                Assert.Empty(phone.Host.Problems);
            }, 360, 720);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task APageThatDoesNotFitSaysSoAndTheAppStillLocks(bool memory)
        {
            long id = Start(Recording(3));
            await Phone.Run(Folder, async phone =>
            {
                NoteStore.SetPassword("correct horse");
                var file = new Picked(memory ? new OutOfMemoryException("There is no room.") : new IOException("There is no room."));
                file.Go.Set();
                await ExportSound(phone, id, file);
                await phone.Until(() => phone.Shows("There is no room."));
                Assert.Null(phone.App.Front);
                phone.App.Lock();
                Assert.IsType<UnlockPage>(phone.App.Front);
            }, 360, 720);
        }

        [Fact]
        public async Task ACopySaysWhatTheRecordingSaysAndAPasteHereKeepsTheRecording()
        {
            var recording = Recording(2);
            long id = Start(recording);
            await Phone.Run(Folder, async phone =>
            {
                var editor = phone.App.Note.Editor!;
                var surface = phone.App.Note.Surface!;
                editor.SelectAll();
                Assert.True(await surface.Copy());
                phone.Settle();
                Assert.Contains(phone.Texts(), t => t.StartsWith("Copied. A recording in it has no transcription yet.", StringComparison.Ordinal));
                NoteStore.KeepTranscript(phone.App.Note.Current!.Held(recording.Hash)!, Words);
                await surface.Copy();
                string? copied = await TopLevel.GetTopLevel(surface)!.Clipboard!.TryGetTextAsync();
                Assert.Equal(["Call first.", "Recording, 0:02", Words], copied!.TrimEnd().Split(Environment.NewLine));

                editor.MoveTo(editor.EndOfNote);
                await surface.Paste();
                Assert.Equal(2, editor.Note.Descendants().Count(n => n.Kind == NodeKind.Image));
            }, 360, 720);
        }
    }
}
