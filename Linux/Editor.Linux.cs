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
        // The title in the editor is the list's, which can be older than the stored one.
        _openStamp = meta.Title == stored.Title ? stored.Stamp : NoteStore.StampOf(meta.Title, meta.Format, NoteStore.LoadContent(id));
        _loadFailed = stored.Why == StoredNote.State.Unreadable;
        _loadError = stored.Problem;
        _oldAttachments = stored.Why == StoredNote.State.OldAttachments;
        // Saving a note without one of its sketches removes the sketch's data, so all of it is held for as long as
        // the note is open and undoing the deletion brings it back.
        _recordingCache = stored.AllHeld.ToDictionary(a => a.Hash, StringComparer.Ordinal);
        _dropLegacyRecordings = false;
        var note = stored.Note;
        int? recovered = _oldAttachments && !NoteStore.IsReadOnly && !meta.IsDeleted ? TakeOverOld(id, ref note) : null;
        if (recovered != null) _oldAttachments = false;
        Editor.Open(NoteEditor.WithLineAtEnd(note));
        SetTrashReadOnly(meta.IsDeleted);   // Trash.cs, before ApplyFormatMode, which reads it
        if (NoteIsViewOnly) Editor.IsReadOnly = TitleBox.IsReadOnly = true;
        ApplyFormatMode();
        LoadSyntaxHighlightState(meta.SyntaxHighlight);
        ApplyWordWrap(_wordWrap);
        // As on Windows, the next save after an edit stores them the new way; until then the old rows stay.
        if (recovered is > 0) StatusText.Text = string.Format(Loc("Str_Dict_Recovered"), recovered);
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
    // are drawn over it and never in it. The direction of a line is never in it either.
    private static bool EditorGestureInFlight => false;
    private static bool IsPaintingEditor => false;
    private static bool IsApplyingDirection => false;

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

    // Set when the old recordings of the open note came back as pictures at its end, so the save that stores them
    // removes the old rows, as on Windows (Editor.RecordingStore.cs).
    private bool _dropLegacyRecordings;
    private void OnRichDocumentSaved() => _dropLegacyRecordings = false;

    /// <summary>
    /// Takes over a note's sketches and recordings from before 1.6.0, as the Windows app does: each sketch goes on the
    /// picture its number was counted on (LegacySketches), and the recordings come back as pictures at the end of the
    /// note. A note whose pictures already carry markers was taken over before, and its old rows are left alone. Old
    /// ink can't be read here, so a note with any is not taken over. Says how many recordings came back, or null.
    /// </summary>
    private int? TakeOverOld(long id, ref NoteNode note)
    {
        var markers = note.Descendants().Where(n => n.Kind == NodeKind.Image)
            .Select(n => Attachments.TryParseMarker(n["ToolTip"], out var kind, out _) ? kind : (AttachmentKind?)null).ToList();
        var sketches = markers.Contains(AttachmentKind.Sketch) ? [] : NoteStore.LoadSketches(id);
        if (sketches.Values.Any(payload => !SketchData.LooksLikeJson(payload))) return null;
        var counted = LegacySketches.Pictures(note);
        foreach (var (key, payload) in sketches.OrderBy(pair => pair.Key))
        {
            if (key < 0 || key >= counted.Count) continue;
            var sketch = new Attachment(AttachmentKind.Sketch, payload);
            Remember(sketch);
            var picture = NoteTree.At(note, counted[key], counted[key].Length);
            note = NoteTree.Replace(note, counted[key], counted[key].Length, picture.With("ToolTip", Attachments.Marker(AttachmentKind.Sketch, sketch.Hash)));
        }
        if (markers.Contains(AttachmentKind.Recording)) return 0;
        var index = NoteStore.LoadRecordingIndex(id);
        var line = new List<NoteNode>();
        foreach (int ord in index.Keys.OrderBy(k => k))
        {
            if (NoteStore.LoadRecordingRaw(id, ord) is not { } raw) continue;
            var recording = new Attachment(AttachmentKind.Recording, raw, index[ord]);
            Remember(recording);
            line.Add(PictureFile.Recording(recording.Hash));
            line.Add(NoteNode.Run(" "));
        }
        if (line.Count == 0) return 0;
        note = note.WithChildren([.. note.Children, NoteNode.Paragraph([.. line])]);
        _dropLegacyRecordings = true;
        return index.Count;
    }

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
