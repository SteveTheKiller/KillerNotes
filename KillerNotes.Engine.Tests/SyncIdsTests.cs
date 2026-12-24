using KillerNotes.Models;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The permanent IDs that sync gives notes, groups and tags, in tables of their own.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class SyncIdsTests : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-sync-" + Guid.NewGuid().ToString("N"))).FullName;

        public SyncIdsTests() => OpenIn("pc");

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        private void OpenIn(string device, string? password = null)
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, device)).FullName;
            NoteStore.Open(password);
        }

        private void CopyTo(string device)
        {
            string from = NoteStore.DbPath;
            NoteStore.Close();
            string to = Directory.CreateDirectory(Path.Combine(_folder, device)).FullName;
            File.Copy(from, Path.Combine(to, Path.GetFileName(from)));
        }

        /// <summary>The names of everything in the file, as an older version finds it.</summary>
        private static List<string> Schema()
        {
            using var db = new SqliteConnection($"Data Source={NoteStore.DbPath};Mode=ReadOnly;Pooling=False");
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT type || ' ' || name || ' ' || COALESCE(sql, '') FROM sqlite_master ORDER BY 1";
            using var r = cmd.ExecuteReader();
            var found = new List<string>();
            while (r.Read()) found.Add(r.GetString(0));
            return found;
        }

        private static string Note(long id) => NoteStore.NoteSyncId(id) ?? throw new InvalidOperationException($"Note {id} has no ID.");
        private static string Group(string path) => NoteStore.GroupSyncId(path) ?? throw new InvalidOperationException($"{path} has no ID.");
        private static string Tag(string name) => NoteStore.TagSyncId(name) ?? throw new InvalidOperationException($"{name} has no ID.");

        [Fact]
        public void ANotepadWithoutSyncHasNothingNew()
        {
            long id = NoteStore.Create("a");
            NoteStore.Open();
            Assert.False(NoteStore.HasSyncIds);
            Assert.Null(NoteStore.NoteSyncId(id));
            Assert.DoesNotContain(Schema(), s => s.Contains("sync_"));
        }

        [Fact]
        public void ACopiedNotepadGetsTheSameIds()
        {
            long a = NoteStore.Create("a"), b = NoteStore.Create("b");
            NoteStore.AddGroup("Work");
            NoteStore.AddTag("Later", "#123456");
            CopyTo("phone");

            OpenIn("pc");
            NoteStore.CreateSyncIds();
            string[] pc = [Note(a), Note(b), Group("Work"), Tag("Later")];
            OpenIn("phone");
            NoteStore.CreateSyncIds();

            Assert.Equal(pc, new[] { Note(a), Note(b), Group("Work"), Tag("Later") });
            Assert.Equal(4, pc.Distinct().Count());
            Assert.All(pc, id => Assert.Matches("^[0-9a-f]{32}$", id));
        }

        [Fact]
        public void WhatIsAddedLaterIsDifferentOnEachDevice()
        {
            NoteStore.CreateSyncIds();
            CopyTo("phone");
            var ids = new List<string>();
            foreach (string device in new[] { "pc", "phone" })
            {
                OpenIn(device);
                NoteStore.AddGroup("New");
                NoteStore.AddTag("New", "");
                ids.AddRange([Note(NoteStore.Create("new")), Group("New"), Tag("New")]);
            }
            Assert.Equal(6, ids.Distinct().Count());
        }

        [Fact]
        public void IdsStayWhenTheAppStartsAgainOrThePasswordChanges()
        {
            long id = NoteStore.Create("a");
            NoteStore.CreateSyncIds();
            long later = NoteStore.Create("later");
            string[] before = [Note(id), Note(later)];

            NoteStore.CreateSyncIds();
            NoteStore.SetPassword("correct horse");
            Assert.Equal(before, new[] { Note(id), Note(later) });
            NoteStore.Open("correct horse");
            Assert.Equal(before, new[] { Note(id), Note(later) });
            Assert.NotEqual(Note(id), Note(NoteStore.Create("after")));
        }

        [Fact]
        public void ARenamedOrMovedGroupKeepsItsId()
        {
            string child = NoteStore.GroupPath("Work", "Clients"), renamed = NoteStore.GroupPath("Office", "Clients");
            NoteStore.AddGroup("Work");
            NoteStore.AddGroup(child, "Work");
            NoteStore.AddGroup("Home");
            NoteStore.CreateSyncIds();
            string work = Group("Work"), clients = Group(child);

            NoteStore.RenameGroup("Work", "Office");
            Assert.Equal((work, clients), (Group("Office"), Group(renamed)));
            NoteStore.RenameGroup("Office", "OFFICE");
            Assert.Equal(work, Group("OFFICE"));
            Assert.True(NoteStore.MoveGroup("OFFICE", "Home", null));
            Assert.Equal(work, Group(NoteStore.GroupPath("Home", "OFFICE")));

            NoteStore.AddGroup("Work");   // the name is free again, for another group
            Assert.NotEqual(work, Group("Work"));
        }

        [Fact]
        public void ANameThatADeletedGroupOrTagHadCanBeUsedAgain()
        {
            NoteStore.AddGroup("Old");
            NoteStore.AddGroup("Work");
            NoteStore.AddTag("old", "");
            NoteStore.AddTag("work", "");
            NoteStore.CreateSyncIds();
            string work = Group("Work"), tag = Tag("work");

            NoteStore.DeleteGroup("Old");
            NoteStore.RenameGroup("Work", "Old");
            NoteStore.DeleteTag("old");
            NoteStore.RenameTag("work", "Old");

            Assert.Equal((work, tag), (Group("Old"), Tag("old")));
            Assert.Null(NoteStore.GroupSyncId("Work"));
        }

        [Fact]
        public void UndoGivesTheSameIdBack()
        {
            NoteStore.AddGroup("Work");
            NoteStore.CreateSyncIds();
            long id = NoteStore.Create("a");
            string note = Note(id), group = Group("Work");

            var row = NoteStore.CaptureRow(id) ?? throw new InvalidOperationException("The note is gone.");
            NoteStore.Delete(id);
            Assert.Null(NoteStore.NoteSyncId(id));
            NoteStore.RestoreRow(row);
            var undo = NoteStore.DeleteGroupWithUndo("Work") ?? throw new InvalidOperationException("Nothing to undo.");
            Assert.Null(NoteStore.GroupSyncId("Work"));
            undo();

            Assert.Equal((note, group), (Note(id), Group("Work")));
        }

        [Fact]
        public void ANoteThatGetsADeletedNotesNumberIsAnotherNote()
        {
            NoteStore.CreateSyncIds();
            long id = NoteStore.Create("a");
            NoteStore.SetTimestamps(id, new DateTime(2026, 1, 2), new DateTime(2026, 1, 2));
            string first = Note(id);
            NoteStore.DeleteForever(id);
            NoteStore.Open();   // the number is free again in the next session

            Assert.Equal(id, NoteStore.Create("b"));
            Assert.NotEqual(first, Note(id));
        }

        [Fact]
        public void NamesThatOnlyDifferInCaseOutsideEnglishAreDifferentGroups()
        {
            NoteStore.AddGroup("Ämter");
            NoteStore.AddGroup("ämter");
            NoteStore.CreateSyncIds();
            Assert.NotEqual(Group("Ämter"), Group("ämter"));
            Assert.Equal(2, NoteStore.ListGroups().Count);
        }

        [Fact]
        public void TakingTheIdsOutLeavesTheNotepadAsItWas()
        {
            long id = NoteStore.Create("a");
            var before = Schema();
            NoteStore.CreateSyncIds();
            Assert.NotEqual(before, Schema());
            NoteStore.RemoveSyncIds();

            Assert.Equal(before, Schema());
            NoteStore.AddGroup("Work");
            NoteStore.RenameGroup("Work", "Home");
            Assert.Equal("a", Assert.Single(NoteStore.List<NoteRecord>()).Title);
            Assert.Null(NoteStore.NoteSyncId(id));
        }

        [Fact]
        public void ASharedNoteCarriesNoId()
        {
            long id = NoteStore.Create("a");
            NoteStore.CreateSyncIds();
            string file = Path.Combine(_folder, "shared.knote");
            NoteStore.ExportNote(id, file, null);
            using (var db = new SqliteConnection($"Data Source={file};Mode=ReadOnly;Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE name LIKE '%sync%'";
                Assert.Equal(0L, cmd.ExecuteScalar());
            }
            NoteStore.ImportNotes(file, null);
            var notes = NoteStore.List<NoteRecord>();
            Assert.Equal(2, notes.Select(n => Note(n.Id)).Distinct().Count());
        }
    }
}
