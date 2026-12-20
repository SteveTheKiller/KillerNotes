using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>Cut, paste and the format keys of a keyboard on the phone, which must not cost a note anything.</summary>
    public sealed class KeepTextTests : WithDatabase
    {
        private static readonly byte[] Dot = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static NoteNode Picture => NoteNode.Image(new NotePicture(Dot, "png"));

        private static void Press(Phone phone, Key key, RawInputModifiers with = RawInputModifiers.Control)
        {
            phone.App.Note.Surface!.Focus();
            phone.Window.KeyPress(key, with, PhysicalKey.None, null);
            phone.Window.KeyRelease(key, with, PhysicalKey.None, null);
            phone.Settle();
        }

        private static string Text(Phone phone) => NoteText.Of(phone.App.Note.Editor!.Note).Replace("\r\n", "\n").TrimEnd('\n');

        [Fact]
        public async Task APicturePastedIntoAMarkdownNoteDoesNotStopItSaving()
        {
            long rich = Add("Rack", NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("cables"), Picture)));
            await Phone.Run(Folder, async phone =>
            {
                phone.App.ShowNote(rich);
                Press(phone, Key.A);
                Press(phone, Key.C);
                phone.App.NewNote(NoteRecord.FormatMarkdown);
                phone.Settle();   // its title gets the focus a moment later
                Press(phone, Key.V);
                await phone.Until(() => Text(phone).Contains("cables"));

                Assert.True(phone.App.Note.SaveNow());
            });
        }

        [Fact]
        public async Task ASketchThatIsCutFromOneNoteIsWholeInTheOther()
        {
            var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "port 14" }]));
            long from = Add("Rack", Notes_("a")), to = Add("Printer", Notes_(""));
            // With a version of the note from a moment ago, the next save adds none that could still hold the sketch.
            Assert.True(NoteStore.Snapshot(from, force: true));
            var with = NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run("a"), Picture.With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash))));
            NoteStore.SaveEditorState(from, "Rack", NotePackage.Write(with), "a", [], [sketch]);
            await Phone.Run(Folder, async phone =>
            {
                phone.App.ShowNote(from);
                Press(phone, Key.A);
                Press(phone, Key.X);
                await phone.Until(() => Text(phone).Length == 0);
                Assert.True(phone.App.Note.SaveNow());
                phone.App.ShowNote(to);
                Press(phone, Key.V);
                await phone.Until(() => Text(phone).StartsWith('a'));
                Assert.True(phone.App.Note.SaveNow());

                Assert.Equal(sketch.Payload, NoteStore.GetAttachment(sketch.Hash)?.Payload);
            });
        }

        [Fact]
        public async Task TheFormatKeysTypeTheSignsInAMarkdownNote()
        {
            await Phone.Run(Folder, phone =>
            {
                phone.App.NewNote(NoteRecord.FormatMarkdown);
                phone.Settle();
                phone.App.Note.Surface!.Focus();
                phone.Keys("word");
                Press(phone, Key.A);
                Press(phone, Key.B);
                Assert.Equal("**word**", Text(phone));
                Press(phone, Key.B);
                Press(phone, Key.I);
                Assert.Equal("*word*", Text(phone));
                Press(phone, Key.I);
                Press(phone, Key.U);

                Assert.Equal("word", Text(phone));
                Assert.All(phone.App.Note.Editor!.Note.Descendants(), n => Assert.Null(n["TextDecorations"]));
            });
        }

        private static NoteNode Notes_(string text) => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph(NoteNode.Run(text)));
    }
}
