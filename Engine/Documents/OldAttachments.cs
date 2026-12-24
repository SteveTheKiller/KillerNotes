using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>
    /// Before 1.6.0 a note's drawings and recordings were kept beside it by number, and nothing in the note named them. Taking
    /// such a note over puts each drawing on the picture its number was counted on (LegacySketches), and the recordings come
    /// back at the end of the note, as the Windows app does it when it opens and saves one. A note whose pictures already name
    /// drawings was taken over before, and what is still beside it is left alone. The same goes for recordings.
    /// </summary>
    internal static class OldAttachments
    {
        /// <summary>The note with its pictures naming what they are, what they name, and how many of those are recordings.
        /// Nothing in the list means that there was nothing to take over.</summary>
        /// <param name="recordings">Asked only for a note that names no recording yet.</param>
        internal static (NoteNode Note, List<Attachment> Named, int Recordings) TakeOver(NoteNode note, IReadOnlyDictionary<int, byte[]> sketches, Func<IReadOnlyList<Attachment>> recordings)
        {
            var kinds = note.Descendants().Where(n => n.Kind == NodeKind.Image)
                .Select(n => Attachments.TryParseMarker(n["ToolTip"], out var kind, out _) ? kind : (AttachmentKind?)null).ToList();
            var named = new List<Attachment>();
            if (sketches.Count > 0 && !kinds.Contains(AttachmentKind.Sketch))
            {
                var counted = LegacySketches.Pictures(note);
                foreach (var old in sketches.OrderBy(s => s.Key).Where(s => s.Key >= 0 && s.Key < counted.Count))
                {
                    var sketch = new Attachment(AttachmentKind.Sketch, old.Value);
                    named.Add(sketch);
                    var path = counted[old.Key];
                    note = NoteTree.Replace(note, path, path.Length, NoteTree.At(note, path, path.Length).With("ToolTip", Attachments.Marker(sketch.Kind, sketch.Hash)));
                }
            }
            if (kinds.Contains(AttachmentKind.Recording) || recordings() is not { Count: > 0 } heard) return (note, named, 0);
            named.AddRange(heard);
            note = note.WithChildren([.. note.Children, NoteNode.Paragraph([.. heard.SelectMany(r => new[] { Recording(r.Hash), NoteNode.Run(" ") })])]);
            return (note, named, heard.Count);
        }

        /// <summary>The picture that stands for a recording in the stored note. Its marker names the audio, and the
        /// editor draws the player over it.</summary>
        internal static NoteNode Recording(string hash) =>
            NoteNode.Image(new NotePicture(Dot, "png")).With("Stretch", "None").With("ToolTip", Attachments.Marker(AttachmentKind.Recording, hash));

        // One clear pixel.
        private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
    }
}
