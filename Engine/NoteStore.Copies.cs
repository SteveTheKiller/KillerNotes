using KillerNotes.Models;

namespace KillerNotes.Services
{
    public static partial class NoteStore
    {
        /// <summary>Stores a copy of a note under a new title and group: its tags, color, format,
        /// sketches and recordings come along. The app has already written the copy's body, because
        /// filling in a rich note's placeholders takes its own document type. Links are read from
        /// linkText, the body without the sketch label lines that plain ends with. Returns its id.</summary>
        internal static long AddCopy(NoteRecord source, string title, string? group, DateTime now,
            byte[] content, string plain, string linkText)
        {
            using var tx = _db!.BeginTransaction();
            if (group != null) EnsureGroupPath(group, tx);
            long id = AllocateNoteId(tx);
            using (var insert = _db.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = "INSERT INTO notes(id, title, notebook, tags, created, modified, content, plain, title_color, spellcheck, format, syntax, sort_order) " +
                    "VALUES ($id, $title, $group, $tags, $now, $now, $content, $plain, $color, $spell, $format, $syntax, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes))";
                insert.Parameters.AddWithValue("$id", id);
                insert.Parameters.AddWithValue("$title", title);
                insert.Parameters.AddWithValue("$group", group ?? "");
                insert.Parameters.AddWithValue("$tags", source.Tags);
                insert.Parameters.AddWithValue("$now", Ts(now));
                insert.Parameters.AddWithValue("$content", content);
                insert.Parameters.AddWithValue("$plain", plain);
                insert.Parameters.AddWithValue("$color", source.TitleColor);
                insert.Parameters.AddWithValue("$spell", source.SpellCheck ? 1 : 0);
                insert.Parameters.AddWithValue("$format", source.Format);
                insert.Parameters.AddWithValue("$syntax", source.SyntaxHighlight ? 1 : 0);
                insert.ExecuteNonQuery();
            }
            SetLinks(id, WikiLinks.Parse(linkText), tx);
            CopyNoteAttachments(_db, _db, source.Id, id, true, true, tx);
            tx.Commit();
            return id;
        }
    }
}
