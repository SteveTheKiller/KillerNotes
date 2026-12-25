using KillerNotes.Documents;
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

        private static void Type(long note, string title, string text) =>
            NoteStore.SaveEditorState(note, title, MarkdownNote.Encode(text), text, WikiLinks.Parse(text), []);

        /// <summary>The editor asks for the open note's links after every save.</summary>
        [Fact]
        public void ASaveUnderTheSameTitleDoesNotReadAllTitlesAgain()
        {
            long open = NoteStore.Create("Open"), target = NoteStore.Create("Target");
            for (int i = 0; i < 300; i++) NoteStore.Create("Note " + i);
            Type(open, "Open", "[[Target]]");
            Assert.Equal(target, Assert.Single(NoteStore.OutgoingLinks(open)).Id);

            Type(open, "Open", "[[Target]] and more");
            Assert.InRange(Sqlite.Steps(() => Assert.Equal(target, Assert.Single(NoteStore.OutgoingLinks(open)).Id)), 1, 300);
        }

        /// <summary>By it, the window knows after a save whether its list still holds.</summary>
        [Fact]
        public void TheListsMarkMovesWithEverythingTheSidebarShows()
        {
            long note = NoteStore.Create("Note");
            NoteStore.AddGroup("Work");
            NoteStore.AddTag("gear", "#FF0000");
            var mark = NoteStore.ListMarkNow();
            void Moves(string what, Action write)
            {
                write();
                var now = NoteStore.ListMarkNow();
                Assert.True(now != mark, what);
                mark = now;
            }

            Moves("a save", () => Type(note, "Note", "text"));
            Moves("links", () => NoteStore.SetLinks(note, ["Other"]));
            Moves("a tag on a note", () => NoteStore.SetNoteTags(note, "gear"));
            Moves("a tag's color", () => NoteStore.SetTagColor("gear", "#00FF00"));
            Moves("a tag less", () => NoteStore.DeleteTag("gear"));
            Moves("a note's group", () => NoteStore.SetNoteGroup(note, "Work"));
            Moves("a group's color", () => NoteStore.SetGroupColor("Work", "#00FF00"));
            Moves("a closed group", () => NoteStore.SetGroupCollapsed("Work", true));
            Moves("a group more", () => NoteStore.AddGroup("Home"));
            Moves("a pin", () => NoteStore.SetPinned(note, true));
            Moves("a title's color", () => NoteStore.SetTitleColor(note, "#00FF00"));
            Moves("the trash", () => NoteStore.Trash(note));
            Moves("a note more", () => NoteStore.Create("Another"));
            Moves("a note less", () => NoteStore.DeleteForever(note));
            Moves("another program", () => Sqlite.FromOutside("UPDATE notes SET pinned = 1"));

            NoteStore.SetNotePosition(NoteStore.List<NoteRecord>()[0].Id, 3, 40);
            Assert.Equal(mark, NoteStore.ListMarkNow());

            // Two notepads can have been written to equally often.
            NoteStore.Close();
            NoteStore.Open();
            mark = NoteStore.ListMarkNow();
            Moves("another notepad", () => { NoteStore.Close(); NoteStore.Open(); });
        }

        [Fact]
        public void ALinkFollowsEveryTitleThatComesOrGoes()
        {
            long open = NoteStore.Create("Open"), target = NoteStore.Create("Target");
            Type(open, "Open", "[[Target]]");
            long Linked() => Assert.Single(NoteStore.OutgoingLinks(open)).Id;
            Assert.Equal(target, Linked());

            Type(target, "Elsewhere", "text");
            Assert.Equal(-1, Linked());
            Type(target, "Target", "text");
            Assert.Equal(target, Linked());
            NoteStore.Trash(target);
            Assert.Equal(-1, Linked());
            NoteStore.Restore(target);
            Assert.Equal(target, Linked());
            NoteStore.DeleteForever(target);
            Assert.Equal(-1, Linked());
            target = NoteStore.Create("Target");
            Assert.Equal(target, Linked());
        }
    }
}
