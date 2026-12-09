using System.Windows;
using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// With the format bar docked, the title scrolls away with the note instead of staying pinned
    /// under the bar. It rides at the top of the editor, the document's top padding makes room for
    /// it, and it moves by the editor's own scroll offset. Floating, it stays where it always was.
    /// </summary>
    public sealed class DockedTitleScrollTests
    {
        [Fact]
        public void TheTitleRidesWithTheNoteOnlyWhenTheBarIsDocked()
        {
            Assert.True(MainWindow.TitleRidesWithNote(docked: true, editorVisible: true, titleVisible: true));
            Assert.False(MainWindow.TitleRidesWithNote(docked: false, editorVisible: true, titleVisible: true));
        }

        [Fact]
        public void TheTitleStaysUnderTheBarWhenTheEditorIsHidden()
        {
            // Preview-only view and the empty notepad hide the editor; the title has nothing to ride on.
            Assert.False(MainWindow.TitleRidesWithNote(docked: true, editorVisible: false, titleVisible: true));
            Assert.False(MainWindow.TitleRidesWithNote(docked: true, editorVisible: true, titleVisible: false));
        }

        [Fact]
        public void TheTitleHeightIsAddedToTheTopPaddingOnly()
        {
            var basePadding = new Thickness(5, 2, 5, 0);
            Assert.Equal(new Thickness(5, 46, 5, 0), MainWindow.WithTitleInset(basePadding, 44));
            Assert.Equal(basePadding, MainWindow.WithTitleInset(basePadding, 0));
        }

        [Fact]
        public void TheTitleMovesExactlyAsFarAsTheNoteScrolls()
        {
            Assert.Equal(0, MainWindow.TitleShift(0));
            Assert.Equal(-120.5, MainWindow.TitleShift(120.5));
        }
    }
}
