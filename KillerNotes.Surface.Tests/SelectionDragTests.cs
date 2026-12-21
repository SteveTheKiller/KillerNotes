using Avalonia.Headless;
using Avalonia.Input;
using KillerNotes.Documents;
using KillerNotes.Surface;
using Xunit;

namespace KillerNotes.Surface.Tests
{
    /// <summary>Where the platform has no drag and drop, as on Android, a mouse or pen press in the selection selects
    /// from there as any other press does.</summary>
    public sealed class SelectionDragTests
    {
        [Fact]
        public Task WithoutDragAndDropAPressInTheSelectionStartsANewOne() => Stage.Run("<P>alpha beta gamma</P>", stage =>
        {
            var was = NoteSurface.StartDrag;
            NoteSurface.StartDrag = null;
            try
            {
                stage.Editor.Select(new NotePosition(0, 6), new NotePosition(0, 11));
                var (from, to) = (stage.At(0, 8), stage.At(0, 14));
                stage.Window.MouseDown(from, MouseButton.Left);
                stage.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
                stage.Window.MouseUp(to, MouseButton.Left);
                Assert.Equal((new NotePosition(0, 8), new NotePosition(0, 14)), (stage.Editor.Start, stage.Editor.End));
            }
            finally { NoteSurface.StartDrag = was; }
        });
    }
}
