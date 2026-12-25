using Avalonia.Controls;
using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Engine.Tests;
using KillerNotes.Models;
using KillerNotes.Services;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Linux.Window.Tests
{
    /// <summary>A note is saved two seconds after every pause in typing, on the window's thread.</summary>
    public sealed class AutosaveTests
    {
        private static void Call(RealWindow real, string method, params object?[] with) =>
            typeof(MainWindow).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(real.Window, with);

        private static List<Note> Rows(RealWindow real) => [.. real.Named<ListBox>("NotesList").Items.OfType<Note>()];

        private static void Name(RealWindow real, string title)
        {
            real.Click(real.Named<TextBox>("TitleBox"));
            real.Press(Key.A, RawInputModifiers.Control);
            real.Type(title);
            real.Surface.Focus();
        }

        private static void TypeAndSave(RealWindow real, string more)
        {
            real.Surface.Focus();
            real.Type(more);
            Call(real, "SaveCurrentNote", true);   // what the timer calls
            real.Settle();
        }

        private static long Add(string title, string text)
        {
            long id = NoteStore.Create(title);
            NoteStore.Save(id, title, NotePackage.Write(MarkdownNote.ToNote(text)), text);
            return id;
        }

        [Fact]
        public Task ItCostsTheSameInALargeNotepad() => RealWindow.Run(real =>
        {
            real.WriteNote("start");
            Name(real, "Rack plan");
            TypeAndSave(real, " one");
            int few = Sqlite.Steps(() => TypeAndSave(real, " two"));
            long[] made = [.. Enumerable.Range(0, 400).Select(i => Add("One of many " + i, "text of its own"))];
            try
            {
                Call(real, "RefreshList", true);
                TypeAndSave(real, " three");
                int many = Sqlite.Steps(() => TypeAndSave(real, " four"));
                Assert.True(many < few * 1.2, $"{few} steps, and {many} with 400 notes more.");
                Assert.Equal("start one two three four", Rows(real).Single(n => n.Id == real.NoteId).Snippet);
            }
            finally
            {
                foreach (long id in made) NoteStore.DeleteForever(id);
                Call(real, "RefreshList", true);
            }
        });

        [Fact]
        public Task ItShowsWhatWasWrittenPastTheList() => RealWindow.Run(real =>
        {
            real.WriteNote("start");
            Name(real, "Rack plan");
            long other = Add("Other", "no word of it");
            Call(real, "RefreshList", true);
            TypeAndSave(real, " one");
            Note Other() => Rows(real).Single(n => n.Id == other);
            try
            {
                NoteStore.SetNoteTags(other, "rack");
                TypeAndSave(real, " two");
                Assert.Equal("rack", Assert.Single(Other().Chips).Name);

                NoteStore.AddGroup("Racks");
                TypeAndSave(real, " and");
                Assert.Contains(real.Named<ListBox>("NotesList").Items.OfType<GroupHeader>(), g => g.Path == "Racks");

                Sqlite.FromOutside($"UPDATE notes SET pinned = 1 WHERE id = {other}");
                TypeAndSave(real, " three");
                Assert.True(Other().Pinned);

                NoteStore.Save(other, "Other", [], "see the rack plan");
                TypeAndSave(real, " four");
                bool Mentioned() => real.Find<Button>().Any(b => b.IsEffectivelyVisible && Equals(b.Content, "Other"));
                Assert.True(Mentioned());
                Name(real, "Cellar");
                TypeAndSave(real, " five");
                Assert.False(Mentioned());
                Name(real, "Rack plan");
                TypeAndSave(real, " six");
                Assert.True(Mentioned());

                NoteStore.Trash(other);
                TypeAndSave(real, " seven");
                Assert.DoesNotContain(Rows(real), n => n.Id == other && !n.IsDeleted);
                Assert.False(Mentioned());
            }
            finally
            {
                NoteStore.DeleteForever(other);
                NoteStore.DeleteGroup("Racks");
                Call(real, "RefreshList", true);
            }
        });

        /// <summary>A setting isn't written into the notepad, so no save would tell.</summary>
        [Fact]
        public Task TheMcpSwitchForMarkdownReachesTheListByItself() => RealWindow.Run(real =>
        {
            long note = Add("Marked", "a **bold** word");
            Call(real, "RefreshList", true);
            bool Badge() => Rows(real).Single(n => n.Id == note).DetectedMarkdown;
            Assert.True(Badge());
            try
            {
                Call(real, "TryExecuteMcpAction", "detect-markdown", new List<string> { "--value", "off" }, null);
                Assert.False(Badge());
            }
            finally
            {
                Call(real, "TryExecuteMcpAction", "detect-markdown", new List<string> { "--value", "on" }, null);
                NoteStore.DeleteForever(note);
                Call(real, "RefreshList", true);
            }
        });

        [Fact]
        public Task ARenameMovesTheNoteInAListSortedByTitle() => RealWindow.Run(real =>
        {
            long middle = Add("MMM", "text");
            real.WriteNote("start");
            Name(real, "AAA");
            Call(real, "SetSort", "title", true);
            bool IsFirst()
            {
                var ids = Rows(real).Select(n => n.Id).ToList();
                return ids.IndexOf(real.NoteId) < ids.IndexOf(middle);
            }
            try
            {
                TypeAndSave(real, " one");
                Assert.True(IsFirst());
                Name(real, "ZZZ");
                TypeAndSave(real, " two");
                Assert.False(IsFirst());
                // The save that comes with a click into another window moves no rows. The next one makes up for it.
                Name(real, "AAA");
                Call(real, "SaveCurrentNote", false);
                TypeAndSave(real, " three");
                Assert.True(IsFirst());
            }
            finally
            {
                NoteStore.DeleteForever(middle);
                Call(real, "SetSort", "created", false);
            }
        });

        [Fact]
        public Task ANoteThatNoLongerMatchesLeavesTheSearch() => RealWindow.Run(real =>
        {
            real.WriteNote("quokka");
            TypeAndSave(real, " one");
            var search = real.Named<TextBox>("SearchBox");
            search.Text = "quokka";
            try
            {
                real.Settle();
                Assert.Equal(real.NoteId, Assert.Single(Rows(real)).Id);
                real.Surface.Focus();
                real.Press(Key.A, RawInputModifiers.Control);
                TypeAndSave(real, "nothing");
                Assert.Empty(Rows(real));
            }
            finally { search.Text = ""; real.Settle(); }
        });
    }
}
