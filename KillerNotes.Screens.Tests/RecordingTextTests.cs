using System.Text;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Screens.Tests
{
    /// <summary>What a note's recordings become in a file or a copy: the sound where it can be played, and what they
    /// say everywhere else. Windows, Linux and Android all write them through this.</summary>
    public sealed class RecordingTextTests
    {
        private const string Words = "Bring the drill and the long bits.\nThe ladder is in the van.";
        private readonly Attachment _said = new(AttachmentKind.Recording, [.. "fLaC"u8, 1, 2, 3], 12_000) { Transcript = Words };
        private readonly Attachment _unheard = new(AttachmentKind.Recording, [.. "RIFF"u8, 1, 2, 3, 4, .. "WAVE"u8], 65_000);

        private Attachment? Stored(string hash) => hash == _said.Hash ? _said : hash == _unheard.Hash ? _unheard : null;

        private RecordingText Text => new(Stored, "Recording, {0}", "Recording, {0}, not transcribed");

        private static NoteNode Chip(Attachment recording) =>
            NoteNode.Image(new NotePicture([0x89, 0x50, 0x4e, 0x47], "png")).With("ToolTip", "kn-rec:" + recording.Hash);

        private static NoteNode Block(Attachment recording) => NoteNode.Create(NodeKind.BlockUIContainer, Chip(recording));

        private static NoteNode Inline(Attachment recording) => NoteNode.Create(NodeKind.InlineUIContainer, Chip(recording));

        private static NoteNode Note(params NoteNode[] blocks) => NoteNode.Create(NodeKind.Section, blocks);

        private static NoteNode Line(string text) => NoteNode.Paragraph(NoteNode.Run(text));

        private string[] Lines(NoteNode note) => NoteText.Of(Text.InPlaceOf(note)).TrimEnd().Split("\r\n");

        [Fact]
        public void PlainTextGetsTheWordsOnLinesOfTheirOwn()
        {
            Assert.Equal(["before", "Recording, 0:12", "Bring the drill and the long bits.", "The ladder is in the van.", "after"],
                Lines(Note(Line("before"), Block(_said), Line("after"))));
            Assert.Equal(["said ", "Recording, 0:12", "Bring the drill and the long bits.", "The ladder is in the van.", " and gone"],
                Lines(Note(NoteNode.Paragraph(NoteNode.Run("said "), Inline(_said), NoteNode.Run(" and gone")))));
            Assert.Equal(["Recording, 1:05, not transcribed", "Recording, 1:05, not transcribed"],
                Lines(Note(NoteNode.Paragraph(NoteNode.Run(""), Inline(_unheard), Inline(_unheard), NoteNode.Run("")))));
        }

        [Fact]
        public void WordsThatWerePrintedIntoTheNoteAreNotWrittenTwice()
        {
            Assert.Equal(["Recording, 0:12", "Bring the drill and the long bits. The ladder is in my van!"],
                Lines(Note(Block(_said), Line("Bring the drill and the long bits. The ladder is in my van!"))));
            Assert.Contains("The ladder is in the van.", Lines(Note(Block(_said), Line("The drill is in the van, and the ladder and the bits are long."))));
        }

        [Theory]
        [InlineData("say yes now", "Yes.", true)]
        [InlineData("yesterday", "Yes.", false)]
        [InlineData("明日は雨が降るでしょう。", "明日は雨が降る", true)]
        [InlineData("昨日は晴れでした。", "明日は雨が降る", false)]
        public void ShortWordsAndTextWithoutSpacesAreFoundToo(string text, string words, bool isThere) =>
            Assert.Equal(isThere, RecordingText.Has(text, words));

        [Fact]
        public void APageCanPlayThem()
        {
            string html = NoteHtmlFile.Of(Note(Line("before"), Block(_said), NoteNode.Paragraph(Inline(_unheard))), colors: true, Stored);
            Assert.Contains("<audio controls=\"controls\" src=\"data:audio/flac;base64," + Convert.ToBase64String(_said.Payload) + "\"></audio>", html);
            Assert.Contains("data:audio/wav;base64," + Convert.ToBase64String(_unheard.Payload), html);
            Assert.DoesNotContain("<img", html);
        }

        /// <summary>The phone writes it piece by piece, and the file is the same as the page in one piece.</summary>
        [Theory]
        [InlineData(1)]
        [InlineData(49_152 - 12)]
        [InlineData(100_001)]
        public void APageWrittenInPiecesIsTheSamePage(int length)
        {
            var sound = new byte[length];
            new Random(length).NextBytes(sound);
            var wav = new Attachment(AttachmentKind.Recording, [.. "RIFF"u8, 1, 2, 3, 4, .. "WAVE"u8, .. sound], 65_000);
            Attachment? Known(string hash) => hash == wav.Hash ? wav : Stored(hash);
            var note = Note(Line("vorher é"), Block(_said), NoteNode.Paragraph(Inline(wav), NoteNode.Run(" and "), Inline(wav)), Line("after"));
            using var file = new MemoryStream();
            NoteHtmlFile.Write(file, note, Known, "A & B", "#000000", "#FFFFFF", "#FF0000", "#808080");
            Assert.Equal(NoteHtmlFile.Page(NoteHtmlFile.Of(note, colors: true, Known), "A & B", "#000000", "#FFFFFF", "#FF0000", "#808080"), Encoding.UTF8.GetString(file.ToArray()));
            Assert.True(file.CanWrite);
        }

        [Fact]
        public void APageWithTheWordsEscapesThem()
        {
            _said.Transcript = "<script>alert(1)</script> & more";
            string html = NoteHtmlFile.Of(Text.InPlaceOf(Note(Block(_said))), colors: true);
            Assert.Contains("Recording, 0:12<br/>&lt;script&gt;alert(1)&lt;/script&gt; &amp; more", html);
            Assert.DoesNotContain("<img", html);
        }

        [Fact]
        public void RichTextGetsTheWords()
        {
            using var file = new MemoryStream();
            NoteRtf.Write(Text.InPlaceOf(Note(Block(_said), Block(_unheard))), file);
            string rtf = Encoding.ASCII.GetString(file.ToArray());
            Assert.Contains("The ladder is in the van.", rtf);
            Assert.Contains("Recording, 1:05, not transcribed", rtf);
            Assert.DoesNotContain("\\pict", rtf);
        }

        [Fact]
        public void TheFolderExportHasTheSoundWithTheWordsBelow()
        {
            string folder = Directory.CreateTempSubdirectory("kn-below-").FullName;
            try
            {
                var (markdown, lost) = NoteMarkdownFile.Of(Text.Below(Note(Block(_said), Block(_unheard))), Path.Combine(folder, "note.md"), Stored);
                Assert.Equal("[Recording 0:12](note.assets/recording-1.flac)\r\n\r\nBring the drill and the long bits.  \r\nThe ladder is in the van.\r\n\r\n" +
                    "[Recording 1:05](note.assets/recording-2.wav)\r\n", markdown);
                Assert.Equal(0, lost);
            }
            finally { Directory.Delete(folder, recursive: true); }
        }

        [Fact]
        public void WordsThatANotepadCouldNotKeepAreInTheFile()
        {
            // A notepad that can only be read gives the recording back without what was just transcribed.
            Attachment? Fresh(string hash) => Stored(hash) is { } a ? new(a.Kind, a.Payload, a.DurationMs) : null;
            var known = RecordingText.Knowing([_said], Fresh);
            Assert.Equal(Words, known(_said.Hash)!.Transcript);
            Assert.Null(known(_unheard.Hash)!.Transcript);
            Assert.Null(known("nothing"));
            Assert.Equal("corrected", RecordingText.Knowing([_said], _ => new(_said.Kind, _said.Payload, 12_000) { Transcript = "corrected" })(_said.Hash)!.Transcript);
        }

        [Fact]
        public void EverythingElseStays()
        {
            var note = Note(NoteNode.Create(NodeKind.BlockUIContainer, NoteNode.Image(new NotePicture([0x89, 0x50, 0x4e, 0x47], "png"))), Line("text"));
            Assert.Same(note, Text.InPlaceOf(note));
            Assert.Same(note, Text.Below(note));
        }
    }
}
