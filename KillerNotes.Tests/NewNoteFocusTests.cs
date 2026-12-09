using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    /// <summary>
    /// Ctrl+N, the New button and the tab strip's + put the cursor in the title so a new note can
    /// be named. "Start new notes in the body" (App Settings) sends it to the body instead, so a
    /// paste right after Ctrl+N lands in the note rather than the title.
    /// </summary>
    [Collection("Application resources")]   // the settings scope overrides HKCU for the whole process
    public sealed class NewNoteFocusTests
    {
        [Fact]
        public void ANewNoteStartsInTheTitleByDefault()
        {
            using var _ = new UiSettingsScope();
            Assert.True(MainWindow.NewNoteStartsInTitle(askedForTitle: true));
        }

        [Fact]
        public void TheSettingSendsANewNoteToTheBody()
        {
            using var _ = new UiSettingsScope();
            App.SetSetting(MainWindow.NewNoteInBodySetting, "1");
            Assert.False(MainWindow.NewNoteStartsInTitle(askedForTitle: true));
        }

        [Fact]
        public void TheBodyPathNeverMovesToTheTitle()
        {
            using var _ = new UiSettingsScope();
            Assert.False(MainWindow.NewNoteStartsInTitle(askedForTitle: false));
            App.SetSetting(MainWindow.NewNoteInBodySetting, "0");
            Assert.False(MainWindow.NewNoteStartsInTitle(askedForTitle: false));
        }
    }
}
