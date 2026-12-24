using System;
using KillerNotes.Models;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>The stored note is not the one that was opened: a change arrived from another device. Nothing was
    /// written, so both texts are still there, one in the notepad and one with whoever saved.</summary>
    internal sealed class NoteChangedException() : InvalidOperationException("The note was changed on another device while it was open here.");

    public static partial class NoteStore
    {
        /// <summary>Stands for a note as an editor got it: title, format and text. A save that names it only goes
        /// through while the note is still that one. Null in a notepad without sync, where nothing else changes an
        /// open note and saves are not checked.</summary>
        internal static string? StampOf(string title, int format, byte[]? content) =>
            HasSyncIds ? Attachments.HashOf(content ?? []) + format.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + title : null;

        /// <summary>The stamp of a note as it's stored now. Null if there is no such note, or no sync.</summary>
        internal static string? StampNow(long id) =>
            HasSyncIds && GetNote<NoteRecord>(id) is { } note ? StampOf(note.Title, note.Format, LoadContent(id)) : null;

        private static void RefuseIfChanged(long id, string? basedOn, SqliteTransaction tx)
        {
            if (basedOn == null || tx.Connection is not { } db) return;
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT title, format, content FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            using var r = cmd.ExecuteReader();
            // A note that is gone is for the save itself to report.
            if (r.Read() && StampOf(r.GetString(0), (int)r.GetInt64(1), r.GetValue(2) as byte[]) != basedOn) throw new NoteChangedException();
        }

        /// <summary>What to do after a <see cref="NoteChangedException"/>: the stored note stays, and what the editor holds becomes
        /// a note of its own with the same group, tags and color. All of it or nothing is written, because a save that fails is
        /// tried again and again. Returns the new note, and the stamp for its next save.</summary>
        internal static (long Id, string? Stamp) SaveBeside(long other, string title, int format, byte[] content, string plain,
            IEnumerable<string> links, IEnumerable<Attachment> attachments)
        {
            if (_db == null || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            using var tx = _db.BeginTransaction();
            long id = AllocateNoteId(tx);
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO notes(id, title, created, modified, content, plain, sort_order, format, notebook, tags, title_color, spellcheck, syntax) " +
                                  "SELECT $id, $t, $now, $now, $c, $p, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes), $f, notebook, tags, title_color, spellcheck, syntax FROM notes WHERE id = $o";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.Parameters.AddWithValue("$t", title);
                cmd.Parameters.AddWithValue("$now", Ts(DateTime.Now));
                cmd.Parameters.AddWithValue("$c", content);
                cmd.Parameters.AddWithValue("$p", plain);
                cmd.Parameters.AddWithValue("$f", format);
                cmd.Parameters.AddWithValue("$o", other);
                if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("The note no longer exists. Its changes could not be saved.");
            }
            PutAttachments(attachments, tx);
            SetLinks(id, links, tx);
            SweepAttachments(tx);
            tx.Commit();
            return (id, StampOf(title, format, content));
        }
    }
}
