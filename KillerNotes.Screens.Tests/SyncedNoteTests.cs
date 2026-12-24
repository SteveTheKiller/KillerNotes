using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>The phone opens and saves its notes with its own code, and syncs with the PC's notepad.</summary>
    public sealed class SyncedNoteTests : IDisposable
    {
        private readonly PretendDevices _devices = new();
        public void Dispose() => _devices.Dispose();

        private static readonly byte[] Photo = [0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 2, 0, 0, 0, 1, 0, 8, 6, 0, 0, 0, 1];
        private static readonly byte[] Small = [.. Photo.Take(29), 2];

        private static NoteNode Note(string words, params NoteNode[] pictures) => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph([NoteNode.Run(words), .. pictures]));
        private static OpenNote Open(string title) => OpenNote.Load(NoteStore.List<NoteRecord>().Single(n => n.Title == title).Id) ?? throw new InvalidOperationException("No such note.");
        private static List<byte[]> Pictures(OpenNote note) => [.. note.Note.Descendants().Select(n => n.Picture).OfType<NotePicture>().Select(p => p.Bytes)];
        private static void WriteOnThePc(long id, string title, NoteNode note) => NoteStore.SaveEditorState(id, title, NotePackage.Write(note), NoteText.Of(note), [], []);

        private void Same()
        {
            _devices.Settle("pc", "phone");
            Assert.Equal(_devices.Show("pc"), _devices.Show("phone"));
        }

        [Fact]
        public void WhatThePhoneWritesIsOnThePcAndTheOtherWay()
        {
            _devices.On("pc");
            WriteOnThePc(NoteStore.Create("Rack"), "Rack", Note("cables", NoteNode.Image(new NotePicture(Photo, "png"))));
            Same();

            _devices.On("phone");
            var open = Open("Rack");
            Assert.True(open.CanEdit);
            Assert.Equal([Photo], Pictures(open));
            var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "port 14" }]));
            open.Hold(sketch);
            open.Save("Rack 2", Note("new cables", NoteNode.Image(new NotePicture(Photo, "png")), NoteNode.Image(new NotePicture(Small, "png")).With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash))));
            Same();

            _devices.On("pc");
            var there = Open("Rack 2");
            Assert.Equal([Photo, Small], Pictures(there));
            Assert.Equal(sketch.Payload, there.Held(sketch.Hash)?.Payload);
            Assert.Contains("port 14", NoteStore.LoadPlain(there.Id));
        }

        [Fact]
        public void ANoteOpenOnThePhoneWhileAChangeArrivesLosesNeitherText()
        {
            _devices.On("pc");
            WriteOnThePc(NoteStore.Create("Rack"), "Rack", Note("start"));
            Same();
            _devices.On("pc");
            WriteOnThePc(Open("Rack").Id, "Rack", Note("from the pc"));
            _devices.Talk("pc");

            _devices.On("phone");
            var open = Open("Rack");
            Assert.Equal([open.Id], _devices.Talk("phone").Notes);   // so the app knows that it has to load the note again
            long was = open.Id;
            Assert.True(open.Save("Rack", Note("typed on the phone")));   // too late, so it goes into a note of its own
            Assert.NotEqual(was, open.Id);
            Assert.True(open.Save("Rack 2", Note("typed on the phone")));   // and that one is the open one from here on
            Same();
            Assert.Equal(["Rack 2: typed on the phone", "Rack: from the pc"], Texts());

            // Said in time that the note is in use, the change waits, and both texts become notes too.
            var again = Open("Rack");
            _devices.On("pc");
            WriteOnThePc(Open("Rack").Id, "Rack", Note("the pc again"));
            _devices.Talk("pc");
            _devices.On("phone");
            Assert.Empty(_devices.Talk("phone", busy: again.Id).Notes);
            Assert.True(again.Save("Rack", Note("typed again")));
            Same();
            Assert.Equal(["Rack 2: typed on the phone", "Rack: the pc again", "Rack: typed again"], Texts());

            static IEnumerable<string> Texts() => NoteStore.List<NoteRecord>().Select(n => n.Title + ": " + NoteStore.LoadPlain(n.Id).Trim()).OrderBy(t => t, StringComparer.Ordinal);
        }

        [Fact]
        public void AMarkdownNoteThatWasChangedMeanwhileStaysToo()
        {
            NoteStore.DbDirOverride = Path.Combine(Path.GetTempPath(), "kn-beside-" + Guid.NewGuid().ToString("N"));
            try
            {
                NoteStore.Open();
                NoteStore.CreateSyncIds();
                long id = NoteStore.Create("Plan", NoteRecord.FormatMarkdown);
                var open = OpenNote.Load(id)!;
                NoteStore.SaveMarkdown(id, "Plan", MarkdownNote.Encode("# theirs"), "# theirs");
                Assert.True(open.Save("Plan", MarkdownNote.ToNote("# mine")));
                Assert.Equal(("# theirs", "# mine"), (NoteStore.LoadPlain(id), NoteStore.LoadPlain(open.Id)));
                Assert.True(NoteStore.GetNote<NoteRecord>(open.Id)?.IsMarkdown);
                Assert.False(open.Save("Plan", open.Note));   // there is nothing new in it
            }
            finally
            {
                string folder = NoteStore.DbDirOverride;
                NoteStore.Close();
                NoteStore.DbDirOverride = null;
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
