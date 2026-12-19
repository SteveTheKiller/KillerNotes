// What opening, saving and locking a note ask of the editor. Shell/Editor.Document.cs, Editor.cs and
// Editor.RecordingStore.cs answer the same for the RichTextBox.
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;
using StoredNote = KillerNotes.Screens.OpenNote;   // the window has a method of that name

namespace KillerNotes.Shell;

public partial class MainWindow
{
    private readonly NoteView Editor = new();

    // ---- Opening ----

    private static IDisposable? BeginDocumentLoad() => null;   // a surface starts with nothing to undo

    private bool _oldAttachments;

    /// <summary>Puts the stored note in the editor. One that cannot be read leaves the editor empty with _loadFailed
    /// set, which blocks the save path.</summary>
    private void LoadIntoEditor(long id, Note meta)
    {
        StopEmbeddedPlayback();
        _currentFormat = meta.Format;
        var stored = StoredNote.Load(id) ?? throw new InvalidOperationException("The note is no longer in the notepad.");
        _loadFailed = stored.Why == StoredNote.State.Unreadable;
        _loadError = stored.Problem;
        _oldAttachments = stored.Why == StoredNote.State.OldAttachments;
        // Saving a note without one of its sketches removes the sketch's data, so all of it is held for as long as
        // the note is open and undoing the deletion brings it back.
        _recordingCache = stored.AllHeld.ToDictionary(a => a.Hash, StringComparer.Ordinal);
        Editor.Open(NoteEditor.WithLineAtEnd(stored.Note));
        SetTrashReadOnly(meta.IsDeleted);   // Trash.cs, before ApplyFormatMode, which reads it
        if (NoteIsViewOnly) Editor.IsReadOnly = TitleBox.IsReadOnly = true;
        ApplyFormatMode();
        LoadSyntaxHighlightState(meta.SyntaxHighlight);
        ApplyWordWrap(_wordWrap);
    }

    /// <summary>A note that is shown and not kept whole: one that could not be read, or one with the sketches and
    /// recordings of versions before 1.6.0, which only the Windows app takes over.</summary>
    private bool NoteIsViewOnly => _loadFailed || _oldAttachments;
    private string ViewOnlyReason => _loadFailed ? string.Format(Loc("Str_St_NoteLoadFailed"), _loadError) : Loc("Str_Phone_OldAttachments");

    private void CollapseSelection() => Editor.Engine.MoveTo(default);

    // The marker of each picture names its sketch or recording, and _recordingCache holds it from the load on.
    private static void ReattachPayloads(long _) { }

    private int CaretSymbol => NoteSymbols.Of(Editor.Engine.Note, Editor.Engine.Caret);
    private void PutCaretAtSymbol(int symbol) => Editor.Engine.MoveTo(NoteSymbols.At(Editor.Engine.Note, symbol));

    // ---- Saving ----

    // The note is an object that never changes, so a save in the middle of a drag reads it whole, and syntax colors
    // are drawn over it and never in it.
    private const bool EditorGestureInFlight = false, IsPaintingEditor = false;

    private byte[] EditorContentForSave(List<Attachment> attachments, out string bodyText)
    {
        var note = Editor.Engine.Note;
        if (CurrentIsMarkdown)
        {
            bodyText = MarkdownNote.TextOf(note);
            return MarkdownNote.Encode(bodyText);
        }
        (byte[] content, bodyText, var held) = StoredNote.Pack(note, HeldAttachment);
        attachments.AddRange(held);
        return content;
    }

    private string CollectSketchLabelText() => CurrentIsMarkdown ? "" : StoredNote.Labels(Editor.Engine.Note, HeldAttachment);

    // Only the Windows app takes over the recordings of old versions, and a note with any is view only here.
    private const bool _dropLegacyRecordings = false;
    private static void OnRichDocumentSaved() { }

    // ---- The sketches and recordings of the open note ----

    // Named as on Windows, where it holds recordings only: sketch strokes sit on the pictures there.
    private Dictionary<string, Attachment>? _recordingCache;

    private void Remember(Attachment attachment) => (_recordingCache ??= new(StringComparer.Ordinal))[attachment.Hash] = attachment;

    /// <summary>What a picture's marker names. A note opened in the Trash held nothing at its load, so the store is
    /// asked too.</summary>
    private Attachment? HeldAttachment(string hash)
    {
        if (_recordingCache?.TryGetValue(hash, out var held) == true) return held;
        if (!NoteStore.IsOpen || NoteStore.GetAttachment(hash) is not { } stored) return null;
        Remember(stored);
        return stored;
    }

    // ---- Locking (LockNow.cs) ----

    /// <summary>The open note as Lock now holds and restores it, with everything typed up to this moment.</summary>
    private NoteContent OpenContent => field ??= new(() => Editor.Engine.Note, Editor.Open);

    /// <summary>Empties the editor, its undo and what the note held.</summary>
    private void ForgetEditorContent()
    {
        Editor.Open(NoteContent.Empty);
        _recordingCache = null;
        _recEditChip = null;
        _chips.Clear();
    }


    // ---- Edits ----

    private void InitEditor()
    {
        EditorHost.Child = Editor;
        Editor.TextChanged += (_, _) => OnEditorEdited();   // Notes.Document.cs
        InitEditorTools();
        InitSyntaxHighlighting();
        InitSketches();
    }

    private static void ApplyBodyDirection() { }   // Surface reads each line's direction from its letters as it draws
}
