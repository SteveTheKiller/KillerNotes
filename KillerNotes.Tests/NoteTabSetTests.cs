using System.Linq;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // Each open note has exactly one tab. Opening a note that already has a tab switches to it,
    // and closing the active tab hands the editor to its neighbor.
    public sealed class NoteTabSetTests
    {
        private static long[] Ids(NoteTabSet tabs) => tabs.Tabs.Select(t => t.NoteId).ToArray();

        [Fact]
        public void OpeningANoteAddsItsTabAtTheEndAndMakesItActive()
        {
            var tabs = new NoteTabSet();
            tabs.Open(4);
            tabs.Open(9);
            Assert.Equal(new long[] { 4, 9 }, Ids(tabs));
            Assert.Equal(9, tabs.ActiveId);
            Assert.True(tabs.Tabs[1].IsActive);
            Assert.False(tabs.Tabs[0].IsActive);
        }

        [Fact]
        public void RestoringASavedStripLeavesNoTabActiveUntilANoteOpens()
        {
            var tabs = new NoteTabSet();
            tabs.Open(1);
            tabs.Restore(new long[] { 5, 7, 5 });
            Assert.Equal(new long[] { 5, 7 }, Ids(tabs));
            Assert.Equal(-1, tabs.ActiveId);
            Assert.DoesNotContain(tabs.Tabs, t => t.IsActive);
            tabs.Open(7);
            Assert.Equal(new long[] { 5, 7 }, Ids(tabs));
            Assert.True(tabs.Tabs[1].IsActive);
        }

        [Fact]
        public void OpeningAnAlreadyOpenNoteSwitchesToItsTabWithoutACopy()
        {
            var tabs = new NoteTabSet();
            tabs.Open(4);
            tabs.Open(9);
            tabs.Open(4);
            Assert.Equal(new long[] { 4, 9 }, Ids(tabs));
            Assert.Equal(4, tabs.ActiveId);
        }

        [Fact]
        public void ClosingTheActiveTabActivatesTheTabToItsRightThenItsLeft()
        {
            var tabs = new NoteTabSet();
            foreach (long id in new long[] { 1, 2, 3 }) tabs.Open(id);
            tabs.Open(2);
            Assert.Equal(3, tabs.Close(2));
            Assert.Equal(new long[] { 1, 3 }, Ids(tabs));
            // The window opens the note Close names, which makes its tab active.
            tabs.Open(3);
            Assert.Equal(1, tabs.Close(3));
            tabs.Open(1);
            Assert.Null(tabs.Close(1));
            Assert.Empty(tabs.Tabs);
            Assert.Equal(-1, tabs.ActiveId);
        }

        [Fact]
        public void ClosingABackgroundTabLeavesTheActiveTabAlone()
        {
            var tabs = new NoteTabSet();
            foreach (long id in new long[] { 1, 2, 3 }) tabs.Open(id);
            Assert.Null(tabs.Close(1));
            Assert.Equal(3, tabs.ActiveId);
        }

        [Fact]
        public void PruningDropsTabsWhoseNotesAreGoneAndNamesTheNextNote()
        {
            var tabs = new NoteTabSet();
            foreach (long id in new long[] { 1, 2, 3, 4 }) tabs.Open(id);
            tabs.Open(3);
            var next = tabs.Prune(id => id is 1 or 4);
            Assert.Equal(new long[] { 1, 4 }, Ids(tabs));
            Assert.True(next.ActiveRemoved);
            Assert.Equal(4, next.NextId);

            var none = tabs.Prune(id => id == 1);
            Assert.False(none.ActiveRemoved);
            Assert.Equal(new long[] { 1 }, Ids(tabs));
        }

        [Fact]
        public void TheStripMarksTheTabBeforeTheActiveOneAndTheEnds()
        {
            var tabs = new NoteTabSet();
            foreach (long id in new long[] { 1, 2, 3 }) tabs.Open(id);
            tabs.Open(2);
            Assert.True(tabs.Tabs[0].IsFirst);
            Assert.True(tabs.Tabs[0].BeforeActive);
            Assert.False(tabs.Tabs[1].BeforeActive);
            Assert.True(tabs.Tabs[2].IsLast);
        }

        [Fact]
        public void TheSessionRoundTripsForTheSameDatabaseOnly()
        {
            var tabs = new NoteTabSet();
            foreach (long id in new long[] { 7, 3, 12 }) tabs.Open(id);
            string saved = tabs.Serialize(@"C:\Notes\a.db");

            Assert.Equal(new long[] { 7, 3, 12 }, NoteTabSet.Parse(saved, @"C:\Notes\a.db"));
            Assert.Equal(new long[] { 7, 3, 12 }, NoteTabSet.Parse(saved, @"c:\notes\A.db"));
            Assert.Empty(NoteTabSet.Parse(saved, @"C:\Notes\b.db"));
            Assert.Empty(NoteTabSet.Parse(null, @"C:\Notes\a.db"));
            Assert.Empty(NoteTabSet.Parse("garbage", @"C:\Notes\a.db"));
        }

        [Fact]
        public void MovingATabReordersTheStrip()
        {
            var tabs = new NoteTabSet();
            foreach (long id in new long[] { 1, 2, 3 }) tabs.Open(id);
            tabs.Move(3, 0);
            Assert.Equal(new long[] { 3, 1, 2 }, Ids(tabs));
            Assert.True(tabs.Tabs[0].IsFirst);
            Assert.True(tabs.Tabs[0].IsActive);
        }
    }
}
