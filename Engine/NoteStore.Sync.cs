using System.Globalization;
using KillerFamily.Sync;
using KillerNotes.Documents;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>The groups the app has chosen for templates and daily notes. They are in its settings, by path.</summary>
    internal sealed record GroupRoles(string? Templates, string? Daily);

    /// <summary>What came from other devices, and what the app knows.</summary>
    internal sealed class SyncArrivals
    {
        internal IReadOnlyCollection<SyncItem> Items { get; init; } = [];
        internal IReadOnlyCollection<byte[]> Files { get; init; } = [];
        /// <summary>Notes with something typed that is not saved yet. Their changes wait.</summary>
        internal IReadOnlyCollection<long> Busy { get; init; } = [];
        /// <summary>Null from an app that has no such groups, which then says nothing about them.</summary>
        internal GroupRoles? Roles { get; init; }
    }

    /// <param name="Notes">The notes another device changed here, brought here or deleted. An open one has to be loaded again.</param>
    /// <param name="Lists">Whether groups or tags changed.</param>
    /// <param name="Roles">What the app has to keep as its groups for templates and daily notes, or null when it said nothing.
    /// It confirms with <see cref="NoteStore.SyncRolesApplied"/>.</param>
    /// <param name="Behind">Notes that stay on this device, for the status to name: they have drawings or recordings from before
    /// 1.6.0, and their text can't be read to put them in.</param>
    internal sealed record SyncResult(IReadOnlyCollection<long> Notes, bool Lists, GroupRoles? Roles, IReadOnlyCollection<long> Behind);

    /// <summary>
    /// The open notepad's side of sync. The core (Sync\) knows what an item is and how two states of it become one. Here
    /// a note, a group and a tag are made into items, and the result is written back into the notepad.
    ///
    /// Each item's state is stored beside the notes, and after each pass the notes, groups and tags are exactly what the states
    /// say. So the next pass finds what somebody changed here by comparing the two.
    /// </summary>
    public static partial class NoteStore
    {
        // sync_items: waiting is what arrived and cannot be taken yet. dropped is a note this device's trash let go of, which the
        // others may still have. send is a state that the others don't have yet.
        // sync_needs: the files a note needs. kind is 0 for a picture, 1 and 2 for what a marker names, 3 for a text too long for the item.
        // sync_files: files that wait for their place, and the long texts.
        private const string SyncStateSql = @"
CREATE TABLE sync_items(
    kind    TEXT NOT NULL,
    uid     TEXT NOT NULL,
    state   BLOB,
    waiting BLOB,
    dropped INTEGER NOT NULL DEFAULT 0,
    send    INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY(kind, uid)
);
CREATE TABLE sync_needs(uid TEXT NOT NULL, hash TEXT NOT NULL, kind INTEGER NOT NULL, missing INTEGER NOT NULL, PRIMARY KEY(uid, hash, kind)) WITHOUT ROWID;
CREATE INDEX sync_needs_hash ON sync_needs(hash);
CREATE TABLE sync_files(hash TEXT PRIMARY KEY, since TEXT NOT NULL, bytes BLOB NOT NULL);
CREATE TABLE sync_meta(key TEXT PRIMARY KEY, value TEXT NOT NULL) WITHOUT ROWID;";

        /// <summary>One pass: what changed here becomes part of the items' states, what arrived is merged into them, and the
        /// notepad gets the result. All of it or nothing is written.</summary>
        internal static SyncResult Sync(SyncId device, SyncArrivals arrived)
        {
            if (_db is not { } db || IsReadOnly || !HasSyncIds) throw new InvalidOperationException("The database does not sync.");
            using var tx = db.BeginTransaction();
            var result = new SyncPass(db, tx, device, arrived).Run();
            tx.Commit();
            return result;
        }

        /// <summary>The items whose state the others don't have yet. The files an item names (SyncFileOf) go out before it does: once
        /// the text here is another one, they can be gone, and a copy made elsewhere would stay gray.</summary>
        internal static List<SyncItem> SyncOutbox()
        {
            var found = new List<SyncItem>();
            if (_db is not { } db || !HasSyncIds) return found;
            using var cmd = SyncCommand(db, "SELECT state FROM sync_items WHERE send = 1 AND state IS NOT NULL ORDER BY kind, uid");
            using var r = cmd.ExecuteReader();
            while (r.Read()) found.Add(SyncItem.Read((byte[])r.GetValue(0)));
            return found;
        }

        /// <summary>The others have this state now. One that changed since stays in the outbox.</summary>
        internal static void SyncSent(SyncItem item)
        {
            if (_db is not { } db || IsReadOnly) return;
            using var cmd = SyncCommand(db, "UPDATE sync_items SET send = 0 WHERE kind = $a AND uid = $b AND state = $c", item.Kind, item.Id.ToString(), item.ToBytes());
            cmd.ExecuteNonQuery();
        }

        /// <summary>The app has put these into its settings. Until it says so, its old choice doesn't count as a new one.</summary>
        internal static void SyncRolesApplied(GroupRoles roles)
        {
            if (_db is not { } db || IsReadOnly || !HasSyncIds) return;
            foreach (var (name, path) in new[] { (SyncPass.Templates, roles.Templates), (SyncPass.Daily, roles.Daily) })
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
            using var cmd = SyncCommand(db, "SELECT DISTINCT hash FROM sync_needs WHERE missing = 1 AND hash NOT IN (SELECT hash FROM sync_files) ORDER BY hash");
            using var r = cmd.ExecuteReader();
            while (r.Read()) found.Add(r.GetString(0));
            return found;
        }

        /// <summary>A file that an item names, or null when it isn't here. A gray picture is never given out for the real one.</summary>
        internal static byte[]? SyncFileOf(string hash)
        {
            if (_db is not { } db || !HasSyncIds) return null;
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

        // The pictures are inside the notes, so one is found through a note that has it.
        private static byte[]? PictureOf(SqliteConnection db, string hash)
        {
            var contents = new List<byte[]>();
            using (var cmd = SyncCommand(db, "SELECT n.content FROM sync_needs d JOIN sync_notes s ON s.uid = d.uid JOIN notes n ON n.id = s.note_id AND n.created = s.created " +
                                             "WHERE d.hash = $a AND d.kind = 0 AND d.missing = 0 AND n.content IS NOT NULL LIMIT 3", hash))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) contents.Add((byte[])r.GetValue(0));
            return contents.SelectMany(c => NoteParts.TakeOut(c).Files).FirstOrDefault(f => f.Payload == null && f.Hash == hash && f.Bytes != null)?.Bytes;
        }

        private static void MarkDeletedByHand(long id, SqliteTransaction? tx)
        {
            if (_db is not { } db || !HasSyncIds) return;
            using var cmd = SyncCommand(db, "INSERT OR IGNORE INTO sync_dirty SELECT 'note', s.uid, 'gone' FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE n.id = $a", id);
            cmd.Transaction = tx;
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
