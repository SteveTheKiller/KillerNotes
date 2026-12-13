using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What the panel lists, the databases it offers, and when they lock.</summary>
    public sealed class PanelDataTests : WithDatabase
    {
        private readonly Dictionary<string, string?> _settings = [];

        public PanelDataTests()
        {
            EngineHost.GetSetting = name => _settings.GetValueOrDefault(name);
            EngineHost.SetSetting = (name, value) => _settings[name] = value;
        }

        public override void Dispose()
        {
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
        }

        private static string Show(string search = "", bool trashCollapsed = false, bool subgroupsOnTop = true) =>
            string.Join("\n", NoteList.Rows(search, "title-asc", trashCollapsed, subgroupsOnTop).Select(row => new string('|', row.Bars.Count) + row switch
            {
                GroupRow g => $"[{g.Name} {g.Count}{(g.Collapsed ? " closed" : "")}]",
                NoteRow n => n.Note.Title,
                TrashRow t => $"[trash {t.Count}]",
                _ => "?",
            }));

        private static long Note(string title, string group = "")
        {
            long id = Add(title, Notes.From("<P>about " + title + "</P>"));
            if (group.Length > 0) NoteStore.SetNoteGroup(id, group);
            return id;
        }

        [Fact]
        public void GroupsComeFirstThenLooseNotesThenTheTrash()
        {
            NoteStore.AddGroup("Work");
            NoteStore.AddGroup(NoteStore.GroupPath("Work", "Clients"), "Work");
            Note("plan", "Work");
            NoteStore.SetPinned(Note("zebra", "Work"), true);
            Note("Northwind", NoteStore.GroupPath("Work", "Clients"));
            Note("loose");
            NoteStore.Trash(Note("gone"));

            Assert.Equal("|[Work 2]\n||[Clients 1]\n||Northwind\n|zebra\n|plan\nloose\n[trash 1]\ngone", Show());
            Assert.Equal("|[Work 2]\n|zebra\n|plan\n||[Clients 1]\n||Northwind\nloose\n[trash 1]", Show(trashCollapsed: true, subgroupsOnTop: false));

            NoteStore.SetGroupCollapsed("Work", true);
            Assert.Equal("|[Work 2 closed]\nloose\n[trash 1]\ngone", Show());
            Assert.Equal("Northwind", Show("northw"));
        }

        [Fact]
        public async Task ACopyOfADesktopDatabaseBecomesOneOfItsOwn()
        {
            Note("from the desktop");
            NoteStore.SetPassword("test-password-1");
            NoteStore.Close();
            byte[] file = File.ReadAllBytes(Path.Combine(Folder, "notes.db"));

            string name = await Databases.Import(new MemoryStream(file), "notes.kndb");
            Assert.Equal("notes-2.db", name);
            Assert.Equal([("notes-2.db", true, false), ("notes.db", true, true)], Databases.All().Select(d => (d.File, d.IsEncrypted, d.IsActive)).OrderBy(d => d.File, StringComparer.Ordinal));

            Databases.Choose(name);
            Assert.ThrowsAny<Exception>(() => NoteStore.Open("wrong"));
            NoteStore.Open("test-password-1");
            Assert.Equal("from the desktop", Show());

            Assert.Equal("Work notes.db", Databases.Rename(name, " Work: notes? "));
            Assert.Equal("Work notes.db", NoteStore.ActiveDbFile);
            Assert.Throws<IOException>(() => Databases.Rename("Work notes.db", "notes"));
            NoteStore.Open("test-password-1");
            Assert.Equal("from the desktop", Show());
            Databases.Delete("Work notes.db");
            Assert.Equal(["notes.db"], Databases.All().Select(d => d.File));
        }

        [Fact]
        public async Task AFileThatIsNoDatabaseIsRefusedAndLeavesNothingBehind()
        {
            foreach (byte[] wrong in new byte[][] { [], [0xFF, 0xD8, 1, 2, 3], [.. Enumerable.Repeat((byte)7, 5000)] })
                await Assert.ThrowsAsync<InvalidDataException>(() => Databases.Import(new MemoryStream(wrong), "picture.db"));
            Assert.Equal(["notes.db"], Directory.GetFiles(Folder).Select(Path.GetFileName));
        }

        [Fact]
        public void AProtectedDatabaseLocksAfterAWhileInAnotherApp()
        {
            var clock = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
            var settings = new Settings(Path.Combine(Folder, "settings.json"));
            var rules = new LockRules(settings, () => clock);
            bool Away(double minutes) { Assert.False(rules.Left()); clock = clock.AddMinutes(minutes); return rules.Returned(); }

            Assert.False(Away(60));   // no password, nothing to lock
            Assert.False(rules.ScreenLocked());

            NoteStore.SetPassword("test-password-1");
            Assert.False(Away(4.9));
            Assert.True(Away(5));
            Assert.True(Away(-30));
            Assert.False(rules.Returned());   // it never left
            Assert.True(rules.ScreenLocked());

            settings.Set(LockRules.AfterMinutes, -1);
            settings.Set(LockRules.OnScreenLock, false);
            Assert.False(Away(1000));
            Assert.False(rules.ScreenLocked());
            settings.Set(LockRules.AfterMinutes, 0);
            Assert.True(rules.Left());
        }
    }
}
