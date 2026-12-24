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
CREATE TRIGGER sync_notes_ai AFTER INSERT ON notes BEGIN
    INSERT OR IGNORE INTO sync_notes(uid, note_id, created) VALUES (lower(hex(randomblob(16))), new.id, new.created);
END;
CREATE TRIGGER sync_notes_au AFTER UPDATE OF created ON notes WHEN old.created <> new.created BEGIN
    UPDATE sync_notes SET created = new.created WHERE note_id = old.id AND created = old.created;
END;";

        // The name a deleted group or tag had is taken from its row when another one is renamed to it.
        private static string SyncNameTriggersSql(string table) => $@"
CREATE TRIGGER sync_{table}_ai AFTER INSERT ON {table} BEGIN
    INSERT OR IGNORE INTO sync_{table}(uid, name) VALUES (lower(hex(randomblob(16))), new.name);
END;
CREATE TRIGGER sync_{table}_au AFTER UPDATE OF name ON {table} WHEN old.name IS NOT new.name BEGIN
    UPDATE sync_{table} SET name = NULL WHERE name = new.name AND name <> old.name;
    UPDATE sync_{table} SET name = new.name WHERE name = old.name;
END;";

        internal static bool HasSyncIds => _db != null && TableExists("sync_notes");

        /// <summary>Gives everything in the open notepad its ID. Does nothing when it has them already.</summary>
        internal static void CreateSyncIds()
        {
            if (_db is not { } db || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            if (HasSyncIds) return;
            using var tx = db.BeginTransaction();
            Run(SyncIdsSql + SyncNameTriggersSql("groups") + SyncNameTriggersSql("tags"));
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
            tx.Commit();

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
            using var tx = _db.BeginTransaction();
            using var cmd = _db.CreateCommand();
            cmd.Transaction = tx;
            // The triggers sit on the notepad's own tables. Left there, they would fail every write.
            cmd.CommandText = "DROP TRIGGER IF EXISTS sync_notes_ai; DROP TRIGGER IF EXISTS sync_notes_au; " +
                "DROP TRIGGER IF EXISTS sync_groups_ai; DROP TRIGGER IF EXISTS sync_groups_au; " +
                "DROP TRIGGER IF EXISTS sync_tags_ai; DROP TRIGGER IF EXISTS sync_tags_au; " +
                "DROP TABLE IF EXISTS sync_notes; DROP TABLE IF EXISTS sync_groups; DROP TABLE IF EXISTS sync_tags";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        internal static string? NoteSyncId(long id) =>
            SyncId("SELECT s.uid FROM sync_notes s JOIN notes n ON n.id = s.note_id AND n.created = s.created WHERE n.id = $k", id);
        internal static string? GroupSyncId(string path) =>
            SyncId("SELECT s.uid FROM sync_groups s JOIN groups g ON g.name = s.name WHERE g.name = $k", path);
        internal static string? TagSyncId(string name) =>
            SyncId("SELECT s.uid FROM sync_tags s JOIN tags t ON t.name = s.name WHERE t.name = $k", name);

        private static string? SyncId(string sql, object key)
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
