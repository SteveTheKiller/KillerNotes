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

        /// <summary>Another one after a save that found another text in the note.</summary>
        internal long Id { get; private set; }
        internal string Title { get; private set; } = "";
        internal bool IsMarkdown { get; private init; }

        /// <summary>The note as it stands in the database.</summary>
        internal NoteNode Note { get; private set; } = Empty;

        /// <summary>Which note a save may replace (NoteStore.StampOf).</summary>
        internal string? Stamp { get; private set; }

        /// <summary>Sync was turned on while the note was open. Until now nobody else could change it.</summary>
        internal void TakeStamp() => Stamp ??= NoteStore.StampNow(Id);

        internal State Why { get; private init; }

        /// <summary>What was wrong with a note that could not be read.</summary>
        internal string Problem { get; private init; } = "";

        internal bool CanEdit => Why == State.Ready;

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
                Stamp = NoteStore.StampOf(row.Title, row.Format, content),
                Problem = problem,
                Why = problem.Length > 0 ? State.Unreadable
                    : row.IsDeleted ? State.InTrash
                    : NoteStore.IsReadOnly ? State.DatabaseReadOnly
                    : NoteStore.LoadSketches(id).Count > 0 && !Names(AttachmentKind.Sketch) || NoteStore.LoadRecordingIndex(id).Count > 0 && !Names(AttachmentKind.Recording) ? State.OldAttachments
                    : State.Ready,
            };
            // One that was taken over keeps its old rows, for the versions in its history.
            bool Names(AttachmentKind kind) => note.Descendants().Any(n => Attachments.TryParseMarker(n["ToolTip"], out var named, out _) && named == kind);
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
        /// failure throws and leaves everything as it was, so the same call can be made again. If another
        /// device's text is in the note by now, that stays, and this becomes a note of its own.</summary>
        internal bool Save(string title, NoteNode note)
        {
            if (!CanEdit || (title == Title && ReferenceEquals(note, Note))) return false;
            if (IsMarkdown)
            {
                string text = MarkdownNote.TextOf(note);
                byte[] content = MarkdownNote.Encode(text);
                try { Stamp = NoteStore.SaveMarkdown(Id, title, content, text, Stamp); }
                catch (NoteChangedException) { (Id, Stamp) = NoteStore.SaveBeside(Id, title, NoteRecord.FormatMarkdown, content, text, WikiLinks.Parse(text), []); }
            }
            else
            {
                var (content, text, held) = Pack(note, Held);
                string labels = Labels(note, Held), plain = labels.Length == 0 ? text : text + "\n" + labels;
                try { Stamp = NoteStore.SaveEditorState(Id, title, content, plain, WikiLinks.Parse(text), held, basedOn: Stamp); }
                catch (NoteChangedException) { (Id, Stamp) = NoteStore.SaveBeside(Id, title, NoteRecord.FormatRich, content, plain, WikiLinks.Parse(text), held); }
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

        internal static string Labels(NoteNode note, Func<string, Attachment?> held) => NoteText.OfSketches(note, held);

        /// <summary>The drawing or recording a picture in the note stands for, or null for a plain picture.</summary>
        internal Attachment? HeldBy(NoteNode picture) =>
            Attachments.TryParseMarker(picture["ToolTip"], out _, out string hash) ? Held(hash) : null;
    }
}
