using KillerNotes.Models;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>What a recording says is kept with the recording, for the exports that can't carry sound.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class TranscriptTests : IDisposable
    {
        private const string Words = "Bring the drill\nand the long bits";
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-said-" + Guid.NewGuid().ToString("N"))).FullName;

        public TranscriptTests() => Open("first");

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        private void Open(string notepad)
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, notepad)).FullName;
            NoteStore.Open();
        }

        private static Attachment Recording(byte last = 4) => new(AttachmentKind.Recording, [1, 2, 3, last], 12_000);

        private static void Sql(string text, string? path = null)
        {
            using var db = new SqliteConnection($"Data Source={path ?? NoteStore.DbPath};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = text;
            command.ExecuteNonQuery();
        }

        private static byte[] Body(string text, params Attachment[] recordings) => Packages.With(
            $"<Section><Paragraph><Run>{text}</Run></Paragraph>" + string.Concat(recordings.Select(r =>
                $"<BlockUIContainer><Image ToolTip=\"{Attachments.Marker(r.Kind, r.Hash)}\"/></BlockUIContainer>")) + "</Section>");

        private static void Save(long id, string text, params Attachment[] recordings) =>
            NoteStore.SaveEditorState(id, "Note", Body(text, recordings), text, [], recordings);

        private static string? Stored(Attachment recording) => NoteStore.GetAttachment(recording.Hash)?.Transcript;

        [Fact]
        public void OneForAStoredRecordingIsThereAtOnceAndAfterReopening()
        {
            Save(NoteStore.Create("Note"), "text", Recording());

            NoteStore.KeepTranscript(NoteStore.GetAttachment(Recording().Hash)!, Words);
            Assert.Equal(Words, Stored(Recording()));

            NoteStore.Open();
            Assert.Equal(Words, Stored(Recording()));
        }

        [Fact]
        public void OneForARecordingThatIsNotSavedYetIsStoredWithIt()
        {
            var recording = Recording();
            NoteStore.KeepTranscript(recording, Words);
            Save(NoteStore.Create("Another"), "a save in between cleans up");
            Assert.Null(NoteStore.GetAttachment(recording.Hash));

            Save(NoteStore.Create("Note"), "text", recording);

            Assert.Equal(Words, Stored(recording));
        }

        [Fact]
        public void ACorrectionReplacesItAndASaveWithAnOlderOneDoesNot()
        {
            long id = NoteStore.Create("Note");
            var old = Recording();
            NoteStore.KeepTranscript(old, "bring the grill");
            Save(id, "text", old);

            NoteStore.KeepTranscript(Recording(), Words);
            Save(id, "more text", old);

            Assert.Equal(Words, Stored(old));
        }

        [Fact]
        public void OneThatWasStoppedNeverReplacesMore()
        {
            string few = LongSpeech.Cut("Bring", "Stopped at 0:02 of 0:12"), more = LongSpeech.Cut("Bring the drill", "Stopped at 0:05 of 0:12");
            Save(NoteStore.Create("Note"), "text", Recording());
            Attachment Now() => NoteStore.GetAttachment(Recording().Hash)!;

            NoteStore.KeepTranscript(Now(), more);
            Assert.True(Now().NeedsWords);   // an export still offers to transcribe it
            NoteStore.KeepTranscript(Now(), few);
            Assert.Equal(more, Now().Transcript);
            string right = LongSpeech.Cut("The drill", "Stopped at 0:05 of 0:12");   // the same words, put right
            NoteStore.KeepTranscript(Now(), right);
            Assert.Equal(right, Now().Transcript);
            NoteStore.KeepTranscript(Now(), Words);
            Assert.False(Now().NeedsWords);
            NoteStore.KeepTranscript(Now(), more);
            Assert.Equal(Words, Now().Transcript);
        }

        [Fact]
        public void ItGoesWithItsRecording()
        {
            long id = NoteStore.Create("Note");
            var recording = Recording();
            NoteStore.KeepTranscript(recording, Words);
            Save(id, "text", recording);
            NoteStore.DeleteForever(id);

            Save(NoteStore.Create("Another"), "text", Recording());

            Assert.Null(Stored(recording));
        }

        [Fact]
        public void AnotherTakeHasNone()
        {
            long id = NoteStore.Create("Note");
            var before = Recording();
            NoteStore.KeepTranscript(before, Words);
            Save(id, "text", before);

            Assert.True(NoteStore.ReplaceRecordingMarker(id, before.Hash, Recording(5)));

            Assert.Null(Stored(Recording(5)));
        }

        [Fact]
        public void ItTravelsInASharedNote()
        {
            long id = NoteStore.Create("Note");
            var recording = Recording();
            NoteStore.KeepTranscript(recording, Words);
            Save(id, "text", recording);
            string file = Path.Combine(_folder, "shared.knote");
            NoteStore.ExportNote(id, file, null);

            Open("second");
            NoteStore.ImportNotes(file, null);

            Assert.Equal(Words, Stored(recording));
        }

        [Fact]
        public void OneOfYourOwnStaysWhenASharedNoteBringsAnother()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording());
            NoteStore.KeepTranscript(Recording(), "theirs");
            string file = Path.Combine(_folder, "shared.knote");
            NoteStore.ExportNote(id, file, null);
            NoteStore.KeepTranscript(Recording(), Words);

            NoteStore.ImportNotes(file, null);

            Assert.Equal(Words, Stored(Recording()));
        }

        [Fact]
        public void ASharedNoteFromAnOlderVersionComesInWithoutOne()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording());
            string file = Path.Combine(_folder, "shared.knote");
            NoteStore.ExportNote(id, file, null);
            Sql("DROP TABLE transcripts", file);

            Open("second");
            NoteStore.ImportNotes(file, null);

            Assert.Equal(Recording().Payload, NoteStore.GetAttachment(Recording().Hash)!.Payload);
            Assert.Null(Stored(Recording()));
        }

        [Fact]
        public void ANotepadOfAnOlderVersionCanBeReadWithoutTheTable()
        {
            // One that is opened to be read only doesn't get the table.
            Save(NoteStore.Create("Note"), "text", Recording());
            Sql("DROP TABLE transcripts");

            Assert.Equal(12_000, NoteStore.GetAttachment(Recording().Hash)!.DurationMs);
            Assert.Null(Stored(Recording()));
        }

        [Fact]
        public void TheFolderExportSeesIt()
        {
            var recording = Recording();
            NoteStore.KeepTranscript(recording, Words);
            Save(NoteStore.Create("Note"), "text", recording);

            using var source = NoteStore.OpenVaultSource();

            Assert.Equal(Words, source.GetAttachment(recording.Hash)!.Transcript);
        }

        [Fact]
        public void ACopyCarriesItAndAnOlderVersionStillReadsTheCopy()
        {
            var said = Recording();
            NoteStore.KeepTranscript(said, Words);

            var pasted = Attachments.Decode(Attachments.Encode([said, Recording(5)]));

            Assert.Equal([Words, null], pasted.Select(a => a.Transcript));
            Assert.Equal([said.Hash, Recording(5).Hash], pasted.Select(a => a.Hash));
            // An older version reads the recordings and stops there, and its own copies end there too.
            Assert.Null(Assert.Single(Attachments.Decode(Attachments.Encode([Recording()]))).Transcript);
        }
    }
}
