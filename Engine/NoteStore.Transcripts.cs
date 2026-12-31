using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>What the recordings say. In a table of its own, because a payload's row is written whole again
    /// by versions that don't know about it. Not synced yet.</summary>
    public static partial class NoteStore
    {
        // Also in a .knote.
        private const string TranscriptsSql = @"
CREATE TABLE IF NOT EXISTS transcripts(
    hash TEXT PRIMARY KEY,      -- the recording's, as in attachments
    text TEXT NOT NULL
) WITHOUT ROWID;";

        // Someone else's file can hold anything. This is more than a whole day of talking.
        private const int LongestTranscript = 1_000_000;

        /// <summary>Keeps what a recording says, in place of what was known before. A recording that no note names
        /// yet only remembers it, and it is stored when a note is saved with that recording.</summary>
        internal static void KeepTranscript(Attachment recording, string text)
        {
            text = text.Trim();
            if (recording.Kind != AttachmentKind.Recording || text.Length == 0) return;
            // One that was stopped never takes the place of one that goes further. It can be shorter, when it was put right.
            if (LongSpeech.Reached(text) < LongSpeech.Reached(recording.Transcript)) return;
            recording.Transcript = text;
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT OR REPLACE INTO transcripts(hash, text) SELECT $h, $t WHERE EXISTS (SELECT 1 FROM attachment_refs WHERE hash = $h)";
            cmd.Parameters.AddWithValue("$h", recording.Hash);
            cmd.Parameters.AddWithValue("$t", text);
            cmd.ExecuteNonQuery();
        }

        // IGNORE: the editor may still hold what was there before a correction.
        private static void PutTranscript(SqliteConnection db, string hash, string? text, SqliteTransaction? tx)
        {
            if (text is not { Length: > 0 and <= LongestTranscript }) return;
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR IGNORE INTO transcripts(hash, text) VALUES ($h, $t)";
            cmd.Parameters.AddWithValue("$h", hash);
            cmd.Parameters.AddWithValue("$t", text);
            cmd.ExecuteNonQuery();
        }

        // A notepad or a .knote of an older version has no such table when it is only read.
        private static string? TranscriptIn(SqliteConnection db, string hash)
        {
            if (!HasTable(db, "transcripts")) return null;
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT text FROM transcripts WHERE hash = $h";
            cmd.Parameters.AddWithValue("$h", hash);
            return cmd.ExecuteScalar() as string;
        }
    }
}
