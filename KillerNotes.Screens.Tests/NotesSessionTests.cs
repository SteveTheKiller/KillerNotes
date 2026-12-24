using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]   // one database is open at a time

namespace KillerNotes.Screens.Tests
{
    /// <summary>A folder of its own with an open, empty database in it.</summary>
    public abstract class WithDatabase : IDisposable
    {
        protected readonly string Folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-screens-" + Guid.NewGuid().ToString("N"))).FullName;

        protected WithDatabase()
        {
            NoteStore.DbDirOverride = Folder;
            NoteStore.Open();
        }

        public virtual void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            // What an app left there names a database that the next test doesn't have.
            EngineHost.GetSetting = _ => null;
            EngineHost.SetSetting = (_, _) => { };
            EngineHost.RemoveSetting = _ => { };
            Directory.Delete(Folder, recursive: true);
            GC.SuppressFinalize(this);
        }

        internal static long Add(string title, NoteNode note, params Attachment[] attachments)
        {
            long id = NoteStore.Create(title);
            string text = NoteText.Of(note);
            NoteStore.SaveEditorState(id, title, NotePackage.Write(note), text, WikiLinks.Parse(text), attachments);
            return id;
        }
    }

    /// <summary>What opening, changing and saving a note on a phone does to the database.</summary>
    public sealed class NotesSessionTests : WithDatabase
    {
        private static readonly byte[] Dot = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static NoteNode Picture(string? marker = null)
        {
            var image = NoteNode.Image(new NotePicture(Dot, "png")).With("Width", "40").With("Height", "40");
            return marker == null ? image : image.With("ToolTip", marker);
        }

        private static string Text(long id) => NoteStore.LoadPlain(id).Trim();

        [Fact]
        public void AnEditIsSavedWithItsSearchTextAndLinks()
        {
            long other = Add("Printer", Notes.From("<P>toner</P>"));
            long id = Add("Plan", Notes.From("<P>first</P>"));
            var open = OpenNote.Load(id)!;
            Assert.True(open.CanEdit);

            Assert.True(open.Save("New plan", Notes.From("<P>first, see [[Printer]]</P>")));

            Assert.Equal("New plan", NoteStore.GetNote<NoteRecord>(id)!.Title);
            Assert.Equal("first, see [[Printer]]", Text(id));
            Assert.Equal(id, Assert.Single(NoteStore.List<NoteRecord>("see")).Id);
            Assert.Equal(id, Assert.Single(NoteStore.Backlinks("Printer")).Id);
            Assert.NotEqual(other, id);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WithSyncANoteChangedMeanwhileIsNotWrittenOver(bool markdown)
        {
            long id = Add("Plan", Notes.From("<P>first</P>"));
            if (markdown) NoteStore.SaveMarkdown(id, "Plan", MarkdownNote.Encode("first"), "first");
            NoteStore.CreateSyncIds();
            var open = OpenNote.Load(id) ?? throw new InvalidOperationException("The note is gone.");
            foreach (string typed in new[] { "a", "ab" }) Assert.True(open.Save("Plan", MarkdownNote.ToNote(typed)));

            NoteStore.Save(id, "Plan", MarkdownNote.Encode("arrived"), "arrived");
            Assert.True(open.Save("Plan", MarkdownNote.ToNote("abc")));
            Assert.Equal("arrived", Text(id));
            Assert.NotEqual(id, open.Id);   // both are notes now
            Assert.Equal(("abc", markdown), (Text(open.Id), NoteStore.GetNote<NoteRecord>(open.Id)?.IsMarkdown));
        }

        [Fact]
        public void NothingIsWrittenWhenNothingChanged()
        {
            long id = Add("Plan", Notes.From("<P>first</P>"));
            var before = NoteStore.GetNote<NoteRecord>(id)!.Modified;
            byte[] body = NoteStore.LoadContent(id)!;
            var open = OpenNote.Load(id)!;
            Assert.False(open.Save("Plan", open.Note));
            Assert.Equal(before, NoteStore.GetNote<NoteRecord>(id)!.Modified);
            Assert.Equal(body, NoteStore.LoadContent(id));
        }

        [Fact]
        public void PicturesSketchesAndRecordingsSurviveAnEdit()
        {
            Attachment sketch = new(AttachmentKind.Sketch, [1, 2, 3]), recording = new(AttachmentKind.Recording, [4, 5, 6], 1500);
            long id = Add("Site visit", NoteNode.Create(NodeKind.Section,
                NoteNode.Paragraph(NoteNode.Run("before "), Picture()),
                NoteNode.Paragraph(Picture(Attachments.Marker(sketch.Kind, sketch.Hash))),
                NoteNode.Paragraph(Picture(Attachments.Marker(recording.Kind, recording.Hash)))), sketch, recording);

            var open = OpenNote.Load(id)!;
            var editor = new NoteEditor(open.Note);
            editor.Insert("typed on the phone, ");
            Assert.True(open.Save(open.Title, editor.Note));

            byte[] saved = NoteStore.LoadContent(id)!;
            Assert.Equal(new HashSet<string> { sketch.Hash, recording.Hash }, Attachments.MarkersIn(saved));
            Assert.Equal([1, 2, 3], NoteStore.GetAttachment(sketch.Hash)!.Payload);
            Assert.Equal([4, 5, 6], NoteStore.GetAttachment(recording.Hash)!.Payload);
            Assert.Equal(1500, NoteStore.GetAttachment(recording.Hash)!.DurationMs);
            Assert.Equal(3, NotePackage.Read(saved).Children.SelectMany(p => p.Children).Count(n => n.Kind == NodeKind.Image || n.Children.Any(c => c.Kind == NodeKind.Image)));
            Assert.StartsWith("typed on the phone, before", Text(id));
        }

        [Fact]
        public void ADeletedSketchComesBackWholeWhenTheDeletionIsUndoneAfterASave()
        {
            Attachment sketch = new(AttachmentKind.Sketch, [1, 2, 3]);
            // The version history has just kept the note without the sketch, and keeps the next one only
            // minutes from now, so nothing but the open note knows the sketch.
            long id = Add("Site visit", Notes.From("<P>text</P>"));
            NoteStore.SaveEditorState(id, "Site visit", NotePackage.Write(Notes.From("<P>more text</P>")), "more text", [], []);
            NoteStore.SaveEditorState(id, "Site visit", NotePackage.Write(NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("text")),
                NoteNode.Paragraph(Picture(Attachments.Marker(sketch.Kind, sketch.Hash))))), "text", [], [sketch]);
            var open = OpenNote.Load(id)!;
            var whole = open.Note;
            Assert.True(open.Save(open.Title, Notes.From("<P>text</P>")));
            Assert.True(open.Save(open.Title, whole));
            Assert.Equal([1, 2, 3], NoteStore.GetAttachment(sketch.Hash)?.Payload);
        }

        [Fact]
        public void ANoteThatCannotBeReadIsShownAsSuchAndNeverSavedOver()
        {
            long id = NoteStore.Create("Damaged");
            byte[] damaged = [0x50, 0x4B, 3, 4, 9, 9, 9, 9];
            NoteStore.Save(id, "Damaged", damaged, "what it said");
            var open = OpenNote.Load(id)!;
            Assert.Equal(OpenNote.State.Unreadable, open.Why);
            Assert.False(open.CanEdit);
            Assert.False(open.Save("Damaged", Notes.From("<P>oops</P>")));
            Assert.Equal(damaged, NoteStore.LoadContent(id));
            Assert.Equal("what it said", Text(id));
        }

        [Fact]
        public void ANoteInTheTrashCanBeReadAndNotChanged()
        {
            long id = Add("Old", Notes.From("<P>old text</P>"));
            NoteStore.Trash(id);
            var open = OpenNote.Load(id)!;
            Assert.Equal(OpenNote.State.InTrash, open.Why);
            Assert.False(open.Save("Old", Notes.From("<P>changed</P>")));
            Assert.Equal("old text", Text(id));
        }

        [Fact]
        public void ANoteWithSketchesInTheOldFormIsReadOnly()
        {
            long id = Add("From 1.5", Notes.From("<P>text</P>"));
            NoteStore.SaveSketches(id, new Dictionary<int, byte[]> { [0] = [1, 2, 3] });
            Assert.Equal(OpenNote.State.OldAttachments, OpenNote.Load(id)!.Why);

            // Taken over by the PC or by sync, it names its drawing. What it had before is still beside it.
            var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "rack" }]));
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Image(new NotePicture([1], "png")).With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash))));
            NoteStore.SaveEditorState(id, "From 1.5", NotePackage.Write(note), "", [], [sketch]);
            Assert.Single(NoteStore.LoadSketches(id));
            Assert.True(OpenNote.Load(id)?.CanEdit);
        }

        [Fact]
        public void MarkdownStaysMarkdown()
        {
            long id = NoteStore.Create("Readme", NoteRecord.FormatMarkdown);
            NoteStore.SaveMarkdown(id, "Readme", MarkdownNote.Encode("# One\n- two"), "# One\n- two");
            var open = OpenNote.Load(id)!;
            Assert.True(open.IsMarkdown);
            var editor = new NoteEditor(open.Note);
            editor.MoveTo(editor.EndOfNote);
            editor.Insert(" and a half");
            Assert.True(open.Save("Readme", editor.Note));
            Assert.Equal(NoteRecord.FormatMarkdown, NoteStore.GetFormat(id));
            Assert.Equal("# One\n- two and a half", MarkdownNote.Decode(NoteStore.LoadContent(id)));
            Assert.Equal("# One\n- two and a half", NoteStore.LoadPlain(id));
        }

        [Fact]
        public void ANewNoteHasOneEmptyLineToTypeOn()
        {
            long id = NoteStore.Create("");
            var open = OpenNote.Load(id)!;
            Assert.True(open.CanEdit);
            var editor = new NoteEditor(open.Note);
            editor.Insert("hello");
            Assert.True(open.Save("", editor.Note));
            Assert.Equal("hello", Text(id));
            Assert.Null(OpenNote.Load(id + 1));
        }

        [Fact]
        public void AFailedSaveLeavesTheNoteUnsavedAndCanBeTriedAgain()
        {
            long id = Add("Plan", Notes.From("<P>first</P>"));
            var open = OpenNote.Load(id)!;
            var edited = Notes.From("<P>second</P>");
            NoteStore.Close();
            Assert.ThrowsAny<Exception>(() => open.Save("Plan", edited));
            NoteStore.Open();
            Assert.True(open.Save("Plan", edited));
            Assert.Equal("second", Text(id));
        }
    }
}
