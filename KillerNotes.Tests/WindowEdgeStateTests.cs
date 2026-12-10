using KillerNotes.Shell;
using Xunit;

namespace KillerNotes.Tests
{
    // The 1px client edge round the main window. Windows 11 draws its own outline on a floating
    // window, so the client edge stands down there, but not on a snapped one, which would then
    // have no edge against the window beside it. A window that fills the screen, maximized or
    // snapped to the whole work area, goes without one.
    public sealed class WindowEdgeStateTests
    {
        [Fact]
        public void ASnappedWindowKeepsItsEdgeEvenWhenWindowsDrawsTheCorners()
            => Assert.True(MainWindow.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: false, nativeCorners: true));

        [Fact]
        public void AWindowSnappedToTheWholeScreenHasNoEdge()
            => Assert.False(MainWindow.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: true, nativeCorners: true));

        [Fact]
        public void AFloatingWindowLeavesTheEdgeToWindows()
            => Assert.False(MainWindow.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, nativeCorners: true));

        [Fact]
        public void AMaximizedWindowHasNoEdge()
            => Assert.False(MainWindow.ShowsClientEdge(maximized: true, snapped: false, fillsScreen: true, nativeCorners: true));

        [Fact]
        public void WithoutTheWindows11CornerApiTheClientDrawsTheEdge()
        {
            Assert.True(MainWindow.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, nativeCorners: false));
            Assert.True(MainWindow.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: false, nativeCorners: false));
        }
    }
}
