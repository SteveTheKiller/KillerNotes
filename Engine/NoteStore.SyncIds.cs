using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    /// <summary>
    /// Permanent IDs for notes, groups and tags, which sync needs because two devices hand out the same
    /// note numbers, and a group or tag is only its name. They live in tables of their own that exist only
    /// after sync was turned on, and an older KillerNotes never reads them.
    ///
    /// What is there when the tables are made gets a calculated ID, so two copies of one notepad agree.
    /// What comes later gets a random one. Triggers in the notepad do that and move the ID along with a new
    /// name, so an older version that writes to the notepad keeps them right too. A row outlives its note,
    /// group or tag: undo finds the ID again, and a deletion can still be named to the other devices.
    /// </summary>
    public static partial class NoteStore
    {
        private const string SyncIdsSql = @"
CREATE TABLE sync_notes(
    uid     TEXT PRIMARY KEY,
    note_id INTEGER NOT NULL,
    created TEXT NOT NULL,   -- a number can be used again after its note is gone; the time tells the two apart
    UNIQUE(note_id, created)
) WITHOUT ROWID;
CREATE TABLE sync_groups(uid TEXT PRIMARY KEY, name TEXT COLLATE NOCASE UNIQUE);
CREATE TABLE sync_tags(uid TEXT PRIMARY KEY, name TEXT COLLATE NOCASE UNIQUE);
-- What changed here since the last sync, also by an older version. what is 'row', 'text' for a note's title, text or
-- format, or 'gone' for a note that somebody deleted for good.
CREATE TABLE sync_dirty(kind TEXT NOT NULL, uid TEXT NOT NULL, what TEXT NOT NULL, PRIMARY KEY(kind, uid, what)) WITHOUT ROWID;
CREATE TRIGGER sync_notes_ai AFTER INSERT ON notes BEGIN
    INSERT OR IGNORE INTO sync_notes(uid, note_id, created) VALUES (lower(hex(randomblob(16))), new.id, new.created);
    INSERT OR IGNORE INTO sync_dirty SELECT 'note', uid, 'text' FROM sync_notes WHERE note_id = new.id AND created = new.created;
END;
CREATE TRIGGER sync_notes_au AFTER UPDATE OF created, notebook, tags, title_color, pinned, deleted, spellcheck, syntax ON notes BEGIN
    UPDATE sync_notes SET created = new.created WHERE note_id = old.id AND created = old.created AND old.created <> new.created;
    INSERT OR IGNORE INTO sync_dirty SELECT 'note', uid, 'row' FROM sync_notes WHERE note_id = new.id AND created IN (old.created, new.created);
END;
CREATE TRIGGER sync_notes_tu AFTER UPDATE OF title, content, format ON notes BEGIN
    INSERT OR IGNORE INTO sync_dirty SELECT 'note', uid, 'text' FROM sync_notes WHERE note_id = new.id AND created IN (old.created, new.created);
END;
CREATE TRIGGER sync_notes_ad AFTER DELETE ON notes BEGIN
    INSERT OR IGNORE INTO sync_dirty SELECT 'note', uid, 'row' FROM sync_notes WHERE note_id = old.id AND created = old.created;
END;";

        // The name a deleted group or tag had is taken from its row when another one is renamed to it.
        private static string SyncNameTriggersSql(string kind) => $@"
CREATE TRIGGER sync_{kind}s_ai AFTER INSERT ON {kind}s BEGIN
    INSERT OR IGNORE INTO sync_{kind}s(uid, name) VALUES (lower(hex(randomblob(16))), new.name);
    INSERT OR IGNORE INTO sync_dirty SELECT '{kind}', uid, 'row' FROM sync_{kind}s WHERE name = new.name;
END;
CREATE TRIGGER sync_{kind}s_au AFTER UPDATE OF name, color ON {kind}s BEGIN
    UPDATE sync_{kind}s SET name = NULL WHERE name = new.name AND name <> old.name;
    UPDATE sync_{kind}s SET name = new.name WHERE name = old.name;
    INSERT OR IGNORE INTO sync_dirty SELECT '{kind}', uid, 'row' FROM sync_{kind}s WHERE name = new.name;
END;
CREATE TRIGGER sync_{kind}s_ad AFTER DELETE ON {kind}s BEGIN
    INSERT OR IGNORE INTO sync_dirty SELECT '{kind}', uid, 'row' FROM sync_{kind}s WHERE name = old.name;
END;";

        private const string AllChangedSql = "INSERT OR IGNORE INTO sync_dirty SELECT 'note', uid, 'text' FROM sync_notes UNION ALL SELECT 'group', uid, 'row' FROM sync_groups UNION ALL SELECT 'tag', uid, 'row' FROM sync_tags";

        internal static bool HasSyncIds => _db != null && TableExists("sync_notes");

        /// <summary>Gives everything in the open notepad its ID. Does nothing when it has them already.</summary>
        internal static void CreateSyncIds()
        {
            if (_db is not { } db || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            if (HasSyncIds) return;
            using var tx = db.BeginTransaction();
            CreateSyncIds(db, tx);
            tx.Commit();
        }

        private static void CreateSyncIds(SqliteConnection db, SqliteTransaction tx)
        {
            Run(SyncIdsSql + SyncNameTriggersSql("group") + SyncNameTriggersSql("tag") + SyncStateSql);
            var notes = new List<(long Id, string Created)>();
            using (var cmd = Command("SELECT id, created FROM notes"))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) notes.Add((r.GetInt64(0), r.GetString(1)));
            foreach (var (id, created) in notes)
                Run("INSERT INTO sync_notes(uid, note_id, created) VALUES ($a, $b, $c)",
                    CalculatedId("note", id.ToString(CultureInfo.InvariantCulture), created), id, created);
            foreach (string table in new[] { "groups", "tags" })
            {
                var names = new List<string>();
                using (var cmd = Command($"SELECT name FROM {table}"))
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) names.Add(r.GetString(0));
                foreach (string name in names)
                    Run($"INSERT INTO sync_{table}(uid, name) VALUES ($a, $b)", CalculatedId(table, SameName(name)), name);
            }
            Run(AllChangedSql);

            SqliteCommand Command(string sql, params object[] values)
            {
                var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("$" + (char)('a' + i), values[i]);
                return cmd;
            }
            void Run(string sql, params object[] values)
            {
                using var cmd = Command(sql, values);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Takes the IDs out again. The notes, groups and tags stay as they are.</summary>
        internal static void RemoveSyncIds()
        {
            if (_db == null || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            // The triggers sit on the notepad's own tables. Left there, they would fail every write.
            var drops = new List<string>();
            using (var find = _db.CreateCommand())
            {
                find.CommandText = "SELECT 'DROP ' || type || ' ' || name FROM sqlite_master WHERE name LIKE 'sync\\_%' ESCAPE '\\' AND type IN ('trigger', 'table') ORDER BY type DESC";
                using var r = find.ExecuteReader();
                while (r.Read()) drops.Add(r.GetString(0));
            }
            using var tx = _db.BeginTransaction();
            using var cmd = _db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = string.Join("; ", drops);
            if (drops.Count > 0) cmd.ExecuteNonQuery();
            tx.Commit();
        }

        internal static string? NoteSyncId(long id) =>
            UidOf("SELECT s.uid FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE n.id = $k", id);
        internal static string? GroupSyncId(string path) =>
            UidOf("SELECT s.uid FROM sync_groups s JOIN groups g ON g.name = s.name WHERE g.name = $k", path);
        internal static string? TagSyncId(string name) =>
            UidOf("SELECT s.uid FROM sync_tags s JOIN tags t ON t.name = s.name WHERE t.name = $k", name);

        private static string? UidOf(string sql, object key)
        {
            if (_db is not { } db || !HasSyncIds) return null;
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$k", key);
            return cmd.ExecuteScalar() as string;
        }

        // Every device has to get the same result, so this may never change.
        private static string CalculatedId(params string[] parts)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("KillerNotes sync\n" + string.Join("\n", parts)));
            return BitConverter.ToString(hash, 0, 16).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>A name as SQLite's NOCASE compares it: only A to Z have no case.</summary>
        private static string SameName(string name)
        {
            var same = new StringBuilder(name.Length);
            foreach (char c in name) same.Append(c is >= 'A' and <= 'Z' ? (char)(c + 32) : c);
            return same.ToString();
        }
    }
}
