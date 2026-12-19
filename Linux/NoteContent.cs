using KillerNotes.Documents;

namespace KillerNotes.Shell;

/// <summary>
/// A note's document in the Linux app, where the Windows app has a FlowDocument: the open note's, which reads and
/// writes the editor itself, or one put aside, as Lock now's held edits are. Moving it moves the NoteNode itself, so a
/// recording chip, a sketch and a floated picture go with the text, as the Windows blocks do.
/// </summary>
internal sealed class NoteContent
{
    /// <summary>The empty note a new or cleared editor holds, as the Android app makes it.</summary>
    internal static NoteNode Empty => Screens.OpenNote.Empty;

    private readonly Func<NoteNode>? _read;
    private readonly Action<NoteNode>? _write;
    private NoteNode _note = Empty;

    /// <summary>One put aside.</summary>
    internal NoteContent() { }

    /// <summary>The open note's. It has no copy of its own: a lock has to hold what was typed a moment ago, not the
    /// note as it was loaded.</summary>
    internal NoteContent(Func<NoteNode> read, Action<NoteNode> write) => (_read, _write) = (read, write);

    internal NoteNode Note => _read?.Invoke() ?? _note;

    internal void Replace(NoteNode note)
    {
        if (_write != null) _write(note); else _note = note;
    }

    /// <summary>Moves this one's note into <paramref name="to"/>, and leaves this one empty.</summary>
    internal void MoveTo(NoteContent to)
    {
        var note = Note;
        Replace(Empty);
        to.Replace(note);
    }
}
