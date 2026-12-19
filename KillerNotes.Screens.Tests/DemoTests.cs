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

        private static void Make() => DemoNotepad.Make(problem => throw new InvalidOperationException("The demo notepad was not made.", problem));

        private string Demo => Path.Combine(Folder, DemoNotepad.File);

        [Fact]
        public async Task ANewTestAppStartsOnTheDemoNotepadAndAsksForItsPassword()
        {
            NoteStore.Close();
            File.Delete(NoteStore.DbPath);
            await Phone.Run(Folder, async phone =>
            {
                Make();
                Assert.False(NoteStore.IsOpen);
                Assert.True(NoteStore.IsEncryptedFile(Demo));

                phone.App.Start();
                phone.Settle();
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
            NoteStore.Close();
            byte[] before = File.ReadAllBytes(Path.Combine(Folder, file));
            await Phone.Run(Folder, phone =>
            {
                NoteStore.Close();
                Make();
                Assert.True(File.Exists(Demo));
                Assert.Equal(file, NoteStore.ActiveDbFile);
                NoteStore.Open();
                Assert.Equal(mine, Assert.Single(NoteStore.List<NoteRecord>()).Id);
                NoteStore.Close();
            });
            Assert.Equal(before.Length, File.ReadAllBytes(Path.Combine(Folder, file)).Length);
        }

        [Fact]
        public async Task ItIsMadeOnceAndNeverWhileANotepadIsOpen()
        {
            await Phone.Run(Folder, phone =>
            {
                object? open = NoteStore.OpenSession;
                Assert.NotNull(open);
                Make();
                Assert.Same(open, NoteStore.OpenSession);
                Assert.False(File.Exists(Demo));

                NoteStore.Close();
                Make();
                var made = File.GetLastWriteTimeUtc(Demo);
                Make();
                Assert.Equal(made, File.GetLastWriteTimeUtc(Demo));
                Assert.True(File.Exists(Demo));
            });
        }
    }
}
