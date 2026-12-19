using KillerNotes.Documents;

namespace KillerNotes.Shell;

/// <summary>
/// A note's document in the Linux app, where the Windows app has a FlowDocument: the open note's, which the window
/// draws with Surface, or one put aside, as Lock now's held edits are. Moving it moves the NoteNode itself, so a
/// recording chip, a sketch and a floated picture go with the text, as the Windows blocks do.
/// </summary>
internal sealed class NoteContent
{
    /// <summary>The empty note a new or cleared editor holds, as the Android app makes it.</summary>
    internal static NoteNode Empty => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph().With("Margin", "0,0,0,0"));

    internal NoteNode Note { get; private set; } = Empty;

    /// <summary>Raised when the note was swapped, so the window draws the new one.</summary>
    internal event Action? Replaced;

    internal void Replace(NoteNode note)
    {
        Note = note;
        Replaced?.Invoke();
    }

    /// <summary>Moves this one's note into <paramref name="to"/>, and leaves this one empty.</summary>
    internal void MoveTo(NoteContent to)
    {
        var note = Note;
        Replace(Empty);
        to.Replace(note);
    }
}
