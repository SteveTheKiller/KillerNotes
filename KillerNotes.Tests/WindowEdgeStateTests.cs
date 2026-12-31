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

        /// <summary>KillerNotes' own window: a line all around while it floats, also where Windows 11 draws an outline.
        /// In a Windows contrast theme that outline is the only one.</summary>
        [Theory]
        [InlineData(false, false, false, true, false, true)]
        [InlineData(false, false, false, false, false, true)]
        [InlineData(false, true, false, true, false, true)]
        [InlineData(true, false, true, true, false, false)]
        [InlineData(false, true, true, true, false, false)]
        [InlineData(false, false, false, true, true, false)]
        [InlineData(false, false, false, false, true, true)]
        public void TheMainWindowHasItsLineWhileItFloats(bool maximized, bool snapped, bool fillsScreen, bool windowsOutlines, bool contrast, bool line)
            => Assert.Equal(line, Shell.MainWindow.DrawsLine(maximized, snapped, fillsScreen, windowsOutlines, contrast));

        [Fact]
        public void AFloatingWindowKeepsTheAppsOwnChoice()
        {
            Assert.False(DwmChrome.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, floatingEdge: false));
            Assert.True(DwmChrome.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, floatingEdge: true));
        }
    }
}
