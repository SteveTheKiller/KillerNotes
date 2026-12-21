using System.Text;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>A page or a Rich Text file can't play a recording, so the HTML and RTF exports leave its word and length
    /// where it stood, as Windows does (HtmlExport.AppendRecording), not a picture of the chip.</summary>
    public sealed class RecordingExportTests
    {
        private static readonly string Hash = new('a', 64);

        private static NoteNode Chip() =>
            NoteNode.Image(new NotePicture([0x89, 0x50, 0x4e, 0x47], "png")).With("ToolTip", "kn-rec:" + Hash);

        private static NoteNode Note() => NoteNode.Create(NodeKind.Section,
            NoteNode.Paragraph(NoteNode.Run("before")),
            NoteNode.Create(NodeKind.BlockUIContainer, Chip()),
            NoteNode.Paragraph(NoteNode.Run("said "), NoteNode.Create(NodeKind.InlineUIContainer, Chip())));

        private static NoteNode Exported() => RecordingText.Of(Note(), hash => hash == Hash ? 12_000 : null, "Recording");

        [Fact]
        public void TheHtmlExportNamesTheRecordingInsteadOfDrawingIt()
        {
            string html = NoteHtmlFile.Of(Exported(), colors: true);
            Assert.Equal(2, html.Split("[Recording 0:12]").Length - 1);
            Assert.DoesNotContain("<img", html);
            Assert.Contains("before", html);
        }

        [Fact]
        public void TheRtfExportNamesTheRecordingInsteadOfDrawingIt()
        {
            using var file = new MemoryStream();
            NoteRtf.Write(Exported(), file);
            string rtf = Encoding.ASCII.GetString(file.ToArray());
            Assert.Equal(2, rtf.Split("[Recording 0:12]").Length - 1);
            Assert.DoesNotContain("\\pict", rtf);
        }

        [Fact]
        public void APictureThatIsNoRecordingStaysAPicture()
        {
            var picture = NoteNode.Create(NodeKind.BlockUIContainer, NoteNode.Image(new NotePicture([0x89, 0x50, 0x4e, 0x47], "png")));
            Assert.Same(picture, RecordingText.Of(picture, _ => 1000, "Recording"));
        }
    }
}
