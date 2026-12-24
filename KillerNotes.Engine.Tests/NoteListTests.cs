using KillerNotes.Models;
using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Engine.Tests
{
    /// <summary>The list beside the notes. It is read again on every autosave and every key in the search box.</summary>
    [Collection(nameof(NoteStore))]   // one notepad is open at a time
    public sealed class NoteListTests : IDisposable
    {
        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-list-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly Func<string, string?> _settings = EngineHost.GetSetting;

        public NoteListTests()
        {
            NoteStore.DbDirOverride = _folder;
            NoteStore.Open();
        }

        public void Dispose()
        {
            EngineHost.GetSetting = _settings;
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        [Theory]
        [InlineData("# Heading\ntext", true)]
        [InlineData("text\r\n### Heading", true)]
        [InlineData("see [the page](https://example.com)", true)]
        [InlineData("a **bold** word", true)]
        [InlineData("text\n> a quote", true)]
        [InlineData("| a | b |\n|---|---|", true)]
        [InlineData("```\ncode\n```", true)]
        [InlineData("```unfinished", true)]
        [InlineData("a < b and **c**", true)]
        [InlineData("`<b>` in code, and **bold**", true)]
        [InlineData("", false)]
        [InlineData(" \r\n\t", false)]
        [InlineData("plain text", false)]
        [InlineData("- a list\n- alone\n1. is a checklist", false)]
        [InlineData("#hashtag, C# and issue #7", false)]
        [InlineData("a > b, 2 ** 3 and [1] (see below)", false)]
        [InlineData("this | that", false)]
        [InlineData("~~~\na fence of tildes\n~~~", false)]
        [InlineData("<b>bold</b> and **bold**", false)]
        [InlineData("# Heading\n<table><tr><td>1</td></tr></table>", false)]
        public void OnlyTextWithAMarkdownSignCountsAsMarkdown(string text, bool markdown)
        {
            NoteStore.Save(NoteStore.Create("Note"), "Note", [], text);
            Assert.Equal(markdown, Assert.Single(NoteStore.List<NoteRecord>()).DetectedMarkdown);
        }

        [Fact]
        public void TheListAsksOnceWhetherToLookForMarkdown()
        {
            for (int i = 0; i < 5; i++) NoteStore.Save(NoteStore.Create("Note"), "Note", [], "a **bold** word");
            int asked = 0;
            string? answer = null;
            EngineHost.GetSetting = name => { if (name == "DetectMarkdown") asked++; return answer; };

            Assert.All(NoteStore.List<NoteRecord>(), note => Assert.True(note.DetectedMarkdown));
            Assert.Equal(1, asked);

            answer = "off";
            Assert.All(NoteStore.List<NoteRecord>(), note => Assert.False(note.DetectedMarkdown));
        }
    }
}
