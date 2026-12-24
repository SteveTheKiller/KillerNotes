using System;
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
    }
}
