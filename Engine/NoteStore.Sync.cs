using KillerFamily.Sync;
using KillerNotes.Documents;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>The groups the app has chosen for templates and daily notes. They are in its settings, by path.</summary>
    internal sealed record GroupRoles(string? Templates, string? Daily);

    /// <summary>What one transaction of sync did to the notepad.</summary>
    /// <param name="Notes">The notes another device changed here, brought here or deleted. An open one has to be loaded again.</param>
    /// <param name="Lists">Whether groups or tags changed.</param>
    /// <param name="Roles">What the app has to keep as its groups for templates and daily notes. It confirms with
    /// <see cref="NoteStore.SyncRolesApplied"/>. Null when it said nothing of its own, or wasn't asked.</param>
    /// <param name="Behind">Notes that stay on this device, for the status to name: they have drawings or recordings from before
    /// 1.6.0, and their text can't be read to put them in. Null when nobody looked.</param>
    internal sealed record SyncResult(IReadOnlyCollection<long> Notes, bool Lists, GroupRoles? Roles, IReadOnlyCollection<long>? Behind);

    /// <summary>
    /// The open notepad's side of sync. The core (Sync\) knows what an item is, how two states of it become one, and what each
    /// place still misses. Here a note, a group and a tag are made into items, and what the core says is written back.
    ///
    /// The core's book is kept beside the notes (<see cref="SyncedNotepad"/>), and after each pass the notes, groups and tags are
    /// exactly what its states say. So the next pass finds what somebody changed here by comparing the two.
    /// </summary>
    public static partial class NoteStore
    {
        // A file is looked after while the book still owes it to somebody (SyncBook.Keeps), or while a note's state names it that
        // nobody has got yet. The book only starts to owe it when the state is sent.
        private static string LookedAfterSql(string hash) => "(EXISTS (SELECT 1 FROM sync_book WHERE name = '" + SyncBook.Owed + "' || " + hash + ") OR EXISTS (SELECT 1 FROM sync_named n " +
            "JOIN sync_items i ON i.kind = 'note' AND i.uid = n.uid WHERE n.hash = " + hash + " AND i.unsent = 1))";

        // The triggers keep what is looked after when a note's text is replaced or the note goes. An older version runs them too, so
        // they use nothing that SQLite doesn't have itself. They can't look into a note, so its whole old text waits for the next pass.
        private static readonly string SyncStateSql = @"
-- What the core knows of each item. missing is the ways that don't have all of it. dropped is a note this device's trash let
-- go of, which the others may still have. unsent is a state that no way has got.
CREATE TABLE sync_items(
    kind    TEXT NOT NULL,
    uid     TEXT NOT NULL,
    missing INTEGER NOT NULL,
    dropped INTEGER NOT NULL DEFAULT 0,
    unsent  INTEGER NOT NULL DEFAULT 0,
    state   BLOB,
    held    BLOB,
    PRIMARY KEY(kind, uid)
);
CREATE INDEX sync_items_held ON sync_items(kind, uid) WHERE held IS NOT NULL;
CREATE TABLE sync_book(name TEXT PRIMARY KEY, value BLOB NOT NULL) WITHOUT ROWID;   -- the core's own small things
-- The files a note's stored text has or wants. kind is 0 for a picture, 1 and 2 for what a marker names.
CREATE TABLE sync_needs(uid TEXT NOT NULL, hash TEXT NOT NULL, kind INTEGER NOT NULL, missing INTEGER NOT NULL, PRIMARY KEY(uid, hash, kind)) WITHOUT ROWID;
CREATE INDEX sync_needs_hash ON sync_needs(hash);
-- The files a note's item names. text is 1 for a text that is too long for the item.
CREATE TABLE sync_named(uid TEXT NOT NULL, hash TEXT NOT NULL, text INTEGER NOT NULL, PRIMARY KEY(uid, hash)) WITHOUT ROWID;
CREATE INDEX sync_named_hash ON sync_named(hash);
-- Files that wait for their place, long texts, and what is only here for others. The last ones have no since.
CREATE TABLE sync_files(hash TEXT PRIMARY KEY, since TEXT NOT NULL, bytes BLOB NOT NULL);
CREATE TABLE sync_old(uid TEXT PRIMARY KEY, content BLOB NOT NULL);   -- a note's text from the last pass, for the pictures in it
CREATE TABLE sync_meta(key TEXT PRIMARY KEY, value TEXT NOT NULL) WITHOUT ROWID;"
            + OldTextTriggerSql("bu", "UPDATE OF content") + OldTextTriggerSql("bd", "DELETE") + @"
CREATE TRIGGER sync_attachments_bd BEFORE DELETE ON attachments WHEN " + LookedAfterSql("old.hash") + @" BEGIN
    INSERT OR IGNORE INTO sync_files(hash, since, bytes) VALUES (old.hash, '', old.payload);
END;";

        private static string OldTextTriggerSql(string name, string when) => $@"
CREATE TRIGGER sync_old_{name} BEFORE {when} ON notes WHEN old.content IS NOT NULL BEGIN
    INSERT OR IGNORE INTO sync_old(uid, content) SELECT s.uid, old.content FROM sync_notes s WHERE s.note_id = old.id AND s.created = old.created
        AND EXISTS (SELECT 1 FROM sync_needs d WHERE d.uid = s.uid AND d.kind = 0 AND d.missing = 0 AND {LookedAfterSql("d.hash")});
END;";

        /// <summary>The app has put these into its settings. Until it says so, its old choice doesn't count as a new one.</summary>
        internal static void SyncRolesApplied(GroupRoles roles)
        {
            if (_db is not { } db || IsReadOnly || !HasSyncIds) return;
            foreach (var (name, path) in new[] { (SyncedNotepad.Templates, roles.Templates), (SyncedNotepad.Daily, roles.Daily) })
            {
                using var cmd = SyncCommand(db, "INSERT OR REPLACE INTO sync_meta(key, value) VALUES ($a, $b)", name, path == null ? "" : GroupSyncId(path) ?? "");
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>The SHA-256 of every file that is needed here and has not arrived.</summary>
        internal static List<string> SyncMissing()
        {
            var found = new List<string>();
            if (_db is not { } db || !HasSyncIds) return found;
            using var cmd = SyncCommand(db, "SELECT hash FROM (SELECT hash FROM sync_needs WHERE missing = 1 UNION SELECT hash FROM sync_named WHERE text = 1) WHERE hash NOT IN (SELECT hash FROM sync_files) ORDER BY hash");
            using var r = cmd.ExecuteReader();
            while (r.Read()) found.Add(r.GetString(0));
            return found;
        }

        /// <summary>A file that an item names, or null when it isn't here. A gray picture is never given out for the real one.</summary>
        internal static byte[]? SyncFileOf(string hash)
        {
            if (_db is not { } db || !HasSyncIds) return null;
            if (_nextPictures.TryGetValue(hash, out byte[]? next))
            {
                _nextPictures.Remove(hash);
                return next;
            }
            using (var cmd = SyncCommand(db, "SELECT bytes FROM sync_files WHERE hash = $a", hash))
                if (cmd.ExecuteScalar() is byte[] waiting) return waiting;
            if (GetAttachment(hash) is { } attachment) return attachment.Payload;
            return PictureOf(db, hash);
        }

        /// <summary>Whether the picture in a note stands for one, or for a drawing, that has not arrived yet. Nobody may draw on
        /// it: the drawing would take the place of the real one on every device.</summary>
        internal static bool IsOnTheWay(object? toolTip, byte[]? file) =>
            file != null && MissingPicture.Read(file) != null
            || Attachments.TryParseMarker(toolTip, out _, out string hash) && HasSyncIds && GetAttachment(hash) == null && SyncMissing().Contains(hash);

        // The pictures are inside the notes, so one is found through a note that has it, or had it when the last pass ended.
        private static byte[]? PictureOf(SqliteConnection db, string hash)
        {
            return In("notes", "sync_notes s ON s.uid = d.uid JOIN notes t ON t.id = s.note_id AND t.created = s.created") ?? In("sync_old", "sync_old t ON t.uid = d.uid");

            byte[]? In(string table, string join)
            {
                var rows = new List<long>();
                using (var cmd = SyncCommand(db, $"SELECT t.rowid FROM sync_needs d JOIN {join} WHERE d.hash = $a AND d.kind = 0 AND d.missing = 0", hash))
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) rows.Add(r.GetInt64(0));
                foreach (long row in rows)
                {
                    using var cmd = SyncCommand(db, $"SELECT content FROM {table} WHERE rowid = $a", row);
                    if (cmd.ExecuteScalar() is not byte[] content) continue;
                    var files = NoteParts.TakeOut(content).Files;
                    if (files.FirstOrDefault(f => f.Payload == null && f.Hash == hash)?.Bytes is not { } found) continue;
                    KeepNext(db, files, hash);
                    return found;
                }
                return null;
            }
        }

        // Sync sends the pictures of all notes one at a time and in the order of their hashes, and to find one its whole note is read.
        // So the ones that still have to go are kept, each until it's asked for once, and of too many the last ones go. A hash belongs
        // to one content only, so an edit in between can't make them wrong. Never on disk, and gone when the notepad closes or locks.
        private const long MostNextPictures = 64L * 1024 * 1024;
        private static readonly SortedDictionary<string, byte[]> _nextPictures = new(StringComparer.Ordinal);

        private static void KeepNext(SqliteConnection db, IReadOnlyList<NoteFile> files, string after)
        {
            foreach (var file in files)
            {
                if (file.Payload != null || file.Bytes is not { } bytes || string.CompareOrdinal(file.Hash, after) <= 0) continue;
                using var cmd = SyncCommand(db, "SELECT 1 FROM sync_book WHERE name = $a", SyncBook.Owed + file.Hash);
                if (cmd.ExecuteScalar() != null) _nextPictures[file.Hash] = bytes;
            }
            for (long size = _nextPictures.Values.Sum(b => (long)b.Length); size > MostNextPictures;)
            {
                var last = _nextPictures.Last();
                size -= last.Value.Length;
                _nextPictures.Remove(last.Key);
            }
        }

        private static void MarkDeletedByHand(long id, SqliteTransaction? tx)
        {
            if (_db is not { } db || !HasSyncIds) return;
            using var cmd = SyncCommand(db, "INSERT OR IGNORE INTO sync_dirty SELECT 'note', s.uid, 'gone' FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE n.id = $a", id);
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }

        /// <summary>Writes the open notepad anew, without anything that was deleted from it.</summary>
        internal static void Rebuild()
        {
            if (_db is not { } db || IsReadOnly) return;
            using var cmd = SyncCommand(db, "VACUUM");
            cmd.ExecuteNonQuery();
        }

        // The connection gives a command the transaction that is open.
        private static SqliteCommand SyncCommand(SqliteConnection db, string sql, params object[] values)
        {
            var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("$" + (char)('a' + i), values[i]);
            return cmd;
        }
    }
}
