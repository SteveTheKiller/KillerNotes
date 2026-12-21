using System.Reflection;
using System.Threading.Tasks;
using KillerNotes.Documents;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A recording made since the last save is held by the editor, not yet by the store, and an export still
    /// gives its real length.</summary>
    public sealed class RecordingExportLengthTests
    {
        [Fact]
        public Task AnUnsavedRecordingExportsWithItsLength() => RealWindow.Run(real =>
        {
            real.WriteNote("said");
            var recording = new Attachment(AttachmentKind.Recording, [1, 2, 3, 4, 5, 6, 7, 8], 12_000);
            typeof(MainWindow).GetMethod("Remember", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [recording]);
            var chip = NoteNode.Image(new NotePicture([0x89, 0x50, 0x4e, 0x47], "png")).With("ToolTip", "kn-rec:" + recording.Hash);
            var note = NoteNode.Create(NodeKind.Section, NoteNode.Create(NodeKind.BlockUIContainer, chip));
            string html = (string)typeof(MainWindow).GetMethod("DocumentToHtml", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [note, "t"])!;
            Assert.Contains("[Recording 0:12]", html);
        });
    }
}
