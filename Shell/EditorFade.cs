namespace KillerNotes.Shell
{
    // The note text fades out at the top and bottom of the pane while there is more to scroll that
    // way, as the sidebar's note list does. The pane and the scrollbar stay whole.
    public partial class MainWindow
    {
        private void InitEditorFade() =>
            Controls.ScrollFade.SetEdges(Editor, Controls.FadeEdges.Top | Controls.FadeEdges.Bottom);
    }
}
