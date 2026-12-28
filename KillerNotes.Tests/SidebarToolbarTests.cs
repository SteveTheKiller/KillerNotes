using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// The sidebar toolbar (Sidebar.cs): New note always keeps its word, and the sort button drops to its own row when
    /// the two can't share one.
    /// </summary>
    public sealed class SidebarToolbarTests
    {
        private const double NewNote = 128, Sort = 58;

        [Fact]
        public void New_note_and_the_sort_button_share_a_row_whenever_they_fit()
        {
            Assert.False(MainWindow.SidebarToolbarWraps(NewNote + Sort, NewNote, Sort));
        }

        [Fact]
        public void The_sort_button_wraps_when_new_note_cannot_fit_beside_it()
        {
            Assert.True(MainWindow.SidebarToolbarWraps(NewNote + Sort - 1, NewNote, Sort));
        }
    }
}
