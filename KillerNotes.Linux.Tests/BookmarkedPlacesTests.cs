using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The file window lists the folders bookmarked in the desktop's own file manager, from GNOME's list and KDE's.</summary>
    public sealed class BookmarkedPlacesTests
    {
        [Fact]
        public void GnomesBookmarksKeepTheirNamesAndLeaveOutServers() =>
            Assert.Equal([("", "/home/me/Projects"), ("Client work", "/home/me/Client work"), ("Café", "/home/me/Café")],
                FileDialog.GtkBookmarks("file:///home/me/Projects\nfile:///home/me/Client%20work Client work\nsftp://server/home Server\n\nfile:///home/me/Caf%C3%A9/ Café\n"));

        [Fact]
        public void KdesPlacesLeaveOutTheDiskTheTrashAndTheHiddenOnes() =>
            Assert.Equal([("Projects", "/home/me/Projects"), ("Home", "/home/me")], FileDialog.KdePlaces("""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE xbel>
                <xbel xmlns:bookmark="http://www.freedesktop.org/standards/desktop-bookmarks" xmlns:kdepriv="http://www.kde.org/kdepriv">
                 <bookmark href="file:///home/me/Projects"><title>Projects</title></bookmark>
                 <bookmark href="file:///home/me"><title>Home</title><info><metadata owner="http://www.kde.org"><isSystemItem>true</isSystemItem><IsHidden>false</IsHidden></metadata></info></bookmark>
                 <bookmark href="file:///home/me/Old"><title>Old</title><info><metadata owner="http://www.kde.org"><IsHidden>true</IsHidden></metadata></info></bookmark>
                 <bookmark href="file:///"><title>Root</title></bookmark>
                 <bookmark href="trash:/"><title>Trash</title></bookmark>
                </xbel>
                """));
    }
}
