using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A note from before 1.6.0 kept its sketches by number and its recordings beside it. It is taken over as
    /// the Windows app takes it over: each sketch goes on its picture, the recordings come back at the end of the note,
    /// and the first save stores them the new way. Old ink can't be read here, so a note with any stays view only.</summary>
    public sealed class OldAttachmentsTests
    {
        private static readonly byte[] Dot = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

        private static void Save(RealWindow real)
        {
            real.Press(Key.S, RawInputModifiers.Control);
            Assert.Equal("Saved", real.Status);
        }

        private static void Open(RealWindow real, long id) =>
            typeof(MainWindow).GetMethod("OpenNote", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [id]);

        /// <summary>A note with one picture in a line, as 1.5 saved it, and the note's id.</summary>
        private static long OldNote(RealWindow real)
        {
            real.WriteNote("old ");
            // Held in its container, as the Windows app wrote a picture in a line.
            real.Editor.Engine.InsertInline(NoteNode.Create(NodeKind.InlineUIContainer, NoteNode.Image(new NotePicture(Dot, "png"))));
            Save(real);
            return real.NoteId;
        }

        private static IEnumerable<NoteNode> Pictures(NoteNode note) => note.Descendants().Where(n => n.Kind == NodeKind.Image);

        [Fact]
        public Task SketchesAndRecordingsFromBefore160AreTakenOverAndSavedTheNewWay() => RealWindow.Run(async real =>
        {
            long id = OldNote(real);
            byte[] sketch = SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "rack 3" }]);
            NoteStore.SaveSketches(id, new Dictionary<int, byte[]> { [0] = sketch });
            NoteStore.AddRecording(id, WavEdit.FromPcm(new byte[3200]), 1500);
            real.WriteNote("elsewhere");
            Open(real, id);
            await real.Until(() => real.NoteId == id, "the old note");

            Assert.False(real.Editor.IsReadOnly);
            var marked = Pictures(real.Editor.Engine.Note).Select(p => Attachments.TryParseMarker(p["ToolTip"], out var kind, out string hash) ? (kind, hash) : default).ToList();
            Assert.Equal(AttachmentKind.Sketch, marked[0].kind);
            Assert.Equal(AttachmentKind.Recording, marked[^1].kind);
            real.Surface.Focus();
            real.Press(Key.Home, RawInputModifiers.Control);
            real.Type("x");   // the next save after an edit stores them, as on Windows
            Save(real);

            Assert.Empty(NoteStore.LoadRecordingIndex(id));
            Assert.Equal(sketch, NoteStore.GetAttachment(marked[0].hash)?.Payload);
            Assert.NotNull(NoteStore.GetAttachment(marked[^1].hash));
        });

        [Fact]
        public Task ANoteTheWindowsAppTookOverOpensAsItIsThoughItsOldRowsRemain() => RealWindow.Run(async real =>
        {
            // Windows leaves a note's old sketch rows behind once its pictures carry markers.
            real.WriteNote("taken ");
            var sketch = new Attachment(AttachmentKind.Sketch, SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "new" }]));
            typeof(MainWindow).GetMethod("Remember", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [sketch]);
            real.Editor.Engine.InsertInline(NoteNode.Create(NodeKind.InlineUIContainer,
                NoteNode.Image(new NotePicture(Dot, "png")).With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash))));
            Save(real);
            long id = real.NoteId;
            NoteStore.SaveSketches(id, new Dictionary<int, byte[]> { [0] = SketchData.Serialize([new SketchObject { Kind = SketchKind.Text, Text = "old" }]) });
            real.WriteNote("elsewhere");
            Open(real, id);
            await real.Until(() => real.NoteId == id, "the note");

            Assert.False(real.Editor.IsReadOnly);
            Assert.Equal(Attachments.Marker(sketch.Kind, sketch.Hash), Pictures(real.Editor.Engine.Note).Single()["ToolTip"]);

            // Its sketch is held while the note is open: taking the picture out, saving, and undoing keeps the sketch.
            real.Surface.Focus();
            real.Press(Key.End, RawInputModifiers.Control);
            real.Press(Key.Back);
            real.Press(Key.Back);
            Assert.Empty(Pictures(real.Editor.Engine.Note));
            Save(real);
            real.Press(Key.Z, RawInputModifiers.Control);
            Assert.Single(Pictures(real.Editor.Engine.Note));
            Save(real);
            Assert.NotNull(NoteStore.GetAttachment(sketch.Hash));
        });

        [Fact]
        public Task ANoteWithOldInkStaysViewOnly() => RealWindow.Run(async real =>
        {
            long id = OldNote(real);
            NoteStore.SaveSketches(id, new Dictionary<int, byte[]> { [0] = [0x00, 0xC3, 0x01, 0x02] });   // ISF, not JSON
            real.WriteNote("elsewhere");
            Open(real, id);
            await real.Until(() => real.NoteId == id, "the old note");
            Assert.True(real.Editor.IsReadOnly);
        });
    }
}
