using System.Diagnostics;
using KillerNotes.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The backup that runs while somebody goes on writing.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class BackupRunTests : IDisposable
    {
        private static readonly DateTime Monday = new(2026, 12, 14, 9, 30, 0);
        private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-engine-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly Dictionary<string, string> _settings = [];
        private readonly BackupSettings _before = BackupService.Settings;
        private readonly Func<string?> _machine = EngineHost.MachineId;

        public BackupRunTests()
        {
            EngineHost.MachineId = () => "test-machine";
            BackupService.Settings = new(name => _settings.TryGetValue(name, out var v) ? v : null, (name, value) => _settings[name] = value, name => _settings.Remove(name));
            NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName;
            NoteStore.Open("made up");
        }

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            (BackupService.Settings, EngineHost.MachineId) = (_before, _machine);
            Directory.Delete(_folder, recursive: true);
        }

        private string Backups => Path.Combine(_folder, "backups");
        private string[] Files => Directory.Exists(Backups) ? Directory.GetFiles(Backups) : [];

        /// <summary>A notepad of about 50 MB, in the pieces photos come in.</summary>
        private static void Fill()
        {
            var chance = new Random(1);
            for (int i = 0; i < 50; i++)
            {
                byte[] photo = new byte[1 << 20];
                chance.NextBytes(photo);
                NoteStore.Create("Photo " + i, photo, "");
            }
        }

        /// <summary>The unfinished file is there, and the key is worked out.</summary>
        private void UntilItCopies()
        {
            Assert.True(SpinWait.SpinUntil(() => Files.Any(f => f.EndsWith(".tmp")), 30000), "It never started.");
            Thread.Sleep(700);
        }

        private static long Count(string path)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, Password = "made up" }.ConnectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT count(*) FROM notes";
            return (long)command.ExecuteScalar()!;
        }

        [Fact]
        public async Task ASaveDoesNotWaitForABigBackup()
        {
            Fill();
            var clock = Stopwatch.StartNew();
            var backup = Start();
            long started = clock.ElapsedMilliseconds;
            UntilItCopies();
            Assert.False(backup.IsCompleted);

            clock.Restart();
            NoteStore.Create("Written meanwhile");
            long waited = clock.ElapsedMilliseconds;

            Assert.InRange(Count(await backup), 50, 51);
            Assert.True(started < 500, $"The window waited {started} ms for it to start.");
            Assert.True(waited < 1000, $"The save waited {waited} ms.");
        }

        private Task<string> Start(int day = 0) => BackupService.Start(Backups, NoteStore.ActiveDbFile, Monday.AddDays(day), 5);

        [Fact]
        public async Task ASecondOneIsTheOneThatRuns()
        {
            Fill();
            var first = Start();
            Assert.True(BackupService.IsRunning);
            Assert.Same(first, Start(1));
            string path = await first;
            Assert.False(BackupService.IsRunning);
            Assert.Equal([path], Files);

            Assert.Equal(2, new[] { path, await Start(1) }.Distinct().Count());   // after it, a new one
        }

        /// <summary>The app closes, or the notepad gets another password, in the middle of the copy or of its check.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(700)]
        [InlineData(2500)]
        public async Task AStoppedOneLeavesNothingBehind(int after)
        {
            Fill();
            var backup = Start();
            await Task.Delay(after);
            var clock = Stopwatch.StartNew();
            BackupService.Stop();
            Assert.True(clock.ElapsedMilliseconds < 2000, $"It took {clock.ElapsedMilliseconds} ms to stop.");
            Assert.True(backup.IsCompleted);
            if (!backup.IsCanceled) { Assert.Equal([await backup], Files); return; }   // it was quicker

            Assert.Empty(Files);
            Assert.Null(BackupService.LastBackup(NoteStore.ActiveDbFile));
            Assert.Null(BackupService.LastFailure(NoteStore.ActiveDbFile));
            Assert.Equal([await Start()], Files);
        }

        [Fact]
        public async Task TheNotepadCanGetANewPasswordMeanwhile()
        {
            Fill();
            var backup = Start();
            UntilItCopies();
            NoteStore.SetPassword("made up too");
            Assert.True(backup.IsCanceled);
            Assert.Empty(Files);
            Assert.True(NoteStore.IsEncryptedFile(await Start()));
        }

        [Fact]
        public async Task AFailureIsToldAndRemembered()
        {
            File.WriteAllText(Backups, "a file where the folder should be");
            await Assert.ThrowsAnyAsync<IOException>(() => Start());
            Assert.Equal(Monday, BackupService.LastFailure(NoteStore.ActiveDbFile)?.When);
            Assert.False(BackupService.IsRunning);
        }

        /// <summary>Its time is noted for the notepad it is of, also when another data folder is chosen before it's done.</summary>
        [Fact]
        public async Task ItBelongsToTheNotepadItStartedWith()
        {
            NoteStore.Create("Plan");
            string file = NoteStore.ActiveDbFile, here = NoteStore.DbDir;
            var backup = Start();
            NoteStore.Close();
            NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, "other")).FullName;
            Assert.Equal(1, Count(await backup));
            Assert.Null(BackupService.LastBackup(file));
            NoteStore.DbDirOverride = here;
            Assert.Equal(Monday, BackupService.LastBackup(file));
        }
    }
}
