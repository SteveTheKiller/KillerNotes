using KillerNotes.Controls;
using Xunit;

namespace KillerNotes.Tests
{
    // The family rule for the window's own 1px edge (KillerUI DwmChrome.ShowsClientEdge). A window
    // that fills the screen, maximized or snapped to the whole work area, has no edge. A window
    // snapped smaller keeps one, because Windows 11 draws no outline on a snapped window. A
    // floating window keeps whatever the app draws there.
    public sealed class WindowEdgeStateTests
    {
        [Fact]
        public void ASnappedWindowKeepsItsEdgeEvenWhenWindowsDrawsTheFloatingOne()
            => Assert.True(DwmChrome.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: false, floatingEdge: false));

        [Fact]
        public void AWindowSnappedToTheWholeScreenHasNoEdge()
            => Assert.False(DwmChrome.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: true, floatingEdge: true));

        [Fact]
        public void AMaximizedWindowHasNoEdge()
            => Assert.False(DwmChrome.ShowsClientEdge(maximized: true, snapped: false, fillsScreen: true, floatingEdge: true));

        [Fact]
        public void AFloatingWindowKeepsTheAppsOwnChoice()
        {
            Assert.False(DwmChrome.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, floatingEdge: false));
            Assert.True(DwmChrome.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, floatingEdge: true));
        }
    }
}
