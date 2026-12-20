using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Phone;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The demo notepad of the test app.</summary>
    public sealed class DemoTests : WithDatabase
    {
        public override void Dispose()
        {
            base.Dispose();
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
        }

        private string Demo => Path.Combine(Folder, DemoNotepad.File);

        [Fact]
        public async Task ANewTestAppStartsOnTheDemoNotepadAndAsksForItsPassword()
        {
            NoteStore.Close();
            File.Delete(NoteStore.DbPath);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.BeforeStart = () => DemoNotepad.Make(phone.App);
                await phone.App.StartUp();
                phone.Settle();
                Assert.Empty(phone.Host.Problems);
                Assert.False(NoteStore.IsOpen);
                Assert.True(NoteStore.IsEncryptedFile(Demo));
                Assert.Equal(DemoNotepad.File, Assert.Single(Databases.All()).File);
                Assert.True(phone.Shows(DemoNotepad.File));

                Assert.Null(await phone.App.Unlock(DemoNotepad.Password));
                phone.Settle();
                phone.Picture("demo-list");

                var notes = NoteStore.List<NoteRecord>();
                Assert.True(notes.Count > 40, notes.Count + " notes");
                foreach (var note in notes)
                {
                    Assert.True(phone.App.ShowNote(note.Id), note.Title);
                    phone.Settle();
                    if (note.Title is "Visual notebook - Killer Tools" or "MDF rack elevation") phone.Picture("demo-" + note.Title[..3]);
                }
                Assert.Empty(phone.Host.Problems);
            });
        }

        [Fact]
        public async Task TheNotepadInUseStaysTheOneInUse()
        {
            long mine = Add("Mine", Notes.From("<P>real</P>"));
            string file = NoteStore.ActiveDbFile;
            await Phone.Run(Folder, async phone =>
            {
                NoteStore.Close();
                await DemoNotepad.Make(phone.App);
                Assert.Empty(phone.Host.Problems);
                Assert.True(File.Exists(Demo));
                Assert.Equal(file, NoteStore.ActiveDbFile);
                NoteStore.Open();
                Assert.Equal(mine, Assert.Single(NoteStore.List<NoteRecord>()).Id);
            });
        }

        [Fact]
        public async Task ItIsMadeOnceAndNeverWhileANotepadIsOpen()
        {
            await Phone.Run(Folder, async phone =>
            {
                object? open = NoteStore.OpenSession;
                Assert.NotNull(open);
                await DemoNotepad.Make(phone.App);
                Assert.Same(open, NoteStore.OpenSession);
                Assert.False(File.Exists(Demo));

                NoteStore.Close();
                await DemoNotepad.Make(phone.App);
                Assert.True(File.Exists(Demo));
                var made = File.GetLastWriteTimeUtc(Demo);
                await DemoNotepad.Make(phone.App);
                Assert.Equal(made, File.GetLastWriteTimeUtc(Demo));
            });
        }

        [Fact]
        public async Task TheScreenGoesOnWhileItIsMade()
        {
            await Phone.Run(Folder, async phone =>
            {
                NoteStore.Close();
                var making = DemoNotepad.Make(phone.App);
                Assert.False(making.IsCompleted);
                phone.Settle();
                Assert.True(phone.Shows(phone.App.Kit.W["Phone_Working"]));
                await making;
                phone.Settle();
                Assert.False(phone.Shows(phone.App.Kit.W["Phone_Working"]));
                Assert.Empty(phone.Host.Problems);
                Assert.True(File.Exists(Demo));
            });
        }

        private sealed class WatchedFolder : IBackupFolder
        {
            internal List<string> Made { get; } = [];
            public Task<IReadOnlyList<string>> Names() => Task.FromResult<IReadOnlyList<string>>([.. Made]);
            public Task<Stream> Create(string name) { Made.Add(name); return Task.FromResult<Stream>(new MemoryStream()); }
            public Task<Stream> Open(string name) => Task.FromResult<Stream>(new MemoryStream());
            public Task Delete(string name) => Task.CompletedTask;
        }

        [Fact]
        public async Task LeavingTheAppWhileItWorksOnADatabaseBacksNothingUp()
        {
            await Phone.Run(Folder, async phone =>
            {
                var folder = new WatchedFolder();
                phone.Host.Backups = folder;
                phone.App.Settings[PhoneBackup.FolderSetting] = "somewhere";
                using var goOn = new ManualResetEventSlim();
                var work = phone.App.Work(() => goOn.Wait(TimeSpan.FromSeconds(20)), () => { }, _ => { });
                phone.App.Left();
                for (int i = 0; i < 50; i++) { await Task.Delay(20); phone.Settle(); }
                Assert.Empty(folder.Made);
                goOn.Set();
                await work;

                phone.App.Left();
                await phone.Until(() => folder.Made.Count == 1);
            });
        }
    }
}
