// Sizing pictures by their corners and dragging them to where the text goes around them. The surface does both
// (Surface/NoteSurface.Pictures.cs). On Windows: ImageResize.cs and Editor.Float.cs.
using KillerNotes.Controls;

namespace KillerNotes.Shell;

public partial class MainWindow
{
    private void InitFloat()
    {
        Editor.Surface.MovesPictures = true;
        (Editor.Surface.GrabCursor, Editor.Surface.HeldCursor) = (DragCursors.Open, DragCursors.Closed);
    }

    /// <summary>Lets go of a picture that is held when the app locks by itself (LockNow.cs). It stays where it was.</summary>
    private void AbandonEditorGestures() => Editor.Surface.LetGo();
}
