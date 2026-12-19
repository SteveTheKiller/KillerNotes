using KillerNotes.Engine.Tests;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Backups to a folder outside the app: a full copy of the open database, named so the Windows
    /// app finds it too, only the newest few kept, and a way back in as a database of its own.</summary>
    public sealed class BackupTests : WithDatabase
    {
        private readonly string _out = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-backups-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly string _cache = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-cache-" + Guid.NewGuid().ToString("N"))).FullName;

        public override void Dispose()
        {
            Directory.Delete(_out, recursive: true);
            Directory.Delete(_cache, recursive: true);
            base.Dispose();
        }

        /// <summary>A plain folder standing in for the one Android hands over.</summary>
        private sealed class DiskFolder(string path) : IBackupFolder
        {
            public Task<IReadOnlyList<string>> Names() =>
                Task.FromResult<IReadOnlyList<string>>([.. Directory.EnumerateFiles(path).Select(Path.GetFileName).OfType<string>()]);
            public Task<Stream> Create(string name) => Task.FromResult<Stream>(File.Create(Path.Combine(path, name)));
            public Task<Stream> Open(string name) => Task.FromResult<Stream>(File.OpenRead(Path.Combine(path, name)));
            public Task Delete(string name) { File.Delete(Path.Combine(path, name)); return Task.CompletedTask; }
        }

        private static readonly DateTime Monday = new(2026, 12, 14, 9, 30, 0);

        [Fact]
        public void TheNameIsTheDatabaseAndTheMinuteTheWindowsAppReadsAsABackupOfIt()
        {
            Assert.Equal("notes-2026-12-14-0930.kndb", PhoneBackup.FileName("notes.db", Monday));
            Assert.Equal("work stuff-2026-12-14-0930.kndb", PhoneBackup.FileName("work stuff.db", Monday));
        }

        [Fact]
        public void ABackupIsDueWhenThereWasNoneOrTheLastIsAsOldAsTheInterval()
        {
            Assert.True(PhoneBackup.IsDue(null, 1, Monday));
            Assert.False(PhoneBackup.IsDue(Monday.AddHours(-23), 1, Monday));
            Assert.True(PhoneBackup.IsDue(Monday.AddHours(-24), 1, Monday));
            Assert.False(PhoneBackup.IsDue(Monday.AddDays(-6), 7, Monday));
            Assert.True(PhoneBackup.IsDue(Monday.AddDays(-7), 7, Monday));
            Assert.False(PhoneBackup.IsDue(null, 0, Monday));   // off
        }

        [Fact]
        public void KeepingIsThreeFiveOrSevenAndFiveUntilChosen()
        {
            Assert.Equal([3, 5, 7], PhoneBackup.KeepChoices);
            Assert.Equal(5, PhoneBackup.Keep(null));
            Assert.Equal(5, PhoneBackup.Keep("10"));   // a number from elsewhere falls back
            Assert.Equal(7, PhoneBackup.Keep("7"));
        }

        [Fact]
        public async Task OnlyTheNewestBackupsOfThisDatabaseStayAndOthersAreLeftAlone()
        {
            Add("Plan", Notes.From("<P>first</P>"));
            File.WriteAllText(Path.Combine(_out, "other-2026-01-01-0000.kndb"), "x");
            File.WriteAllText(Path.Combine(_out, "holiday.jpg"), "x");
            var folder = new DiskFolder(_out);
            for (int day = 0; day < 7; day++) await PhoneBackup.Run(folder, _cache, Monday.AddDays(day), keep: 5);

            var mine = PhoneBackup.Of(await folder.Names(), NoteStore.ActiveDbFile);
            Assert.Equal(5, mine.Count);
            Assert.Equal(PhoneBackup.FileName(NoteStore.ActiveDbFile, Monday.AddDays(6)), mine[0]);
            Assert.Equal(PhoneBackup.FileName(NoteStore.ActiveDbFile, Monday.AddDays(2)), mine[^1]);
            Assert.True(File.Exists(Path.Combine(_out, "other-2026-01-01-0000.kndb")));
            Assert.True(File.Exists(Path.Combine(_out, "holiday.jpg")));
            Assert.Empty(Directory.EnumerateFiles(_cache));   // the staging copy is gone
        }

        /// <summary>The app is ended in the middle of the copy, so nothing after it ever happens.</summary>
        private sealed class CutOffFolder(string path) : IBackupFolder
        {
            private readonly DiskFolder _disk = new(path);
            public Task<IReadOnlyList<string>> Names() => _disk.Names();
            public async Task<Stream> Create(string name)
            {
                await using (var half = await _disk.Create(name)) half.Write(new byte[100]);
                return await new TaskCompletionSource<Stream>().Task;
            }
            public Task<Stream> Open(string name) => _disk.Open(name);
            public Task Delete(string name) => _disk.Delete(name);
        }

        [Fact]
        public async Task ABackupThatWasCutOffIsNoneAndCostsNoGoodOne()
        {
            var settings = new Dictionary<string, string>();
            (EngineHost.GetSetting, EngineHost.SetSetting, EngineHost.RemoveSetting) = (name => settings.GetValueOrDefault(name), (name, value) => settings[name] = value, name => settings.Remove(name));
            try
            {
                var folder = new DiskFolder(_out);
                for (int day = 0; day < 3; day++) await PhoneBackup.Run(folder, _cache, Monday.AddDays(day), keep: 3);
                string half = PhoneBackup.FileName(NoteStore.ActiveDbFile, Monday.AddDays(3));
                _ = PhoneBackup.Run(new CutOffFolder(_out), _cache, Monday.AddDays(3), keep: 3);
                for (int i = 0; i < 500 && !File.Exists(Path.Combine(_out, half)); i++) await Task.Delay(20);
                Assert.True(File.Exists(Path.Combine(_out, half)));

                Assert.DoesNotContain(half, PhoneBackup.Of(await folder.Names(), NoteStore.ActiveDbFile));   // nothing to bring back

                await PhoneBackup.Run(folder, _cache, Monday.AddDays(4), keep: 3);
                Assert.False(File.Exists(Path.Combine(_out, half)));
                Assert.Equal(new[] { 4, 2, 1 }.Select(day => PhoneBackup.FileName(NoteStore.ActiveDbFile, Monday.AddDays(day))),
                    PhoneBackup.Of(await folder.Names(), NoteStore.ActiveDbFile));
            }
            finally { (EngineHost.GetSetting, EngineHost.SetSetting, EngineHost.RemoveSetting) = (_ => null, (_, _) => { }, _ => { }); }
        }

        [Fact]
        public async Task TwoBackupsInOneMinuteBothStay()
        {
            var folder = new DiskFolder(_out);
            string first = await PhoneBackup.Run(folder, _cache, Monday, keep: 5);
            string second = await PhoneBackup.Run(folder, _cache, Monday, keep: 5);
            Assert.NotEqual(first, second);
            Assert.Equal(2, PhoneBackup.Of(await folder.Names(), NoteStore.ActiveDbFile).Count);
        }

        [Fact]
        public async Task ABackupOfALockedDatabaseOpensWithTheSamePasswordAndComesBackAsANewDatabase()
        {
            long id = Add("Plan", Notes.From("<P>the secret plan</P>"));
            NoteStore.SetPassword("hunter2");
            var folder = new DiskFolder(_out);
            string name = await PhoneBackup.Run(folder, _cache, Monday, keep: 5);

            // Encrypted on disk: a plain open of the copy fails.
            Assert.ThrowsAny<SqliteException>(() =>
            {
                using var plain = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_out, name), Pooling = false }.ConnectionString);
                plain.Open();
                using var c = plain.CreateCommand();
                c.CommandText = "SELECT count(*) FROM notes";
                c.ExecuteScalar();
            });

            string before = NoteStore.ActiveDbFile;
            string restored = await PhoneBackup.Restore(folder, name);
            Assert.NotEqual(before, restored);   // the database in use is never replaced
            Assert.True(Databases.Opens(restored, "hunter2"));
            Assert.Equal(before, NoteStore.ActiveDbFile);
            Assert.Contains("the secret plan", NoteStore.LoadPlain(id));
        }

        [Fact]
        public async Task AFileThatIsNoDatabaseIsNotRestored()
        {
            File.WriteAllText(Path.Combine(_out, "notes-2026-12-14-0930.kndb"), "not a database at all");
            await Assert.ThrowsAsync<InvalidDataException>(() => PhoneBackup.Restore(new DiskFolder(_out), "notes-2026-12-14-0930.kndb"));
            Assert.DoesNotContain(Directory.EnumerateFiles(Folder), f => f.Contains("incoming-", StringComparison.Ordinal));
        }
    }
}
