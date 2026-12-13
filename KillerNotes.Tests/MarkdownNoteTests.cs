using System.Text;
using KillerNotes.Documents;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Markdown notes as the engine stores and reads them, against the Windows app's MarkdownBlob.
    /// Either one has to read what the other wrote, character for character.
    /// </summary>
    public class MarkdownNoteTests
    {
        public static TheoryData<string> Sources => new()
        {
            "", "# Title\nsome text", "\tindented\n\t\tdeeper\ntext\tmid", "hard break  \ntwo trailing   \nnone",
            "a\n\n\n\nb", "text\n", "\n", "  leading", "<Run>&amp; </Paragraph> \"quotes\" 'apos'", "{Binding x}", "{}",
            "café ✓ 😀  .", "- [ ] one\n- [x] two\n\n| a | b |\n|---|---|\n| 1 | 2 |",
        };

        [Theory]
        [MemberData(nameof(Sources))]
        public void WindowsReadsWhatTheEngineWrites(string source) =>
            Sta.Run(() => Assert.Equal(source, MarkdownBlob.Decode(MarkdownNote.Encode(source))));

        [Theory]
        [MemberData(nameof(Sources))]
        public void TheEngineReadsWhatWindowsWrites(string source) =>
            Sta.Run(() => Assert.Equal(source, MarkdownNote.Decode(MarkdownBlob.Encode(source))));

        [Fact]
        public void TheRawTextOfTheFirstMarkdownNotesStillReads() =>
            Assert.Equal("# café\nraw", MarkdownNote.Decode(Encoding.UTF8.GetBytes("# café\nraw")));
    }
}
