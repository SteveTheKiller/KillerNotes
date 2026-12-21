using KillerFamily.Accessibility;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>The wheel and drag settings people set on their desktop, as Windows' own are read there.</summary>
    public sealed class DesktopInputTests
    {
        [Fact]
        public void KdeGivesItsWheelLinesAndDragDistance() =>
            Assert.Equal((5, 10.0), DesktopInput.Read("[General]\nx=1\n[KDE]\nWheelScrollLines=5\nStartDragDist=10\n", null));

        [Fact]
        public void GtkGivesItsDragThreshold() =>
            Assert.Equal((3, 8.0), DesktopInput.Read(null, "[Settings]\ngtk-dnd-drag-threshold = 8\n"));

        [Fact]
        public void WithNothingSetTheyAreWindowsDefaults()
        {
            Assert.Equal((3, 4.0), DesktopInput.Read(null, null));
            Assert.Equal((3, 4.0), DesktopInput.Read("[KDE]\nWheelScrollLines=zero\nStartDragDist=-2\n", "[Settings]\n"));
        }
    }
}
