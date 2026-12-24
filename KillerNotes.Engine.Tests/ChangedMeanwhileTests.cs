using System.Text;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>In a notepad with sync, a save never replaces a text that the editor was not given.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class ChangedMeanwhileTests : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-changed-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly long _id;

        public ChangedMeanwhileTests()
        {
            NoteStore.DbDirOverride = _folder;
            NoteStore.Open();
            _id = NoteStore.Create("Title");
            NoteStore.Save(_id, "Title", Bytes("stored"), "stored");
        }

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
        private NoteRecord Note => NoteStore.GetNote<NoteRecord>(_id) ?? throw new InvalidOperationException("The note is gone.");
        private string Stored => Encoding.UTF8.GetString(NoteStore.LoadContent(_id) ?? []);
        private string? Opened() => NoteStore.StampOf(Note.Title, Note.Format, NoteStore.LoadContent(_id));

        private string? Save(string text, string? basedOn, string title = "Title") =>
            NoteStore.SaveEditorState(_id, title, Bytes(text), text, [text], [new Attachment(AttachmentKind.Sketch, Bytes(text))], basedOn: basedOn);

        [Fact]
        public void WithoutSyncASaveIsWhatItAlwaysWas()
        {
            Assert.Null(Opened());
            NoteStore.Save(_id, "Title", Bytes("changed"), "changed");
            Assert.Null(Save("typed", Opened()));
            Assert.Equal("typed", Stored);
        }

        [Fact]
        public void SavesOfTheSameEditorFollowEachOther()
        {
            NoteStore.CreateSyncIds();
            string? stamp = Opened();
            foreach (string text in new[] { "a", "ab", "ab", "abc" }) stamp = Save(text, stamp, title: text);
            Assert.Equal(("abc", "abc"), (Stored, Note.Title));
            Assert.Equal(Opened(), stamp);
        }

        [Theory]
        [InlineData("the text")]
        [InlineData("the title")]
        [InlineData("the format")]
        public void ANoteChangedMeanwhileKeepsWhatIsStored(string changed)
        {
            NoteStore.CreateSyncIds();
            string? stamp = Opened();
            switch (changed)
            {
                case "the text": NoteStore.Save(_id, "Title", Bytes("arrived"), "arrived"); break;
                case "the title": NoteStore.Save(_id, "Arrived", Bytes("stored"), "stored"); break;
                default: NoteStore.SetFormat(_id, NoteRecord.FormatMarkdown, Bytes("stored"), "stored"); break;
            }
            string? now = Opened();
            int versions = NoteStore.ListHistory(_id).Count;

            Assert.Throws<NoteChangedException>(() => Save("typed", stamp));
            Assert.Throws<NoteChangedException>(() => NoteStore.SaveMarkdown(_id, "Title", Bytes("typed"), "typed", stamp));

            Assert.Equal(now, Opened());
            Assert.Equal(versions, NoteStore.ListHistory(_id).Count);
            Assert.Null(NoteStore.GetAttachment(new Attachment(AttachmentKind.Sketch, Bytes("typed")).Hash));
            Save("typed", now);   // opened afresh, it can be saved again
            Assert.Equal("typed", Stored);
        }

        [Fact]
        public void WhatIsNotInTheEditorDoesNotCount()
        {
            NoteStore.CreateSyncIds();
            string? stamp = Opened();
            NoteStore.AddGroup("Work");
            NoteStore.SetNoteGroup(_id, "Work");
            NoteStore.SetTitleColor(_id, "#123456");
            NoteStore.SetNotePosition(_id, 3, 10);
            NoteStore.Trash(_id);
            NoteStore.Restore(_id);
            Save("typed", stamp);
            Assert.Equal(("typed", "Work"), (Stored, Note.Notebook));
        }

        [Fact]
        public void MarkdownSavesFollowEachOtherToo()
        {
            NoteStore.CreateSyncIds();
            string? stamp = NoteStore.SaveMarkdown(_id, "Title", Bytes("a"), "a", Opened());
            Assert.Equal(Opened(), stamp);
            NoteStore.SaveMarkdown(_id, "Title", Bytes("ab"), "ab", stamp);
            Assert.Equal("ab", Stored);
        }

        [Theory]
        [InlineData(NoteRecord.FormatRich)]
        [InlineData(NoteRecord.FormatMarkdown)]
        public void TheOtherTextGoesIntoANoteOfItsOwnInTheSamePlace(int format)
        {
            NoteStore.CreateSyncIds();
            NoteStore.AddGroup("Work");
            NoteStore.SetNoteGroup(_id, "Work");
            NoteStore.SetNoteTags(_id, "gear, live");
            NoteStore.SetTitleColor(_id, "#123456");
            NoteStore.SetSpellCheck(_id, true);
            NoteStore.SetSyntaxHighlight(_id, true);
            var drawing = new Attachment(AttachmentKind.Sketch, Bytes("lines"));
            byte[] typed = Bytes("typed " + Attachments.Marker(drawing.Kind, drawing.Hash));

            var (id, stamp) = NoteStore.SaveBeside(_id, "Mine", format, typed, "typed", ["Other note"], [drawing]);

            var beside = NoteStore.GetNote<NoteRecord>(id) ?? throw new InvalidOperationException("There is no such note.");
            Assert.Equal(("Mine", format, "Work", "gear, live", "#123456"), (beside.Title, beside.Format, beside.Notebook, beside.Tags, beside.TitleColor));
            Assert.Equal((true, true), (beside.SpellCheck, beside.SyntaxHighlight));
            Assert.Equal(typed, NoteStore.LoadContent(id));
            Assert.Equal("typed", NoteStore.LoadPlain(id));
            Assert.Equal(NoteStore.StampOf("Mine", format, typed), stamp);
            Assert.Equal([id], NoteStore.Backlinks("Other note").Select(n => n.Id));
            Assert.Equal(("stored", "Title"), (Stored, Note.Title));
            Assert.NotEqual(NoteStore.NoteSyncId(_id), NoteStore.NoteSyncId(id));
        }

        [Fact]
        public void OneThatCanNotBeSavedLeavesNothingBehind()
        {
            NoteStore.CreateSyncIds();
            static IEnumerable<Attachment> Full() { yield return new(AttachmentKind.Sketch, Bytes("lines")); throw new IOException("The disk is full."); }
            for (int i = 0; i < 3; i++)
                Assert.Throws<IOException>(() => { NoteStore.SaveBeside(_id, "Mine", NoteRecord.FormatRich, Bytes("typed"), "typed", [], Full()); });
            Assert.Equal([_id], NoteStore.List<NoteRecord>().Select(n => n.Id));
        }
    }
}
