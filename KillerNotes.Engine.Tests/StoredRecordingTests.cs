using KillerNotes.Models;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>Every save of a note names all of its drawings and recordings. One the database has already is written
    /// only once, because a long recording takes a while and an autosave comes every few seconds.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class StoredRecordingTests : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-rec-" + Guid.NewGuid().ToString("N"))).FullName;
        private static readonly Attachment Recording = new(AttachmentKind.Recording, [1, 2, 3, 4], 12_000);

        public StoredRecordingTests()
        {
            NoteStore.DbDirOverride = _folder;
            NoteStore.Open();
            // Counts what is written, from outside.
            Sql("CREATE TABLE written(hash TEXT); CREATE TRIGGER count_written AFTER INSERT ON attachments BEGIN INSERT INTO written VALUES (new.hash); END");
        }

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        private static object? Sql(string text)
        {
            using var db = new SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = text;
            return command.ExecuteScalar();
        }

        private static long Written() => (long)Sql("SELECT count(*) FROM written")!;

        private static byte[] Body(string text) => Packages.With(
            $"<Section><Paragraph><Run>{text}</Run></Paragraph><BlockUIContainer><Image ToolTip=\"{Attachments.Marker(Recording.Kind, Recording.Hash)}\"/></BlockUIContainer></Section>");

        private static void Save(long id, string text, params Attachment[] attachments) =>
            NoteStore.SaveEditorState(id, "Note", Body(text), text, [], attachments);

        [Fact]
        public void ARecordingIsWrittenOnceHoweverOftenTheNoteIsSaved()
        {
            long id = NoteStore.Create("Note");
            for (int i = 0; i < 3; i++) Save(id, "text " + i, Recording);

            Assert.Equal(1, Written());
            Assert.Equal(Recording.Payload, NoteStore.GetAttachment(Recording.Hash)!.Payload);
        }

        [Fact]
        public void ARecordingReadFromTheNotepadIsNotWrittenBack()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording);
            NoteStore.Open();
            var stored = NoteStore.GetAttachment(Recording.Hash)!;

            Save(id, "more text", stored);

            Assert.Equal(1, Written());
        }

        [Fact]
        public void OneThatWentWithItsNoteIsWrittenAgain()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording);
            NoteStore.DeleteForever(id);
            Assert.Null(NoteStore.GetAttachment(Recording.Hash));

            Save(NoteStore.Create("Another"), "text", Recording);

            Assert.Equal(Recording.Payload, NoteStore.GetAttachment(Recording.Hash)!.Payload);
        }

        [Fact]
        public void ADamagedOneIsPutRight()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording);
            NoteStore.Close();
            Sql("UPDATE attachments SET payload = x'09090909'");
            NoteStore.Open();
            Assert.Null(NoteStore.GetAttachment(Recording.Hash));

            Save(id, "more text", Recording);

            Assert.Equal(Recording.Payload, NoteStore.GetAttachment(Recording.Hash)!.Payload);
        }

        [Fact]
        public void OneDamagedWhileTheNotepadIsOpenIsPutRightOnceThatShows()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording);
            Sql("UPDATE attachments SET payload = x'09090909'");
            Assert.Null(NoteStore.GetAttachment(Recording.Hash));

            Save(id, "more text", Recording);

            Assert.Equal(Recording.Payload, NoteStore.GetAttachment(Recording.Hash)!.Payload);
        }

        [Fact]
        public void AnotherLengthForTheSameSoundIsStored()
        {
            long id = NoteStore.Create("Note");
            Save(id, "text", Recording);
            Save(id, "text", new Attachment(AttachmentKind.Recording, Recording.Payload, 13_000));

            Assert.Equal(13_000, NoteStore.GetAttachment(Recording.Hash)!.DurationMs);
        }
    }
}
