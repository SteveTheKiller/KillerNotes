using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What a note on the phone does with the drawings in it.</summary>
    public sealed class SketchNoteTests : WithDatabase
    {
        private static readonly byte[] Dot = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static Attachment Sketch(params SketchObject[] objects) => new(AttachmentKind.Sketch, SketchData.Serialize(objects));

        private static NoteNode PictureOf(Attachment sketch) =>
            NoteNode.Image(new NotePicture(Dot, "png")).With("Width", "40").With("Height", "40").With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash));

        private static NoteNode NoteWith(params NoteNode[] inlines) => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(inlines));

        private static string Lines(long id) => NoteStore.LoadPlain(id).Replace("\r\n", "\n").Replace("￼", "").Trim();

        [Fact]
        public void TheLabelsInASketchAreStillFoundAfterTheNoteIsChangedOnThePhone()
        {
            var sketch = Sketch(new SketchObject { Kind = SketchKind.Text, Text = " IDF-2, port 14 " }, new SketchObject { Kind = SketchKind.Line, Pts = [0, 0, 9, 9] });
            long id = Add("Rack", NoteWith(NoteNode.Run("cables"), PictureOf(sketch)), sketch);
            var open = OpenNote.Load(id)!;

            open.Save("Rack", NoteWith(NoteNode.Run("new cables"), PictureOf(sketch)));

            // After the note's own text, so that its first line stays what the list shows.
            Assert.StartsWith("new cables", Lines(id));
            Assert.EndsWith("\nIDF-2, port 14", Lines(id));
        }

        [Fact]
        public void ALabelThatLooksLikeALinkIsNotOne()
        {
            Add("Printer", Notes.From("<P>toner</P>"));
            var sketch = Sketch(new SketchObject { Kind = SketchKind.Text, Text = "[[Printer]]" });
            long id = Add("Rack", NoteWith(NoteNode.Run("cables")));
            var open = OpenNote.Load(id)!;
            open.Hold(sketch);

            open.Save("Rack", NoteWith(NoteNode.Run("cables"), PictureOf(sketch)));

            Assert.Contains("[[Printer]]", Lines(id));
            Assert.Empty(NoteStore.Backlinks("Printer"));
        }

        [Fact]
        public void ASketchMadeOnThePhoneIsThereWhenTheNoteIsOpenedAgain()
        {
            long id = Add("Rack", NoteWith(NoteNode.Run("cables")));
            var sketch = Sketch(new SketchObject { Kind = SketchKind.Arrow, Color = "#FFDD504B", Width = 6, Pts = [10, 20, 110, 70] });
            var open = OpenNote.Load(id)!;
            open.Hold(sketch);
            open.Save("Rack", NoteWith(NoteNode.Run("cables"), PictureOf(sketch)));

            Assert.Equal([sketch.Hash], Attachments.MarkersIn(NoteStore.LoadContent(id)));
            var stored = OpenNote.Load(id)!.Held(sketch.Hash)!;
            Assert.Equal(AttachmentKind.Sketch, stored.Kind);
            var arrow = Assert.Single(SketchData.Deserialize(stored.Payload));
            Assert.Equal((SketchKind.Arrow, "#FFDD504B", 6.0), (arrow.Kind, arrow.Color, arrow.Width));
            Assert.Equal([10, 20, 110, 70], arrow.Pts);
        }
    }
}
