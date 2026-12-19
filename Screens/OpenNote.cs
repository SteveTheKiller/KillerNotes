using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Screens
{
    /// <summary>
    /// One note as it was read from the database, and the only way back into it. A note that could not
    /// be read whole, or that holds something these screens cannot keep, is never written over.
    /// </summary>
    internal sealed class OpenNote
    {
        internal enum State { Ready, InTrash, DatabaseReadOnly, OldAttachments, Unreadable }

        private readonly Dictionary<string, Attachment> _attachments = [];

        private OpenNote(NoteRecord row) => Id = row.Id;

        internal long Id { get; }
        internal string Title { get; private set; } = "";
        internal bool IsMarkdown { get; private init; }

        /// <summary>The note as it stands in the database.</summary>
        internal NoteNode Note { get; private set; } = Empty;

        internal State Why { get; private init; }

        /// <summary>What was wrong with a note that could not be read.</summary>
        internal string Problem { get; private init; } = "";

        internal bool CanEdit => Why == State.Ready;

        /// <summary>Why the note cannot be changed, for whoever tries. Empty when it can be.</summary>
        internal string Reason(Words w) => Why switch
        {
            State.InTrash => w["St_InTrash"],
            State.DatabaseReadOnly => w.Of("St_ReadOnly", NoteStore.ReadOnlyOwner ?? "?"),
            State.OldAttachments => w["Phone_OldAttachments"],
            State.Unreadable => w.Of("St_NoteLoadFailed", Problem),
            _ => "",
        };

        internal static NoteNode Empty => NoteNode.Create(NodeKind.Section, NoteNode.Paragraph().With("Margin", "0,0,0,0"));

        /// <summary>Null when there is no such note any more.</summary>
        internal static OpenNote? Load(long id)
        {
            if (NoteStore.GetNote<NoteRecord>(id) is not { } row) return null;
            NoteNode note = Empty;
            string problem = "";
            byte[]? content = null;
            try
            {
                content = NoteStore.LoadContent(id);
                if (row.IsMarkdown) note = MarkdownNote.ToNote(MarkdownNote.Decode(content));
                else if (content != null) note = NotePackage.Read(content);
                if (note.Children.Count == 0) note = Empty;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                problem = ex.Message.Length > 0 ? ex.Message : ex.GetType().Name;
            }

            var open = new OpenNote(row)
            {
                Title = row.Title,
                IsMarkdown = row.IsMarkdown,
                Note = note,
                Problem = problem,
                Why = problem.Length > 0 ? State.Unreadable
                    : row.IsDeleted ? State.InTrash
                    : NoteStore.IsReadOnly ? State.DatabaseReadOnly
                    : NoteStore.LoadSketches(id).Count > 0 || NoteStore.LoadRecordingIndex(id).Count > 0 ? State.OldAttachments
                    : State.Ready,
            };
            // Saving a note without one of its sketches removes the sketch's data. It is held here for
            // as long as the note is open, so that undoing the deletion brings all of it back.
            if (open.CanEdit)
                foreach (string hash in Attachments.MarkersIn(content))
                    if (NoteStore.GetAttachment(hash) is { } attachment) open._attachments[hash] = attachment;
            return open;
        }

        /// <summary>Takes in a drawing or a recording that was just made, so that it is saved with the note
        /// for as long as a picture in the note names it.</summary>
        internal void Hold(Attachment attachment) => _attachments[attachment.Hash] = attachment;

        internal Attachment? Held(string hash) => _attachments.GetValueOrDefault(hash);

        /// <summary>Writes the note when it differs from what is stored, and says whether it did. A
        /// failure throws and leaves everything as it was, so the same call can be made again.</summary>
        internal bool Save(string title, NoteNode note)
        {
            if (!CanEdit || (title == Title && ReferenceEquals(note, Note))) return false;
            if (IsMarkdown)
            {
                string text = MarkdownNote.TextOf(note);
                NoteStore.SaveMarkdown(Id, title, MarkdownNote.Encode(text), text);
            }
            else
            {
                var (content, text, held) = Pack(note, Held);
                string labels = Labels(note, Held);
                NoteStore.SaveEditorState(Id, title, content, labels.Length == 0 ? text : text + "\n" + labels, WikiLinks.Parse(text), held);
            }
            (Title, Note) = (title, note);
            return true;
        }

        /// <summary>Everything held for the note, also what it no longer shows.</summary>
        internal IReadOnlyCollection<Attachment> AllHeld => _attachments.Values;

        /// <summary>A rich note as it is stored, its text, and the sketches and recordings that its pictures name.</summary>
        internal static (byte[] Content, string Text, List<Attachment> Held) Pack(NoteNode note, Func<string, Attachment?> held)
        {
            byte[] content = NotePackage.Write(note);
            return (content, NoteText.Of(note), [.. Attachments.MarkersIn(content).Select(held).OfType<Attachment>()]);
        }

        /// <summary>The words inside the note's sketches. They are stored after its own text, as the Windows
        /// app does it, so that a search finds them and the first line stays the note's.</summary>
        internal static string Labels(NoteNode note, Func<string, Attachment?> held)
        {
            var labels = new List<string>();
            foreach (var picture in note.Descendants().Where(n => n.Kind == NodeKind.Image))
                if (Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash) && held(hash) is { Kind: AttachmentKind.Sketch } sketch)
                    foreach (var o in SketchData.Deserialize(sketch.Payload))
                        if (o.Kind == SketchKind.Text && !string.IsNullOrWhiteSpace(o.Text)) labels.Add(o.Text!.Trim());
            return string.Join("\n", labels);
        }

        /// <summary>The drawing or recording a picture in the note stands for, or null for a plain picture.</summary>
        internal Attachment? HeldBy(NoteNode picture) =>
            Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash) ? Held(hash) : null;
    }
}
