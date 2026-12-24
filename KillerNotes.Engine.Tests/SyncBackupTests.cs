using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The backups that sync makes by itself, right before it lets another device in.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class SyncBackupTests : IDisposable
    {
        private static readonly DateTime Monday = new(2026, 12, 14, 9, 30, 0);
        private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-engine-" + Guid.NewGuid().ToString("N"))).FullName;

        public SyncBackupTests()
        {
            NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, "one")).FullName;
            NoteStore.Open();
        }

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        private string Other => Directory.CreateDirectory(Path.Combine(_folder, "two")).FullName;
        private static string Db(string name) => Path.Combine(NoteStore.DbDir, name);
        private static void Make(int day) => SyncBackup.Make(NoteStore.CaptureBackupSource()!.Value, NoteStore.ActiveDbFile, Monday.AddDays(day));
        private static IEnumerable<string> Of(string database) => SyncBackup.Of(database).Select(Path.GetFileName)!;

        private static long Count(string path, string? password)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, Password = password ?? "" }.ConnectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT count(*) FROM notes";
            return (long)command.ExecuteScalar()!;
        }

        [Fact]
        public void TheNewestTwoStayBesideTheNotepad()
        {
            Assert.Empty(SyncBackup.Of("notes.db"));
            NoteStore.Create("Plan");
            for (int day = 0; day < 3; day++) Make(day);
            string half = Path.Combine(NoteStore.DbDir, "sync-backups", "~a1b2c3");
            File.WriteAllText(half, "the app ended in the middle of it");
            File.SetLastWriteTimeUtc(half, DateTime.UtcNow.AddHours(-2));
            Make(2);   // a second one in the same minute
            Assert.Equal(["notes-2026-12-16-0930-02.kndb", "notes-2026-12-16-0930.kndb"], Of("notes.db"));
            Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(half)!).Length);
            Assert.All(SyncBackup.Of("notes.db"), path => Assert.Equal(1, Count(path, null)));
            Assert.Empty(SyncBackup.Of("note.db"));   // another notepad's
        }

        /// <summary>Somebody who gives the notepad a password wants no copy without one, and must not need an old one years later.</summary>
        [Fact]
        public void TheyGetTheNotepadsNewPassword()
        {
            NoteStore.Create("Plan");
            Make(0);
            string file = NoteStore.ActiveDbFile, path = Assert.Single(SyncBackup.Of(file));
            foreach (var (was, now) in new (string?, string?)[] { (null, "hunter2"), ("hunter2", "hunter3"), ("hunter3", "") })
            {
                NoteStore.SetPassword(now);
                Assert.Equal(0, SyncBackup.NewPassword(SyncBackup.Of(file), was, now));
                Assert.Equal([path], SyncBackup.Of(file));
                Assert.Equal(1, Count(path, now));
                Assert.Throws<SqliteException>(() => Count(path, was is null ? null : was + "?"));
            }
        }

        [Fact]
        public void OneThatCannotGetThePasswordIsNotLeftWithoutAny()
        {
            Make(0);
            string open = SyncBackup.Of(NoteStore.ActiveDbFile)[0];
            NoteStore.SetPassword("an old one");
            Make(1);
            string locked = SyncBackup.Of(NoteStore.ActiveDbFile)[0];
            // One that can still be read here and there, and one whose password nobody has given.
            using (var file = File.OpenWrite(open)) file.SetLength(file.Length / 2);
            Assert.Equal(1, SyncBackup.NewPassword([open, locked], null, "hunter2"));
            Assert.Equal([locked], SyncBackup.Of(NoteStore.ActiveDbFile));
            Assert.Equal(0, Count(locked, "an old one"));
        }

        /// <summary>Somebody who forgot the password starts with an empty notepad and keeps the locked one, in case they remember.</summary>
        [Fact]
        public void TheyStayWithANotepadWhosePasswordIsForgotten()
        {
            NoteStore.SetPassword("forgotten");
            Make(0);
            string aside = NoteStore.ArchiveDatabase();
            Assert.Empty(SyncBackup.Of("notes.db"));
            Assert.Equal(0, Count(Assert.Single(SyncBackup.Of(aside)), "forgotten"));
        }

        [Fact]
        public void TheyGoWithTheNotepad()
        {
            Make(0);
            NoteStore.Close();
            SyncBackup.MoveDatabase(Db("notes.db"), Db("Work.db"));
            Assert.Empty(SyncBackup.Of("notes.db"));
            Assert.Equal(["Work-2026-12-14-0930.kndb"], Of("Work.db"));

            string there = Path.Combine(Other, "Work.db");
            SyncBackup.MoveDatabase(Db("Work.db"), there);
            Assert.True(File.Exists(there));
            Assert.Empty(SyncBackup.Of("Work.db"));
            Assert.Equal(["Work-2026-12-14-0930.kndb"], Of(there));
            Assert.Empty(Directory.GetFileSystemEntries(NoteStore.DbDir));

            SyncBackup.Delete(there);
            Assert.Equal([there], Directory.GetFileSystemEntries(Other));
        }

        [Fact]
        public void TheyStayWhenTheNotepadCannotBeMoved()
        {
            Make(0);
            NoteStore.Close();
            string there = Path.Combine(Other, "notes.db");
            File.WriteAllText(there, "another one");
            Assert.ThrowsAny<IOException>(() => SyncBackup.MoveDatabase(Db("notes.db"), there));
            Assert.Equal("another one", File.ReadAllText(there));
            Assert.Equal(["notes-2026-12-14-0930.kndb"], Of("notes.db"));
            Assert.Empty(SyncBackup.Of(there));
        }
    }
}
