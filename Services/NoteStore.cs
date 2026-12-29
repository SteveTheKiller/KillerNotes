using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using KillerNotes.Models;

namespace KillerNotes.Services
{
    // SQLite-backed note storage.
    //
    //   - One database file: %APPDATA%\KillerNotes\notes.db
    //   - Search is a case-insensitive substring scan over title, plain text, and tags
    //     (List), so a mid-token query like "02" still finds "A/002/45" (#12). An FTS5
    //     index (title, plain, tags) is still kept in sync by triggers for future use.
    //   - Content is a BLOB: the editor's FlowDocument saved as a XamlPackage
    //     (a zip stream that carries pasted images and tables inside the note).
    //   - Optional password: SQLCipher (AES-256) encrypts the whole file at rest.
    //     With no password set the file is plain SQLite. Setting/removing a password
    //     rewrites the database through sqlcipher_export.
    public static partial class NoteStore
    {
        private static SqliteConnection? _db;
        private static long _lastIssuedNoteId;
        private static string? _password;   // key of the currently open db (null = plaintext)

        /// <summary>The stock data folder; DbDir prefers the "DataFolder" setting (#6).</summary>
        public static string DefaultDbDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KillerNotes");

        /// <summary>Test seam: overrides DbDir entirely (DemoDbFile's folder counterpart).
        /// In-memory only - never persisted, never set by the app itself.</summary>
        public static string? DbDirOverride;

        /// <summary>The rule DbDir applies, split out as a pure function so it can be tested
        /// without writing to the real settings store: a non-blank setting wins, anything else
        /// falls back to the stock folder (#6).</summary>
        public static string ResolveDbDir(string? setting) =>
            string.IsNullOrWhiteSpace(setting) ? DefaultDbDir : setting!;

        /// <summary>Folder holding the .db files: the "DataFolder" setting when one was
        /// chosen (Manage databases > Change data folder, #6), else %APPDATA%\KillerNotes.</summary>
        public static string DbDir => DbDirOverride ?? ResolveDbDir(EngineHost.GetSetting("DataFolder"));

        /// <summary>Set by --demo (App.OnStartup): overrides the active db with a scratch
        /// demo file so screenshot sessions never touch real notes. In-memory only - the
        /// "ActiveDatabase" setting is not written, so the next normal launch is untouched.</summary>
        public static string? DemoDbFile;

        /// <summary>File name of the active database inside DbDir ("ActiveDatabase" setting;
        /// defaults to notes.db). The Manage databases dialog switches and renames these.</summary>
        public static string ActiveDbFile =>
            DemoDbFile ??
            (EngineHost.GetSetting("ActiveDatabase") is string s && !string.IsNullOrWhiteSpace(s) ? s : "notes.db");

        public static string DbPath => Path.Combine(DbDir, ActiveDbFile);

        /// <summary>How file names compare: Notes.db and notes.db are one file on Windows and two elsewhere.</summary>
        internal static StringComparison FileCase => OnWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        internal static bool IsActiveFile(string? name) => string.Equals(name, ActiveDbFile, FileCase);

        public static bool IsOpen => _db != null;
        internal static object? OpenSession => _db;
        public static bool HasPassword => _password != null;

        /// <summary>The open database's own id, stored inside the file, so it follows a rename or a
        /// move and a different file under the same name never shares it. A password change gives
        /// the file a new one, so two files with one id always open with the same key. Null while
        /// closed, and for a read-only file from before ids existed.</summary>
        public static string? DatabaseId { get; private set; }

        /// <summary>A password change gave the open file a new id: the old one, then the new one.
        /// Work held for that file follows it.</summary>
        public static event Action<string, string>? Rekeyed;

        /// <summary>True when the database was opened read-only because another host's lock
        /// file owns it (network shares only). Write methods no-op while this is set, and the
        /// UI disables editing.</summary>
        public static bool IsReadOnly { get; private set; }

        /// <summary>Machine name from the foreign lock that forced read-only, for the UI.</summary>
        public static string? ReadOnlyOwner { get; private set; }

        // ---- Network share safeguard ----
        // Two SQLite writers on one file over SMB is how databases corrupt, and the
        // single-instance mutex only covers THIS machine. On a network data folder a lock
        // file beside the database claims the single writer: the owner keeps it open until it
        // closes the database, and anyone else meanwhile opens read-only. The file means
        // nothing while nobody has it open, so a crashed host leaves no lock.

        private static string LockPath => DbPath + ".lock";
        private static FileStream? _lockStream;

        private static readonly bool OnWindows = System.Runtime.InteropServices.RuntimeInformation
            .IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows);

        /// <summary>True for UNC paths and paths on drives the system reports as network.</summary>
        public static bool IsNetworkPath(string path)
        {
            try
            {
                if (path.StartsWith(@"\\", StringComparison.Ordinal)) return true;
                // Elsewhere a share is mounted on a folder and every path has the root "/", so the
                // folder itself has to be asked. It exists by now: Open creates it first.
                if (!OnWindows) return new DriveInfo(Path.GetFullPath(path)).DriveType == DriveType.Network;
                string? root = Path.GetPathRoot(Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root) || root!.StartsWith(@"\\", StringComparison.Ordinal))
                    return !string.IsNullOrEmpty(root);
                return new DriveInfo(root).DriveType == DriveType.Network;
            }
            catch { return false; }
        }

        private static string ReadLockOwner(string path)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(file);
                string host = (reader.ReadLine() ?? "").Trim();
                return host.Length > 0 ? host : "another instance";
            }
            catch { return "another instance"; }
        }

        internal static FileStream? TryAcquireLock(string path)
        {
            FileStream? stream = null;
            try
            {
                // The open handle reserves the single writer across hosts. A crash releases it.
                // Windows still lets the others read whose it is. Elsewhere .NET has only two locks,
                // and anything but None is the shared one, which would let a second writer in; the
                // price there is that the read-only notice cannot name the owner.
                stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, OnWindows ? FileShare.Read | FileShare.Delete : FileShare.None);
                stream.SetLength(0);
                byte[] owner = System.Text.Encoding.UTF8.GetBytes(Environment.MachineName + "\n" +
                    Environment.UserName + "\n" + DateTime.UtcNow.ToString("o"));
                stream.Write(owner, 0, owner.Length);
                stream.Flush(true);
                File.SetAttributes(path, FileAttributes.Hidden);
                ShareLock(path);
                return stream;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is NotSupportedException || ex is ArgumentException ||
                                       ex is System.Security.SecurityException)
            {
                // No reservation, so the database opens read-only instead of failing to open.
                stream?.Dispose();
                return null;
            }
        }

        // Off Windows the lock file stays in the folder, so everyone who gets into the folder has to be able to
        // open it. Only its owner can change that, and a share may know no such rights.
        private static void ShareLock(string path)
        {
#if NET
            if (OperatingSystem.IsWindows()) return;
            try
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite
                    | UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
#endif
        }

        private static void ReleaseLock()
        {
            if (_lockStream == null) return;
            ReleaseLock(_lockStream);
            _lockStream = null;
        }

        internal static void ReleaseLock(FileStream stream)
        {
            // Windows lets nobody else open the file until it is gone. Elsewhere another computer may have it open
            // already and have the lock a moment after this. A third one would make a new file and write as well,
            // so there the file stays.
            if (OnWindows) DeleteLock(stream.Name);
            stream.Dispose();
        }

        /// <summary>Takes away the lock file of a database that was deleted, renamed or moved, unless somebody has it.</summary>
        internal static void DropLock(string database)
        {
            string path = database + ".lock";
            if (!File.Exists(path)) return;
            using var held = TryAcquireLock(path);
            if (held != null) DeleteLock(path);
        }

        private static void DeleteLock(string path)
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* a leftover file can be claimed by the next one */ }
        }

        // ---- Open / close ----

        /// <summary>True when the active db file exists and cannot be read without a key.</summary>
        public static bool IsEncrypted() => IsEncryptedFile(DbPath);

        /// <summary>Probe any db file (Manage databases uses this for its [encrypted] flags).</summary>
        public static bool IsEncryptedFile(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                var csb = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly };
                using var probe = new SqliteConnection(csb.ConnectionString);
                probe.Open();
                using var cmd = probe.CreateCommand();
                cmd.CommandText = "SELECT count(*) FROM sqlite_master";
                cmd.ExecuteScalar();
                return false;
            }
            // SQLITE_NOTADB (26) is what a keyed file looks like without its key. A locked or corrupt
            // plain file is some other code, and asking for a password could never open it.
            catch (SqliteException ex) when (ex.SqliteErrorCode == 26) { return true; }
            catch (SqliteException) { return false; }
            finally { SqliteConnection.ClearAllPools(); }
        }

        /// <summary>Closes and renames the active db aside (notes-locked-date.db), for the
        /// unlock screen's "New database" escape hatch. Returns the archived path.</summary>
        public static string ArchiveDatabase()
        {
            string src = DbPath;
            Close();
            string dest = Path.Combine(DbDir,
                $"{Path.GetFileNameWithoutExtension(ActiveDbFile)}-locked-{DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)}.db");
            SyncBackup.MoveDatabase(src, dest);
            DropLock(src);
            return dest;
        }

        /// <summary>Opens (creating if needed) the database. Throws SqliteException on a wrong password.
        /// On a network data folder whose lock file another host owns, opens READ-ONLY instead of
        /// competing for SQLite's single writer - IsReadOnly and ReadOnlyOwner report it.</summary>
        public static void Open(string? password = null)
        {
            Close();
            Directory.CreateDirectory(DbDir);

            bool network = IsNetworkPath(DbDir);
            if (network)
            {
                _lockStream = TryAcquireLock(LockPath);
                if (_lockStream == null && !File.Exists(DbPath)) throw new IOException("Network database lock unavailable");
            }
            bool readOnly = network && _lockStream == null;
            string? owner = readOnly ? ReadLockOwner(LockPath) : null;

            var csb = new SqliteConnectionStringBuilder { DataSource = DbPath };
            if (readOnly) csb.Mode = SqliteOpenMode.ReadOnly;
            if (!string.IsNullOrEmpty(password)) csb.Password = password;
            // Build into a local and prove it before publishing to _db: assigning first
            // would leave IsOpen true after a wrong key, and the unlock flow keys off
            // IsOpen to decide whether to prompt (same fix as Killendar's store).
            var db = new SqliteConnection(csb.ConnectionString);
            try
            {
                db.Open();
                using var check = db.CreateCommand();
                check.CommandText = "SELECT count(*) FROM sqlite_master";   // forces the key check right here
                check.ExecuteScalar();
            }
            catch
            {
                db.Dispose();
                ReleaseLock();
                SqliteConnection.ClearAllPools();
                throw;
            }
            // The reference triggers call this to read payload markers out of a stored note.
            // A body that cannot be read references nothing rather than failing the write.
            db.CreateFunction("kn_markers", (byte[]? content) =>
            {
                try { return Attachments.MarkersJson(content); }
                catch { return "[]"; }
            }, isDeterministic: true);
            // Unicode-aware comparison for search and link resolution (Services/TextFold.cs).
            db.CreateFunction("kn_fold", (string? text) => TextFold.Fold(text), isDeterministic: true);
            db.CreateCollation("KNFOLD", (a, b) => string.CompareOrdinal(TextFold.Fold(a), TextFold.Fold(b)));
            _db = db;
            _password = string.IsNullOrEmpty(password) ? null : password;
            IsReadOnly = readOnly;
            ReadOnlyOwner = readOnly ? owner : null;
            if (!readOnly)
            {
                try
                {
                    EnsureSchema();
                    _lastIssuedNoteId = ReadMaximumNoteId();
                    PurgeTrash(TrashRetention.Days);
                    // A repair, never a reason the library cannot open.
                    try { IndexUnlinkedNotes(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                    try { AdoptOrphanGroups(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                    Exec("CREATE TABLE IF NOT EXISTS kn_meta(key TEXT PRIMARY KEY, value TEXT NOT NULL)");
                    Exec($"INSERT OR IGNORE INTO kn_meta(key, value) VALUES ('{DatabaseIdKey}', '{Guid.NewGuid():N}')");
                }
                catch { Close(); throw; }
            }
            try { DatabaseId = ReadDatabaseId(); }
            catch { Close(); throw; }
        }

        private const string DatabaseIdKey = "database_id";
        private static string? DatabaseIdBeforeRekey;

        private static string? ReadDatabaseId()
        {
            if (!TableExists("kn_meta")) return null;
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = $"SELECT value FROM kn_meta WHERE key = '{DatabaseIdKey}'";
            return cmd.ExecuteScalar() as string;
        }

        public static void Close()
        {
            _db?.Dispose();
            _db = null;
            _lastIssuedNoteId = 0;
            DatabaseId = null;
            _titleIndex = null;   // belongs to the connection that just closed
            _timesClosed++;       // and so does everything ListMarkNow says
            _soundPayloads.Clear();
            _nextPictures.Clear();   // NoteStore.Sync.cs
            _password = null;
            IsReadOnly = false;
            ReadOnlyOwner = null;
            ReleaseLock();
            // Release the pooled handle so the file can be swapped (password changes).
            SqliteConnection.ClearAllPools();
        }

        /// <summary>Closes it until somebody has typed the password. Sync only counts what arrives until then.</summary>
        internal static void Lock()
        {
            IsLocking = true;
            try { Close(); }
            finally { IsLocking = false; }
        }
        internal static bool IsLocking { get; private set; }

        // Shared by the active db and exported .knote files, so the same engine opens both.
        private const string SchemaSql = @"
CREATE TABLE IF NOT EXISTS notes(
    id       INTEGER PRIMARY KEY,
    title    TEXT NOT NULL DEFAULT '',
    notebook TEXT NOT NULL DEFAULT '',
    tags     TEXT NOT NULL DEFAULT '',
    created  TEXT NOT NULL,
    modified TEXT NOT NULL,
    content  BLOB,
    plain    TEXT NOT NULL DEFAULT '',
    title_color TEXT NOT NULL DEFAULT '',
    spellcheck  INTEGER NOT NULL DEFAULT 0,
    -- Per-note syntax highlighting. In the shared schema for the same reason format is:
    -- ExportNote runs SchemaSql without EnsureColumns, so a column missing here is missing
    -- from every .knote, and the toggle would not survive being shared.
    syntax      INTEGER NOT NULL DEFAULT 0,
    -- Content type: 0 = rich text (content holds a XamlPackage), 1 = markdown (content holds
    -- UTF-8 markdown text). Unlike sort_order/caret_pos/scroll_pos, which are presentation
    -- state and live only in EnsureColumns, this one belongs in the shared schema: ExportNote
    -- runs SchemaSql without EnsureColumns, so a column missing here is a column missing from
    -- every .knote, and a markdown note would round-trip back through import as rich text.
    format      INTEGER NOT NULL DEFAULT 0
);
-- Wikilinks between notes: one row per (source note, target title). Rewritten wholesale for a
-- note on every save, which is why there is no id - the pair IS the identity.
--
-- The TARGET IS A TITLE, not an id, and that is deliberate: a link may point at a note that does
-- not exist yet, and resolving late is what lets you write the link first and create the note
-- afterwards. Resolution to an id happens in the queries below, by title, case-insensitively.
CREATE TABLE IF NOT EXISTS note_links(
    src    INTEGER NOT NULL,
    target TEXT    NOT NULL,
    PRIMARY KEY (src, target)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS note_links_target ON note_links(target COLLATE NOCASE);
CREATE VIRTUAL TABLE IF NOT EXISTS notes_fts
    USING fts5(title, plain, tags, content='notes', content_rowid='id');
CREATE TRIGGER IF NOT EXISTS notes_ai AFTER INSERT ON notes BEGIN
    INSERT INTO notes_fts(rowid, title, plain, tags)
        VALUES (new.id, new.title, new.plain, new.tags);
END;
CREATE TRIGGER IF NOT EXISTS notes_ad AFTER DELETE ON notes BEGIN
    INSERT INTO notes_fts(notes_fts, rowid, title, plain, tags)
        VALUES ('delete', old.id, old.title, old.plain, old.tags);
END;
CREATE TRIGGER IF NOT EXISTS notes_au AFTER UPDATE ON notes BEGIN
    INSERT INTO notes_fts(notes_fts, rowid, title, plain, tags)
        VALUES ('delete', old.id, old.title, old.plain, old.tags);
    INSERT INTO notes_fts(rowid, title, plain, tags)
        VALUES (new.id, new.title, new.plain, new.tags);
END;
CREATE TABLE IF NOT EXISTS tags(
    name  TEXT PRIMARY KEY COLLATE NOCASE,
    color TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS groups(
    name       TEXT PRIMARY KEY COLLATE NOCASE,
    sort_order INTEGER NOT NULL DEFAULT 0,
    collapsed  INTEGER NOT NULL DEFAULT 0,
    color      TEXT NOT NULL DEFAULT ''
);
CREATE TABLE IF NOT EXISTS sketches(
    note_id INTEGER NOT NULL,
    ord     INTEGER NOT NULL,
    payload BLOB NOT NULL,
    PRIMARY KEY(note_id, ord)
);
-- Embedded dictation recordings. A side table, like sketches, rather than base64 inside the
-- note's XamlPackage: audio is far larger than ink, and inlining it would bloat every load and
-- save of the note itself. The note carries a small marker; the WAV lives here.
-- Encrypted with the rest of the database when the file has a password.
CREATE TABLE IF NOT EXISTS recordings(
    note_id  INTEGER NOT NULL,
    ord      INTEGER NOT NULL,
    payload  BLOB NOT NULL,
    duration INTEGER NOT NULL DEFAULT 0,   -- milliseconds, for the playback chip's label
    PRIMARY KEY(note_id, ord)
);
-- 1.6.0: sketch and recording payloads stored once by SHA-256 of the payload. A note's
-- document names them by marker (Services/Attachments.cs), so every history version, pasted
-- copy and shared note finds exactly the payload it was saved with. The two ordinal tables
-- above are kept, read-only, for notes saved before markers existed.
CREATE TABLE IF NOT EXISTS attachments(
    hash     TEXT PRIMARY KEY,
    kind     INTEGER NOT NULL,              -- 1 sketch, 2 recording
    payload  BLOB NOT NULL,
    duration INTEGER NOT NULL DEFAULT 0     -- milliseconds, recordings only
) WITHOUT ROWID;";

        // Which payloads each note body ('n:<id>') and history version ('h:<id>') points at,
        // derived from the stored documents by the TEMP triggers in InstallAttachmentRefs.
        // Outside SchemaSql: a .knote has no history and the importer derives its own.
        // Removing a note row does not clear its references, because an undone delete
        // re-inserts the same row; DeleteForever clears them explicitly.
        private const string AttachmentRefsSql = @"
CREATE TABLE IF NOT EXISTS attachment_refs(
    owner TEXT NOT NULL,
    hash  TEXT NOT NULL,
    PRIMARY KEY(owner, hash)
) WITHOUT ROWID;
CREATE INDEX IF NOT EXISTS attachment_refs_hash ON attachment_refs(hash);";

        // TEMP, so they live on this connection only and never enter the file: an older
        // KillerNotes opening the database writes notes without needing kn_markers.
        private static readonly string AttachmentRefTriggersSql = @"
CREATE TEMP TRIGGER IF NOT EXISTS kn_refs_note_ai AFTER INSERT ON main.notes BEGIN
    INSERT OR IGNORE INTO attachment_refs(owner, hash)
        SELECT 'n:' || new.id, value FROM json_each(kn_markers(new.content));
END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_refs_note_au AFTER UPDATE OF content ON main.notes BEGIN
    DELETE FROM attachment_refs WHERE owner = 'n:' || old.id;
    INSERT OR IGNORE INTO attachment_refs(owner, hash)
        SELECT 'n:' || new.id, value FROM json_each(kn_markers(new.content));
END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_refs_hist_ai AFTER INSERT ON main.note_history BEGIN
    INSERT OR IGNORE INTO attachment_refs(owner, hash)
        SELECT 'h:' || new.id, value FROM json_each(kn_markers(new.content));
END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_refs_hist_ad AFTER DELETE ON main.note_history BEGIN
    DELETE FROM attachment_refs WHERE owner = 'h:' || old.id;
END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_fold_ai AFTER INSERT ON main.notes BEGIN
    INSERT OR REPLACE INTO note_fold(id, modified, plain_fold) VALUES (new.id, " + TextFold.StampSql("new.modified") + @", kn_fold(new.plain));
END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_fold_au AFTER UPDATE OF plain, modified ON main.notes BEGIN
    INSERT OR REPLACE INTO note_fold(id, modified, plain_fold) VALUES (new.id, " + TextFold.StampSql("new.modified") + @", kn_fold(new.plain));
END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_fold_ad AFTER DELETE ON main.notes BEGIN
    DELETE FROM note_fold WHERE id = old.id;
END;";

        // Each note's body text folded for search (Services/TextFold.cs), so a search compares
        // against stored text instead of folding every note on every keystroke. Stamped with the
        // note's modified time and the fold rule's version (TextFold.StampSql): a row whose stamp
        // no longer matches (an older version edited the note, or folded it by an older rule) is
        // ignored and the text is folded on the spot instead, so a stale row can slow a search but
        // never make it miss.
        private const string NoteFoldSql = @"
CREATE TABLE IF NOT EXISTS note_fold(
    id         INTEGER PRIMARY KEY,
    modified   TEXT NOT NULL,
    plain_fold TEXT NOT NULL
);";

        // Saved graph layouts: one row per (layout name, note), holding where that note's node
        // sits on the canvas. Deliberately OUTSIDE SchemaSql, unlike sketches and recordings:
        // ExportNote runs SchemaSql to build a .knote, and a layout is a property of a whole
        // notebook's link graph, not of the one note being shared. Carrying it into an export
        // would ship coordinates for notes the receiving database has never seen.
        //
        // The name is NOCASE so "Radial" and "radial" are one layout, matching how tags and
        // groups treat their names. WITHOUT ROWID because the (name, note_id) pair IS the
        // identity, as with note_links.
        private const string GraphLayoutSql = @"
CREATE TABLE IF NOT EXISTS graph_layouts(
    name    TEXT    NOT NULL COLLATE NOCASE,
    note_id INTEGER NOT NULL,
    x       REAL    NOT NULL,
    y       REAL    NOT NULL,
    locked  INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY(name, note_id)
) WITHOUT ROWID;";

        // Version history (1.3.1): earlier states of a note, kept as it is edited. Its own
        // constant rather than part of SchemaSql because ExportNote runs SchemaSql to shape a
        // .knote, and a shared note should carry the note, not the sender's drafts of it.
        private const string HistorySql = @"
CREATE TABLE IF NOT EXISTS note_history(
    id      INTEGER PRIMARY KEY,
    note_id INTEGER NOT NULL,
    saved   TEXT    NOT NULL,
    title   TEXT    NOT NULL DEFAULT '',
    format  INTEGER NOT NULL DEFAULT 0,
    content BLOB,
    plain   TEXT    NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS note_history_note ON note_history(note_id, saved);";

        private static void EnsureSchema()
        {
            bool hadTags = TableExists("tags");
            Exec(SchemaSql);
            Exec(TranscriptsSql);   // NoteStore.Transcripts.cs
            Exec(GraphLayoutSql);
            Exec(HistorySql);
            Exec(AttachmentRefsSql);
            Exec(NoteFoldSql);
            Exec(AttachmentRefTriggersSql);
            Exec(TitleIndexSql);
            Exec(ListMarkSql);
            // Fill in folds that are missing or stale (a database from before 1.6.0, or one an
            // older version has edited since). One pass, and nothing to do on an up-to-date file.
            Exec("INSERT OR REPLACE INTO note_fold(id, modified, plain_fold) " +
                 $"SELECT n.id, {TextFold.StampSql("n.modified")}, kn_fold(n.plain) FROM notes n LEFT JOIN note_fold f ON f.id = n.id " +
                 $"WHERE f.id IS NULL OR f.modified <> {TextFold.StampSql("n.modified")}");
            EnsureColumns();
            try { EnsureNotePositions(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            // Reordering is an optimization. Its transaction rolls back on failure so the
            // existing notes stay usable and a later open can retry.
            try { EnsureContentLast(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            // Seed ONLY when the tags table was just created: user customizations and
            // deletions must never resurrect.
            if (!hadTags) SeedDefaultTags();
        }

        /// <summary>The remembered caret and scroll positions, in their own table (1.7.0). They used
        /// to be caret_pos and scroll_pos on the notes row, after the content blob, so SQLite
        /// rewrote a note's whole row (pictures and all, re-encrypted) to remember where you left
        /// it and walked every page of the blob to read it back: about a second each time you
        /// left a note with pictures. Copied over once from the old columns, which stay in place
        /// for older versions and are no longer written.</summary>
        private static void EnsureNotePositions()
        {
            if (TableExists("note_positions"))
            {
                Exec("DELETE FROM note_positions WHERE note_id NOT IN (SELECT id FROM notes)");
                return;
            }
            using var tx = _db!.BeginTransaction();
            using var cmd = _db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "CREATE TABLE note_positions(note_id INTEGER PRIMARY KEY, caret INTEGER NOT NULL DEFAULT 0, scroll REAL NOT NULL DEFAULT 0); " +
                "INSERT INTO note_positions(note_id, caret, scroll) " +
                "SELECT id, caret_pos, scroll_pos FROM notes WHERE caret_pos <> 0 OR scroll_pos <> 0";
            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        /// <summary>What to ask for the free space beside a file: its drive on Windows. Elsewhere every path has the
        /// root "/", which can be another disk, so it is the file's own folder.</summary>
        internal static string SpaceFolder(string file)
        {
            string full = Path.GetFullPath(file);
            return (OnWindows ? Path.GetPathRoot(full) : Path.GetDirectoryName(full))!;
        }

        /// <summary>Rebuilds notes with the content blob as its last column (1.7.0), once per
        /// notepad and again only if a later column is ever added after it. SQLite stores a row's
        /// values in column order and reaches a value after a large blob only by walking the
        /// blob's overflow pages, so every column added after content (color, pin, format, sort
        /// order, the trash flag, the preview text) made each sidebar refresh walk every picture:
        /// 1.2 s on an encrypted notepad with 40 four-megabyte notes. Older versions read columns
        /// by name, so the new order changes nothing for them. Ids are copied, so the search index
        /// (keyed on id) stays valid, and every index and trigger on notes, the per-connection TEMP
        /// ones included, is captured and recreated.</summary>
        private static void EnsureContentLast()
        {
            if (new DriveInfo(SpaceFolder(DbPath)).AvailableFreeSpace < new FileInfo(DbPath).Length) return;
            var cols = new List<(string Name, string Type, bool NotNull, string? Default, bool Pk)>();
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(notes)";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    cols.Add((r.GetString(1), r.GetString(2), r.GetInt64(3) != 0,
                              r.IsDBNull(4) ? null : r.GetString(4), r.GetInt64(5) != 0));
            }
            int at = cols.FindIndex(c => string.Equals(c.Name, "content", StringComparison.OrdinalIgnoreCase));
            if (at < 0 || at == cols.Count - 1) return;

            var ordered = cols.Where((_, i) => i != at).Append(cols[at]).ToList();
            string Def((string Name, string Type, bool NotNull, string? Default, bool Pk) c) =>
                c.Pk ? $"\"{c.Name}\" INTEGER PRIMARY KEY"
                     : $"\"{c.Name}\" {c.Type}{(c.NotNull ? " NOT NULL" : "")}{(c.Default != null ? " DEFAULT " + c.Default : "")}";
            string names = string.Join(", ", ordered.Select(c => $"\"{c.Name}\""));

            var recreate = new List<string>();
            foreach (string master in new[] { "sqlite_master", "sqlite_temp_master" })
            {
                using var cmd = _db.CreateCommand();
                cmd.CommandText = $"SELECT sql FROM {master} WHERE tbl_name = 'notes' AND type IN ('index', 'trigger') AND sql IS NOT NULL";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    string sql = r.GetString(0);
                    // SQLite stores a TEMP object's text without the TEMP keyword. Run as-is it
                    // would come back as a permanent trigger in the notepad, pointing at a
                    // per-connection table that does not exist there.
                    if (master == "sqlite_temp_master" && sql.StartsWith("CREATE TRIGGER", StringComparison.OrdinalIgnoreCase))
                        sql = "CREATE TEMP TRIGGER" + sql.Substring("CREATE TRIGGER".Length);
                    recreate.Add(sql);
                }
            }

            // legacy_alter_table: the rename only has to give the copy the old name. Without it
            // SQLite re-checks every trigger in the schema mid-swap, while notes is briefly gone.
            Exec("PRAGMA legacy_alter_table = ON");
            try
            {
                using var tx = _db.BeginTransaction();
                foreach (string sql in new[]
                         {
                             "DROP TABLE IF EXISTS notes_reorder",
                             $"CREATE TABLE notes_reorder({string.Join(", ", ordered.Select(Def))})",
                             $"INSERT INTO notes_reorder({names}) SELECT {names} FROM notes",
                             "DROP TABLE notes",
                             "ALTER TABLE notes_reorder RENAME TO notes",
                         }.Concat(recreate))
                {
                    using var cmd = _db.CreateCommand();
                    cmd.Transaction = tx;
                    cmd.CommandText = sql;
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            finally { Exec("PRAGMA legacy_alter_table = OFF"); }
        }

        private static bool TableExists(string name)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name = $n";
            cmd.Parameters.AddWithValue("$n", name);
            return (long)cmd.ExecuteScalar()! > 0;
        }

        // Outlook-style starter set in the family palette (same hexes as the accent row).
        private static readonly (string Name, string Color)[] DefaultTags =
        [
            ("Red", "#DD504B"), ("Orange", "#E8962C"), ("Yellow", "#E8D44B"),
            ("Green", "#1EA54C"), ("Blue", "#50AEE8"), ("Purple", "#B982E3"),
        ];

        private static void SeedDefaultTags()
        {
            foreach (var (name, color) in DefaultTags) AddTag(name, color);
        }

        // 1.0.1 additive columns (per-note title color + spell check). ALTER-on-open is
        // needed because CREATE TABLE IF NOT EXISTS never touches an existing table;
        // PRAGMA-checking first keeps this idempotent and cheap.
        private static void EnsureColumns()
        {
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(notes)";
                using var r = cmd.ExecuteReader();
                while (r.Read()) have.Add(r.GetString(1));
            }
            if (!have.Contains("title_color"))
                Exec("ALTER TABLE notes ADD COLUMN title_color TEXT NOT NULL DEFAULT ''");
            if (!have.Contains("spellcheck"))
                Exec("ALTER TABLE notes ADD COLUMN spellcheck INTEGER NOT NULL DEFAULT 0");
            // 1.3.0: per-note syntax highlighting. Default 0 means every existing note opens
            // with it off, which is what they already did. A build older than this one reads
            // the column list it knows about and never selects this one, so an upgraded
            // database keeps opening in an older KillerNotes.
            if (!have.Contains("syntax"))
                Exec("ALTER TABLE notes ADD COLUMN syntax INTEGER NOT NULL DEFAULT 0");
            // 1.0.2: manual drag-and-drop ordering (#4). 0 = never ordered; Create()
            // appends max+1 so new notes land at the bottom of a custom arrangement.
            if (!have.Contains("sort_order"))
                Exec("ALTER TABLE notes ADD COLUMN sort_order INTEGER NOT NULL DEFAULT 0");
            // 1.1.1: remembered reading position (#8 follow-up) - caret offset into the
            // document plus the editor's vertical scroll, restored when the note reopens.
            if (!have.Contains("caret_pos"))
                Exec("ALTER TABLE notes ADD COLUMN caret_pos INTEGER NOT NULL DEFAULT 0");
            if (!have.Contains("scroll_pos"))
                Exec("ALTER TABLE notes ADD COLUMN scroll_pos REAL NOT NULL DEFAULT 0");
            // 1.1.7: drop preview_mode. A per-note markdown/HTML override was built and then
            // withdrawn in favor of a stricter detector plus one global toggle, but any
            // database opened by a build from that window still carries the column. Nothing
            // reads or writes it. Guarded by the same PRAGMA check as the adds above, so it
            // runs at most once per database and is a no-op everywhere else. DROP COLUMN needs
            // SQLite 3.35+ (SQLCipher 4.5+ is well past it); the catch is there so an older
            // engine leaves the harmless column in place rather than failing to open the file.
            // 1.3.0: per-note content type (0 = rich text, 1 = markdown). Also declared in
            // SchemaSql so exported .knote files carry it; this add is for databases created
            // before 1.3.0. Existing notes are all rich text, so the default needs no rewrite.
            if (!have.Contains("format"))
                Exec("ALTER TABLE notes ADD COLUMN format INTEGER NOT NULL DEFAULT 0");
            // 1.3.1: pinned notes sort to the top of their sidebar section. Presentation state
            // like sort_order, so it lives only here and never travels in a shared .knote.
            if (!have.Contains("pinned"))
                Exec("ALTER TABLE notes ADD COLUMN pinned INTEGER NOT NULL DEFAULT 0");
            // 1.3.1: the trash. '' = live; otherwise the timestamp the note was deleted at, in
            // the same yyyy-MM-dd HH:mm:ss form as created/modified so a string compare orders
            // it. Every live-notes query filters on it, and PurgeTrash applies the configured
            // retention period. A build older than this one never selects the column and so shows a
            // trashed note as an ordinary note, which loses nothing.
            if (!have.Contains("deleted"))
                Exec("ALTER TABLE notes ADD COLUMN deleted TEXT NOT NULL DEFAULT ''");
            if (have.Contains("preview_mode"))
            {
                try { Exec("ALTER TABLE notes DROP COLUMN preview_mode"); }
                catch { /* unsupported engine - an unused column costs nothing */ }
            }

            // 1.0.3: per-group name color (mirrors the per-note title_color above). The
            // groups table already exists here (EnsureSchema runs the CREATE first).
            var gcols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "PRAGMA table_info(groups)";
                using var r = cmd.ExecuteReader();
                while (r.Read()) gcols.Add(r.GetString(1));
            }
            if (!gcols.Contains("color"))
                Exec("ALTER TABLE groups ADD COLUMN color TEXT NOT NULL DEFAULT ''");
            // 1.1.0 subgroups: groups.name now holds a full PATH (top-level = the name; a child
            // = parentPath + GroupSep + name). 'parent' is the parent group's path ("" = top
            // level). Existing rows are all top-level, so parent defaults to "" - no data rewrite.
            if (!gcols.Contains("parent"))
                Exec("ALTER TABLE groups ADD COLUMN parent TEXT NOT NULL DEFAULT ''");
        }

        // ---- Notes ----

        /// <summary>
        /// Lists notes, newest-created first by default. With a search
        /// string, keeps notes where every whitespace-separated word appears as a substring of
        /// the title, body, or tags (case-insensitive), in the current sort order.
        /// sort: "created-asc" | "created-desc" | "title-asc" | "title-desc" | "custom".
        /// T is the app's own row type, or NoteRecord when there is none.
        /// </summary>
        public static List<T> List<T>(string? search = null, string sort = "created-desc") where T : NoteRecord, new()
        {
            if (_db == null) return [];

            string order = sort switch
            {
                // id is the deterministic tie-breaker for notes created within the same
                // stored timestamp. Without it SQLite may put a brand-new note below an
                // older tied row even though the sidebar is in newest-first mode.
                "created-desc" => "created DESC, id DESC",
                "title-asc"    => "title COLLATE NOCASE ASC",
                "title-desc"   => "title COLLATE NOCASE DESC",
                "custom"       => "sort_order ASC, id ASC",
                _              => "created ASC, id ASC",
            };
            const string cols = "id, title, notebook, tags, created, modified, plain, title_color, spellcheck, sort_order, format, syntax, pinned, deleted";

            using var cmd = _db.CreateCommand();
            var query = SearchQuery.Parse(search);
            if (!query.IsEmpty)
            {
                // Substring search across title, body, and tags. FTS5 prefix matching only hit
                // whole tokens from their start, and "/" splits a signature into separate tokens,
                // so "A/002/45" was found by "002" but never by "02" or "2" (#12). A scan of the
                // folded text matches any substring, mid-token included; at personal-notes scale it
                // stays fast. Each word must appear (AND), in any of the columns (OR), and the
                // filters (tag:, group:, title:, dates, in:trash) narrow it (Services/SearchQuery.cs).
                // Trashed notes match only with in:trash: the trash is a place you go to, not a
                // place results come from.
                cmd.CommandText = $"SELECT {cols} FROM notes WHERE {query.BuildWhere(cmd, noteFold: true)} ORDER BY {order}";
            }
            else
            {
                cmd.CommandText = $"SELECT {cols} FROM notes WHERE deleted = '' ORDER BY {order}";
            }

            return ReadList<T>(cmd);
        }

        /// <summary>Loads note metadata by identity, independent of the sidebar search.</summary>
        public static T? GetNote<T>(long id) where T : NoteRecord, new()
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, title, notebook, tags, created, modified, plain, title_color, spellcheck, sort_order, format, syntax, pinned, deleted " +
                              "FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return ReadList<T>(cmd).FirstOrDefault();
        }

        /// <summary>The rows of a query for the columns above. The setting is asked for once, not for every note.</summary>
        private static List<T> ReadList<T>(SqliteCommand cmd) where T : NoteRecord, new()
        {
            var results = new List<T>();
            bool detect = EngineHost.GetSetting("DetectMarkdown") != "off";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                string plain = r.IsDBNull(6) ? "" : r.GetString(6);
                results.Add(new()
                {
                    Id       = r.GetInt64(0),
                    Title    = r.GetString(1),
                    Notebook = r.GetString(2),
                    Tags     = r.GetString(3),
                    Created  = ParseTs(r.GetString(4)),
                    Modified = ParseTs(r.GetString(5)),
                    Snippet  = FirstLine(plain),
                    DetectedMarkdown = detect && MarkdownDetection.IsMarkdown(plain),
                    TitleColor = r.IsDBNull(7) ? "" : r.GetString(7),
                    SpellCheck = !r.IsDBNull(8) && r.GetInt64(8) != 0,
                    SortOrder  = r.IsDBNull(9) ? 0 : (int)r.GetInt64(9),
                    Format     = r.IsDBNull(10) ? 0 : (int)r.GetInt64(10),
                    SyntaxHighlight = !r.IsDBNull(11) && r.GetInt64(11) != 0,
                    Pinned     = !r.IsDBNull(12) && r.GetInt64(12) != 0,
                    Deleted    = r.IsDBNull(13) || r.GetString(13).Length == 0 ? null : ParseTs(r.GetString(13)),
                });
            }
            return results;
        }

        // ---- Trash (1.3.1) ----
        // Delete moves a note to the trash rather than dropping the row; the row keeps its id,
        // content, group, tags and payloads, so Restore is a one-column update and nothing has
        // to be re-inserted. Automatic cleanup runs on open unless retention is set to zero.

        public const int TrashDays = TrashRetention.DefaultDays;

        /// <summary>Trashed notes, most recently deleted first, with the same metadata List
        /// carries so they can render as ordinary sidebar rows.</summary>
        public static List<T> ListTrash<T>() where T : NoteRecord, new()
        {
            if (_db == null) return [];
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, title, notebook, tags, created, modified, plain, title_color, spellcheck, sort_order, format, syntax, pinned, deleted " +
                              "FROM notes WHERE deleted <> '' ORDER BY deleted DESC, id DESC";
            return ReadList<T>(cmd);
        }

        /// <summary>Moves a note to the trash. Its links stay in note_links but every live query
        /// filters them out, so the graph and backlinks forget the note until it is restored.</summary>
        public static void Trash(long id)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET deleted = $d WHERE id = $id AND deleted = ''";
            cmd.Parameters.AddWithValue("$d", Ts(DateTime.Now));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Brings a trashed note back exactly as it was, group and order included.</summary>
        public static void Restore(long id)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET deleted = '' WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Drops a note for good, payloads included. Unlike Delete this is not meant to
        /// be undone, so the sketches, recordings and links keyed on the id go with it.</summary>
        public static void DeleteForever(long id) => DeleteForever(new[] { id }, onlyTrashed: false, byHand: true);

        /// <summary>Drops a set of notes for good in one transaction, with one sweep of orphaned
        /// attachments at the end rather than a full-table sweep per note. With onlyTrashed, a note
        /// that has left the trash since the caller listed it is skipped. In a notepad with sync, only
        /// what somebody deletes by hand goes from the other devices too. Returns how many went.</summary>
        private static int DeleteForever(IEnumerable<long> ids, bool onlyTrashed, bool byHand)
        {
            if (_db == null || IsReadOnly) return 0;
            int gone = 0;
            using var tx = _db.BeginTransaction();
            foreach (long id in ids.Distinct())
            {
                using (var check = _db.CreateCommand())
                {
                    check.Transaction = tx;
                    check.CommandText = onlyTrashed
                        ? "SELECT 1 FROM notes WHERE id = $id AND deleted <> ''"
                        : "SELECT 1 FROM notes WHERE id = $id";
                    check.Parameters.AddWithValue("$id", id);
                    bool exists = check.ExecuteScalar() != null;
                    if (onlyTrashed && !exists) continue;
                    if (exists) gone++;
                }
                if (byHand) MarkDeletedByHand(id, tx);
                RemoveNote(id, tx);
            }
            SweepAttachments(tx);
            tx.Commit();
            return gone;
        }

        private static void RemoveNote(long id, SqliteTransaction tx)
        {
            if (tx.Connection is not { } db) return;
            foreach (string sql in new[]
                     {
                         "DELETE FROM sketches WHERE note_id = $id",
                         "DELETE FROM recordings WHERE note_id = $id",
                         "DELETE FROM note_links WHERE src = $id",
                         "DELETE FROM note_history WHERE note_id = $id",
                         "DELETE FROM note_positions WHERE note_id = $id",
                         "DELETE FROM notes WHERE id = $id",
                         "DELETE FROM attachment_refs WHERE owner = 'n:' || $id",
                     })
            {
                using var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Permanently deletes every trashed note. Returns how many went.</summary>
        public static int EmptyTrash() => EmptyTrash(ListTrash<NoteRecord>().Select(n => n.Id).ToList());

        /// <summary>Permanently deletes the trashed notes a confirmation was shown for. A note
        /// trashed after the dialog counted the trash, or restored since, is left alone.</summary>
        public static int EmptyTrash(IReadOnlyCollection<long> confirmed)
        {
            if (_db == null || IsReadOnly || confirmed.Count == 0) return 0;
            return DeleteForever(confirmed, onlyTrashed: true, byHand: true);
        }

        /// <summary>Permanently deletes trashed notes older than the given number of days.
        /// Called on open. Zero disables automatic cleanup. Returns the count.</summary>
        public static int PurgeTrash(int days)
        {
            if (_db == null || IsReadOnly || days <= 0) return 0;
            string cutoff = Ts(DateTime.Now.AddDays(-days));
            var ids = new List<long>();
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "SELECT id FROM notes WHERE deleted <> '' AND deleted < $c";
                cmd.Parameters.AddWithValue("$c", cutoff);
                using var r = cmd.ExecuteReader();
                while (r.Read()) ids.Add(r.GetInt64(0));
            }
            return ids.Count == 0 ? 0 : DeleteForever(ids, onlyTrashed: true, byHand: false);
        }

        // ---- Pinned notes (1.3.1) ----

        /// <summary>Pins or unpins a note. Presentation only: modified is untouched so pinning
        /// never reorders a time-sorted sidebar or makes the note look edited.</summary>
        public static void SetPinned(long id, bool pinned)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET pinned = $p WHERE id = $id";
            cmd.Parameters.AddWithValue("$p", pinned ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Creates an empty note. format is 0 for rich text, 1 for markdown; it
        /// defaults so every existing caller keeps making rich-text notes.</summary>
        public static long Create(string title, int format = 0)
        {
            if (_db == null || IsReadOnly) return -1;
            using var cmd = _db.CreateCommand();
            // sort_order = max+1: a new note lands at the BOTTOM of a custom arrangement
            // rather than jumping to the top with the column's 0 default (#4).
            cmd.CommandText = "INSERT INTO notes(id, title, created, modified, plain, sort_order, format) " +
                              "VALUES ($id, $t, $now, $now, '', (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes), $f); " +
                              "SELECT last_insert_rowid()";
            cmd.Parameters.AddWithValue("$id", AllocateNoteId());
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$now", Ts(DateTime.Now));
            cmd.Parameters.AddWithValue("$f", format);
            return (long)cmd.ExecuteScalar()!;
        }

        /// <summary>Creates a whole rich-text note in one statement, for an import: a failure leaves
        /// no empty row behind, and a retry does not stack up placeholders.</summary>
        public static long Create(string title, byte[] content, string plain)
        {
            if (_db == null || IsReadOnly) return -1;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT INTO notes(id, title, created, modified, content, plain, sort_order) " +
                              "VALUES ($id, $t, $now, $now, $c, $p, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes)); " +
                              "SELECT last_insert_rowid()";
            cmd.Parameters.AddWithValue("$id", AllocateNoteId());
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$now", Ts(DateTime.Now));
            cmd.Parameters.AddWithValue("$c", content);
            cmd.Parameters.AddWithValue("$p", plain);
            return (long)cmd.ExecuteScalar()!;
        }

        /// <summary>Content type of one note: 0 = rich text, 1 = markdown. Returns 0 for a
        /// missing note, which is also the safe default for a caller about to load content.</summary>
        public static int GetFormat(long id)
        {
            if (_db == null) return 0;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT format FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteScalar() is long v ? (int)v : 0;
        }

        /// <summary>Rewrites a note's content type together with its converted body, as one
        /// statement. Format and content must move together: a format flipped without its
        /// matching blob leaves the editor decoding markdown text as a XamlPackage.</summary>
        public static void SetFormat(long id, int format, byte[] content, string plain)
        {
            if (_db == null || IsReadOnly) return;
            Snapshot(id, force: true);   // a conversion is lossy; the note as it was is worth a version
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET format = $f, content = $c, plain = $p, modified = $m WHERE id = $id";
            cmd.Parameters.AddWithValue("$f", format);
            cmd.Parameters.AddWithValue("$c", content);
            cmd.Parameters.AddWithValue("$p", plain);
            cmd.Parameters.AddWithValue("$m", Ts(DateTime.Now));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static byte[]? LoadContent(long id)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT content FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            var v = cmd.ExecuteScalar();
            return v is byte[] b && b.Length > 0 ? b : null;
        }

        /// <summary>A note's stored search text: its body as plain text plus its sketch labels.</summary>
        public static string LoadPlain(long id)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT plain FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteScalar() as string ?? "";
        }

        /// <summary>Saves the open note in one transaction: its body, links, and the payloads its
        /// markers name. Payloads are written here and nowhere earlier, so cleanup can never take
        /// one the editor still holds. dropLegacyRecordings removes the note's old ordinal
        /// recording rows once their audio has been re-anchored as markers in this body. With the stamp of
        /// the note that was opened, the save is refused when the stored note is another one by now
        /// (Engine/NoteStore.Stamp.cs). Returns the stamp of what it saved, for the next save.</summary>
        internal static string? SaveEditorState(long id, string title, byte[] content, string plain,
            IEnumerable<string> links, IEnumerable<Attachment> attachments, bool dropLegacyRecordings = false, string? basedOn = null)
        {
            if (_db == null || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            var payloads = attachments.ToList();
            using var tx = _db.BeginTransaction();
            RefuseIfChanged(id, basedOn, tx);
            string? saved = StampOf(title, GetFormat(id), content);
            PutAttachments(payloads, tx);
            Save(id, title, content, plain, tx);
            SetLinks(id, links, tx);
            if (dropLegacyRecordings)
            {
                using var drop = _db.CreateCommand();
                drop.Transaction = tx;
                drop.CommandText = "DELETE FROM recordings WHERE note_id = $id";
                drop.Parameters.AddWithValue("$id", id);
                drop.ExecuteNonQuery();
            }
            SweepAttachments(tx);
            tx.Commit();
            foreach (var a in payloads) _soundPayloads[a.Hash] = (a.Kind, a.DurationMs);   // only now, since a failed save puts the old row back
            return saved;
        }

        /// <summary>Replaces a note with Markdown atomically, keeping its previous rich version
        /// and its attachment references if any part of the update fails. The stamps are SaveEditorState's.</summary>
        internal static string? SaveMarkdown(long id, string title, byte[] content, string plain, string? basedOn = null)
        {
            if (_db == null || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            using var tx = _db.BeginTransaction();
            RefuseIfChanged(id, basedOn, tx);
            Snapshot(id, force: GetFormat(id) != NoteRecord.FormatMarkdown, tx);
            Save(id, title, content, plain, tx);
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET format = $f WHERE id = $id";
                cmd.Parameters.AddWithValue("$f", NoteRecord.FormatMarkdown);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            SetLinks(id, WikiLinks.Parse(plain), tx);
            SweepAttachments(tx);
            tx.Commit();
            return StampOf(title, NoteRecord.FormatMarkdown, content);
        }

        // ---- Attachment payloads (1.6.0) ----

        // Payloads this connection has read whole or saved, by hash. An autosave names all of a note's payloads
        // each time, and writing a long recording again takes longer than the rest of the save.
        private static readonly Dictionary<string, (AttachmentKind Kind, int DurationMs)> _soundPayloads = new(StringComparer.Ordinal);

        /// <summary>Those of the given payloads that are stored whole. It goes through all hashes instead of looking
        /// one up, because in a table WITHOUT ROWID a lookup reads every row it compares with its whole payload.</summary>
        private static HashSet<string> StoredWhole(IEnumerable<Attachment> attachments, SqliteTransaction? tx)
        {
            var known = new HashSet<string>(attachments.Where(a => _soundPayloads.TryGetValue(a.Hash, out var stored)
                && stored == (a.Kind, a.DurationMs)).Select(a => a.Hash), StringComparer.Ordinal);
            var there = new HashSet<string>(StringComparer.Ordinal);
            if (known.Count == 0) return there;
            using var cmd = _db!.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT hash FROM attachments";
            using var r = cmd.ExecuteReader();
            while (there.Count < known.Count && r.Read())
                if (known.Contains(r.GetString(0))) there.Add(r.GetString(0));
            return there;
        }

        private static void PutAttachments(IEnumerable<Attachment> attachments, SqliteTransaction? tx)
        {
            var all = attachments.ToList();
            var there = StoredWhole(all, tx);
            foreach (var a in all)
            {
                PutTranscript(_db!, a.Hash, a.Transcript, tx);   // also for a recording that is there already
                if (there.Contains(a.Hash)) continue;
                using var cmd = _db!.CreateCommand();
                cmd.Transaction = tx;
                // REPLACE, not IGNORE: a.Hash is computed from these bytes, so this row is right by
                // construction and may overwrite one that does not match its name.
                cmd.CommandText = "INSERT OR REPLACE INTO attachments(hash, kind, payload, duration) VALUES ($h, $k, $p, $d)";
                cmd.Parameters.AddWithValue("$h", a.Hash);
                cmd.Parameters.AddWithValue("$k", (int)a.Kind);
                cmd.Parameters.AddWithValue("$p", a.Payload);
                cmd.Parameters.AddWithValue("$d", a.DurationMs);
                cmd.ExecuteNonQuery();
                _soundPayloads.Remove(a.Hash);   // until its transaction is through
            }
        }

        /// <summary>A stored payload by hash, or null when this database has none.</summary>
        internal static Attachment? GetAttachment(string hash)
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT kind, payload, duration FROM attachments WHERE hash = $h";
            cmd.Parameters.AddWithValue("$h", hash);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            var found = new Attachment((AttachmentKind)r.GetInt64(0), (byte[])r.GetValue(1), (int)r.GetInt64(2));
            if (found.Hash != hash) { _soundPayloads.Remove(hash); return null; }   // a row whose bytes do not match its name is not that payload
            _soundPayloads[hash] = (found.Kind, found.DurationMs);
            if (found.Kind == AttachmentKind.Recording) found.Transcript = TranscriptIn(_db, hash);
            return found;
        }

        /// <summary>Removes payloads that no note (live or trashed) and no history version
        /// points at any more.</summary>
        private static void SweepAttachments(SqliteTransaction? tx)
        {
            using var cmd = _db!.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM attachments WHERE hash NOT IN (SELECT hash FROM attachment_refs); " +
                              "DELETE FROM transcripts WHERE hash NOT IN (SELECT hash FROM attachment_refs)";
            cmd.ExecuteNonQuery();
        }

        public static void Save(long id, string title, byte[] content, string plain)
            => Save(id, title, content, plain, null);

        private static void Save(long id, string title, byte[] content, string plain, SqliteTransaction? transaction)
        {
            if (_db == null || IsReadOnly) return;
            Snapshot(id, force: false, transaction);
            using var cmd = _db.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE notes SET title = $t, content = $c, plain = $p, modified = $m WHERE id = $id";
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$c", content);
            cmd.Parameters.AddWithValue("$p", plain);
            cmd.Parameters.AddWithValue("$m", Ts(DateTime.Now));
            cmd.Parameters.AddWithValue("$id", id);
            if (cmd.ExecuteNonQuery() == 0)
                throw new InvalidOperationException("The note no longer exists. Its changes could not be saved.");
        }

        // ---- Version history (1.3.1) ----
        // A version is the note's text as it stood BEFORE a save replaced it, stamped with the
        // time that text was last written. Not every autosave makes one: the 2 second timer
        // would turn a paragraph of typing into forty versions. Instead the outgoing text is
        // kept when the newest version is older than HistoryInterval, so the list reads as one
        // entry per sitting, plus a forced one before anything lossy (a format conversion, a
        // global replace, a restore). Identical text is never kept twice, and the oldest
        // versions fall off past HistoryCap.

        public static TimeSpan HistoryInterval = TimeSpan.FromMinutes(10);
        public const int HistoryCap = 50;

        public readonly struct HistoryEntry(long id, DateTime saved, string title, int format, int size)
        {
            public readonly long Id = id;
            public readonly DateTime Saved = saved;
            public readonly string Title = title;
            public readonly int Format = format;
            public readonly int Size = size;   // content bytes, for the list row
        }

        /// <summary>A note's versions, newest first. Metadata only; LoadVersion reads a body.</summary>
        public static List<HistoryEntry> ListHistory(long noteId)
        {
            var list = new List<HistoryEntry>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, saved, title, format, length(content) FROM note_history " +
                              "WHERE note_id = $n ORDER BY saved DESC, id DESC";
            cmd.Parameters.AddWithValue("$n", noteId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new HistoryEntry(r.GetInt64(0), ParseTs(r.GetString(1)),
                    r.IsDBNull(2) ? "" : r.GetString(2), r.IsDBNull(3) ? 0 : (int)r.GetInt64(3),
                    r.IsDBNull(4) ? 0 : (int)r.GetInt64(4)));
            return list;
        }

        public static (string Title, int Format, byte[]? Content, string Plain)? LoadVersion(long versionId)
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT title, format, content, plain FROM note_history WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", versionId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return (r.IsDBNull(0) ? "" : r.GetString(0),
                    r.IsDBNull(1) ? 0 : (int)r.GetInt64(1),
                    r[2] is byte[] b && b.Length > 0 ? b : null,
                    r.IsDBNull(3) ? "" : r.GetString(3));
        }

        /// <summary>Keeps the note's current text as a version. Skipped when the note is empty,
        /// when the newest version already holds the same bytes, or (unless forced) when the
        /// newest version is younger than HistoryInterval. Returns true when one was written.</summary>
        public static bool Snapshot(long noteId, bool force)
            => Snapshot(noteId, force, null);

        private static bool Snapshot(long noteId, bool force, SqliteTransaction? transaction)
        {
            if (_db == null || IsReadOnly) return false;

            // The cheap check first: on every autosave this is the only query that runs.
            string? newestSaved = null;
            long newestId = -1;
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = "SELECT id, saved FROM note_history WHERE note_id = $n ORDER BY saved DESC, id DESC LIMIT 1";
                cmd.Parameters.AddWithValue("$n", noteId);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { newestId = r.GetInt64(0); newestSaved = r.GetString(1); }
            }

            string title, plain, modified;
            int format;
            byte[]? content;
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = "SELECT title, format, content, plain, modified FROM notes WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", noteId);
                using var r = cmd.ExecuteReader();
                if (!r.Read()) return false;
                title    = r.IsDBNull(0) ? "" : r.GetString(0);
                format   = r.IsDBNull(1) ? 0 : (int)r.GetInt64(1);
                content  = r[2] is byte[] b && b.Length > 0 ? b : null;
                plain    = r.IsDBNull(3) ? "" : r.GetString(3);
                modified = r.IsDBNull(4) ? "" : r.GetString(4);
            }
            if (content == null) return false;   // nothing written yet

            if (!force && newestSaved != null && DateTime.Now - ParseTs(newestSaved) < HistoryInterval) return false;

            if (newestId >= 0)
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "SELECT content FROM note_history WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", newestId);
                if (cmd.ExecuteScalar() is byte[] prev && prev.AsSpan().SequenceEqual(content)) return false;
            }

            using (var ins = _db.CreateCommand())
            {
                // Stamped with when this text was last written, not with now: the list should
                // read "the note as of 14:05", which is the moment it stopped looking like this.
                ins.Transaction = transaction;
                ins.CommandText = "INSERT INTO note_history(note_id, saved, title, format, content, plain) " +
                                  "VALUES ($n, $s, $t, $f, $c, $p)";
                ins.Parameters.AddWithValue("$n", noteId);
                ins.Parameters.AddWithValue("$s", modified.Length > 0 ? modified : Ts(DateTime.Now));
                ins.Parameters.AddWithValue("$t", title);
                ins.Parameters.AddWithValue("$f", format);
                ins.Parameters.AddWithValue("$c", content);
                ins.Parameters.AddWithValue("$p", plain);
                ins.ExecuteNonQuery();
            }
            using var trim = _db.CreateCommand();
            trim.Transaction = transaction;
            trim.CommandText = "DELETE FROM note_history WHERE note_id = $n AND id NOT IN " +
                               "(SELECT id FROM note_history WHERE note_id = $n ORDER BY saved DESC, id DESC LIMIT $cap)";
            trim.Parameters.AddWithValue("$n", noteId);
            trim.Parameters.AddWithValue("$cap", HistoryCap);
            trim.ExecuteNonQuery();
            return true;
        }

        /// <summary>Makes a version the note's current text again. The text being replaced is
        /// kept as a version first, so a restore is itself restorable. False when the version
        /// does not exist or belongs to another note.</summary>
        public static bool RestoreVersion(long noteId, long versionId)
        {
            if (_db == null || IsReadOnly) return false;
            using (var chk = _db.CreateCommand())
            {
                chk.CommandText = "SELECT count(*) FROM note_history WHERE id = $v AND note_id = $n";
                chk.Parameters.AddWithValue("$v", versionId);
                chk.Parameters.AddWithValue("$n", noteId);
                if ((long)chk.ExecuteScalar()! == 0) return false;
            }
            // Keeping the current state can prune the selected oldest version at the cap.
            if (LoadVersion(versionId) is not { } selected) return false;
            Snapshot(noteId, force: true);
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET title = $t, format = $f, content = $c, plain = $p, modified = $m WHERE id = $n";
            cmd.Parameters.AddWithValue("$t", selected.Title);
            cmd.Parameters.AddWithValue("$f", selected.Format);
            cmd.Parameters.AddWithValue("$c", (object?)selected.Content ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$p", selected.Plain);
            cmd.Parameters.AddWithValue("$m", Ts(DateTime.Now));
            cmd.Parameters.AddWithValue("$n", noteId);
            bool restored = cmd.ExecuteNonQuery() > 0;
            SweepAttachments(null);   // the snapshot above may have pruned the oldest version
            return restored;
        }

        /// <summary>Markdown notes whose content is still raw source rather than a XamlPackage,
        /// as (id, content). Filtered in SQL on the package signature so a database with nothing
        /// to migrate costs one indexless scan of a small column and reads no blobs at all.</summary>
        public static List<(long Id, byte[] Content)> ListRawMarkdownBlobs()
        {
            var rows = new List<(long, byte[])>();
            if (_db == null) return rows;
            using var cmd = _db.CreateCommand();
            cmd.CommandText =
                "SELECT id, content FROM notes WHERE format = 1 AND content IS NOT NULL " +
                "AND length(content) > 0 AND substr(content, 1, 4) <> x'504B0304'";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                if (r.GetValue(1) is byte[] b && b.Length > 0) rows.Add((r.GetInt64(0), b));
            return rows;
        }

        /// <summary>Rewrites content ONLY, in one transaction. Title, plain text and the modified
        /// stamp are deliberately left alone: this is a storage change, not an edit, and bumping
        /// modified would reorder the sidebar and change which note the app opens into.</summary>
        public static void RewriteContents(IEnumerable<(long Id, byte[] Content)> updates)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            foreach (var (id, content) in updates)
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET content = $c WHERE id = $id";
                cmd.Parameters.AddWithValue("$c", content);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        // ---- SketchPad payloads (BACKLOG: SketchPad) ----
        // A sketch shows in the note as a flattened image (rides the content XamlPackage); its
        // editable strokes live here, keyed by note id and the image's ordinal in document order.
        // The note format strips any marker we put on the image, so ordinal is the link: the save
        // and load walks see the same images in the same order, so ord N is the same image both
        // times. Rewritten whole on every note save.

        /// <summary>Replaces the note's sketch rows with the given ordinal -> ISF payload set.</summary>
        public static void SaveSketches(long noteId, IReadOnlyDictionary<int, byte[]> byOrdinal)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            SaveSketches(noteId, byOrdinal, tx);
            tx.Commit();
        }

        private static void SaveSketches(long noteId, IReadOnlyDictionary<int, byte[]> byOrdinal, SqliteTransaction transaction)
        {
            if (_db == null || IsReadOnly) return;
            using (var del = _db.CreateCommand())
            {
                del.Transaction = transaction;
                del.CommandText = "DELETE FROM sketches WHERE note_id = $id";
                del.Parameters.AddWithValue("$id", noteId);
                del.ExecuteNonQuery();
            }
            foreach (var kv in byOrdinal)
            {
                using var ins = _db.CreateCommand();
                ins.Transaction = transaction;
                ins.CommandText = "INSERT INTO sketches(note_id, ord, payload) VALUES ($id, $o, $p)";
                ins.Parameters.AddWithValue("$id", noteId);
                ins.Parameters.AddWithValue("$o", kv.Key);
                ins.Parameters.AddWithValue("$p", kv.Value);
                ins.ExecuteNonQuery();
            }
        }

        /// <summary>The note's sketch payloads as ordinal -> ISF bytes (empty when none).</summary>
        public static Dictionary<int, byte[]> LoadSketches(long noteId)
        {
            var map = new Dictionary<int, byte[]>();
            if (_db == null) return map;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT ord, payload FROM sketches WHERE note_id = $id";
            cmd.Parameters.AddWithValue("$id", noteId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                map[(int)r.GetInt64(0)] = (byte[])r.GetValue(1);
            return map;
        }

        // ---- Embedded dictation recordings ----
        // Same shape as the sketch payloads above: replace-all per note, keyed by ordinal, so a
        // save is one delete plus n inserts and the note's own content blob stays small.

        /// <summary>Stores a recording against a note and returns the ordinal it was given. The WAV
        /// is compressed to FLAC on the way in (AudioCodec) - losslessly, so editing it later costs
        /// nothing, and roughly halving what the database carries.</summary>
        public static int AddRecording(long noteId, byte[] wav, int durationMs)
        {
            if (_db == null || IsReadOnly || wav.Length == 0) return -1;
            byte[] payload = AudioCodec.ForStorage(wav);
            int ord;
            using (var max = _db.CreateCommand())
            {
                max.CommandText = "SELECT IFNULL(MAX(ord), -1) + 1 FROM recordings WHERE note_id = $id";
                max.Parameters.AddWithValue("$id", noteId);
                ord = Convert.ToInt32(max.ExecuteScalar());
            }
            using var ins = _db.CreateCommand();
            ins.CommandText = "INSERT INTO recordings(note_id, ord, payload, duration) VALUES ($id, $o, $p, $d)";
            ins.Parameters.AddWithValue("$id", noteId);
            ins.Parameters.AddWithValue("$o", ord);
            ins.Parameters.AddWithValue("$p", payload);
            ins.Parameters.AddWithValue("$d", durationMs);
            ins.ExecuteNonQuery();
            return ord;
        }

        /// <summary>Points a stored note's recording at an edited take, for a recording re-embedded
        /// from the pad after its note was closed. The previous take is kept as a version first.
        /// False when the note does not contain that recording.</summary>
        internal static bool ReplaceRecordingMarker(long noteId, string oldHash, Attachment replacement)
        {
            if (_db == null || IsReadOnly) return false;
            if (LoadContent(noteId) is not { } content ||
                Attachments.ReplaceMarker(content,
                    Attachments.Marker(AttachmentKind.Recording, oldHash),
                    Attachments.Marker(AttachmentKind.Recording, replacement.Hash)) is not { } rewritten)
                return false;
            using var tx = _db.BeginTransaction();
            PutAttachments(new[] { replacement }, tx);
            Snapshot(noteId, force: true, tx);
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET content = $c, modified = $m WHERE id = $id";
                cmd.Parameters.AddWithValue("$c", rewritten);
                cmd.Parameters.AddWithValue("$m", Ts(DateTime.Now));
                cmd.Parameters.AddWithValue("$id", noteId);
                cmd.ExecuteNonQuery();
            }
            SweepAttachments(tx);
            tx.Commit();
            return true;
        }

        /// <summary>One recording as 16-bit PCM WAV, whatever it is stored as, or null if that
        /// ordinal has none. Callers only ever see PCM - that is what keeps the waveform, the
        /// slicing and waveOut playback unaware of the storage format.</summary>
        public static byte[]? LoadRecording(long noteId, int ord) =>
            AudioCodec.ToPcm(LoadRecordingRaw(noteId, ord));

        /// <summary>The stored bytes exactly as they are, for export - sharing a recording should
        /// hand over the FLAC rather than an inflated WAV re-created from it.</summary>
        public static byte[]? LoadRecordingRaw(long noteId, int ord)
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT payload FROM recordings WHERE note_id = $id AND ord = $o";
            cmd.Parameters.AddWithValue("$id", noteId);
            cmd.Parameters.AddWithValue("$o", ord);
            return cmd.ExecuteScalar() is byte[] b && b.Length > 0 ? b : null;
        }

        /// <summary>Ordinal -> duration in ms, for labeling the playback chips.</summary>
        public static Dictionary<int, int> LoadRecordingIndex(long noteId)
        {
            var map = new Dictionary<int, int>();
            if (_db == null) return map;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT ord, duration FROM recordings WHERE note_id = $id";
            cmd.Parameters.AddWithValue("$id", noteId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) map[(int)r.GetInt64(0)] = (int)r.GetInt64(1);
            return map;
        }

        /// <summary>The recordings from before 1.6.0 that a note has beside it, in their order. An empty one is left out.</summary>
        internal static List<Attachment> LoadOldRecordings(long noteId)
        {
            var found = new List<Attachment>();
            foreach (var old in LoadRecordingIndex(noteId).OrderBy(r => r.Key))
                if (LoadRecordingRaw(noteId, old.Key) is { } raw) found.Add(new Attachment(AttachmentKind.Recording, raw, old.Value));
            return found;
        }

        /// <summary>Copies a note's recording payloads and ordinals to a new note.</summary>
        public static void CopyRecordings(long sourceNoteId, long targetNoteId)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT INTO recordings(note_id, ord, payload, duration) " +
                              "SELECT $target, ord, payload, duration FROM recordings WHERE note_id = $source";
            cmd.Parameters.AddWithValue("$target", targetNoteId);
            cmd.Parameters.AddWithValue("$source", sourceNoteId);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Drops every recording for a note. Called when the note itself is deleted, so
        /// audio cannot outlive its note and quietly keep the database large.</summary>
        public static void DeleteRecordings(long noteId)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM recordings WHERE note_id = $id";
            cmd.Parameters.AddWithValue("$id", noteId);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Backdates a note (demo mode only - fabricated screenshot data needs a
        /// lived-in sidebar). Normal saves always stamp DateTime.Now.</summary>
        public static void SetTimestamps(long id, DateTime created, DateTime modified)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET created = $c, modified = $m WHERE id = $id";
            cmd.Parameters.AddWithValue("$c", Ts(created));
            cmd.Parameters.AddWithValue("$m", Ts(modified));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static void Delete(long id)
        {
            if (_db == null || IsReadOnly) return;
            MarkDeletedByHand(id, null);
            using var cmd = _db.CreateCommand();
            // Deliberately does NOT drop sketches or recordings. Delete is undoable - RestoreRow
            // re-inserts the row verbatim by the same id - and the payload tables are keyed on that
            // id, so clearing them here would restore a note with its sketches and audio gone.
            // The cost is that a note deleted and never undone leaves its payloads behind; that is
            // pre-existing behavior for sketches, and DeleteRecordings exists for a future purge.
            cmd.CommandText = "DELETE FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Full row snapshot for undo (delete). Captured before Delete; RestoreRow
        /// re-inserts it verbatim - same id, content, tags, group, order, and timestamps - so
        /// Ctrl+Z brings the note back exactly (the FTS trigger re-indexes it on insert).</summary>
        public sealed class NoteRow
        {
            public long Id;
            public string Title = "";
            public byte[]? Content;
            public string Plain = "";
            public string Tags = "";
            public string Notebook = "";
            public string TitleColor = "";
            public bool SpellCheck;
            public bool SyntaxHighlight;
            public int Format;
            internal byte[]? CopyAttachmentFingerprint;
            public int SortOrder;
            public string Created = "";
            public string Modified = "";
            public int CaretPos;      // reading position (1.1.4): restored with the row so
            public double ScrollPos;  // an undone delete reopens where the note was left
            public bool Pinned;       // 1.3.1
            public string Deleted = "";   // 1.3.1: '' = live, else the trash timestamp
        }

        /// <summary>Undoes creation without permanently removing changes made to the copy.</summary>
        public static void RemoveCreatedCopy(long id, NoteRow original)
        {
            if (original == null || original.Id != id) throw new ArgumentException("The original copy must match the note.", nameof(original));
            var current = CaptureRow(id);
            if (current == null || current.Created != original.Created) return;
            bool untouched = current.Modified == original.Modified && ListHistory(id).Count == 0 &&
                current.Title == original.Title && current.Plain == original.Plain &&
                (current.Content ?? Array.Empty<byte>()).SequenceEqual(original.Content ?? Array.Empty<byte>()) &&
                current.Tags == original.Tags && current.Notebook == original.Notebook &&
                current.TitleColor == original.TitleColor && current.SpellCheck == original.SpellCheck &&
                current.SyntaxHighlight == original.SyntaxHighlight && current.Format == original.Format &&
                original.CopyAttachmentFingerprint != null && current.CopyAttachmentFingerprint != null &&
                current.CopyAttachmentFingerprint.SequenceEqual(original.CopyAttachmentFingerprint) &&
                current.Pinned == original.Pinned && current.Deleted == original.Deleted;
            if (untouched) DeleteForever(id);
            else Trash(id);
        }

        public static NoteRow? CaptureRow(long id)
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT id, title, notebook, tags, created, modified, plain, content, title_color, spellcheck, sort_order, caret_pos, scroll_pos, syntax, pinned, deleted, format " +
                              "FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            var row = new NoteRow
            {
                Id         = r.GetInt64(0),
                Title      = r.IsDBNull(1) ? "" : r.GetString(1),
                Notebook   = r.IsDBNull(2) ? "" : r.GetString(2),
                Tags       = r.IsDBNull(3) ? "" : r.GetString(3),
                Created    = r.IsDBNull(4) ? "" : r.GetString(4),
                Modified   = r.IsDBNull(5) ? "" : r.GetString(5),
                Plain      = r.IsDBNull(6) ? "" : r.GetString(6),
                Content    = r[7] is byte[] b && b.Length > 0 ? b : null,
                TitleColor = r.IsDBNull(8) ? "" : r.GetString(8),
                SpellCheck = !r.IsDBNull(9) && r.GetInt64(9) != 0,
                SortOrder  = r.IsDBNull(10) ? 0 : (int)r.GetInt64(10),
                // Positions come from note_positions below; these columns are the pre-1.7.0 copy.
                SyntaxHighlight = !r.IsDBNull(13) && r.GetInt64(13) != 0,
                Pinned     = !r.IsDBNull(14) && r.GetInt64(14) != 0,
                Deleted    = r.IsDBNull(15) ? "" : r.GetString(15),
                Format     = r.IsDBNull(16) ? 0 : (int)r.GetInt64(16),
            };
            r.Close();
            (row.CaretPos, row.ScrollPos) = GetNotePosition(id);
            row.CopyAttachmentFingerprint = CaptureCopyAttachmentFingerprint(id);
            return row;
        }

        private static byte[] CaptureCopyAttachmentFingerprint(long id)
        {
            using var hash = System.Security.Cryptography.SHA256.Create();
            using var stream = new System.Security.Cryptography.CryptoStream(Stream.Null, hash, System.Security.Cryptography.CryptoStreamMode.Write);
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = "SELECT 1 AS kind, ord, payload, 0 AS duration FROM sketches WHERE note_id = $id " +
                "UNION ALL SELECT 2, ord, payload, duration FROM recordings WHERE note_id = $id ORDER BY kind, ord";
            cmd.Parameters.AddWithValue("$id", id);
            using var rows = cmd.ExecuteReader();
            while (rows.Read())
            {
                writer.Write(rows.GetInt64(0)); writer.Write(rows.GetInt64(1)); writer.Write(rows.GetInt64(3));
                var payload = (byte[])rows.GetValue(2);
                writer.Write(payload.Length); writer.Write(payload);
            }
            writer.Flush();
            stream.FlushFinalBlock();
            return hash.Hash!;
        }

        public static void RestoreRow(NoteRow n)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT INTO notes(id, title, notebook, tags, created, modified, plain, content, title_color, spellcheck, sort_order, caret_pos, scroll_pos, syntax, pinned, deleted, format) " +
                              "VALUES($id, $t, $nb, $tg, $cr, $md, $pl, $ct, $tc, $sp, $so, $cp, $scp, $sy, $pn, $dl, $fm)";
            cmd.Parameters.AddWithValue("$fm", n.Format);
            cmd.Parameters.AddWithValue("$pn", n.Pinned ? 1 : 0);
            cmd.Parameters.AddWithValue("$dl", n.Deleted);
            cmd.Parameters.AddWithValue("$id", n.Id);
            cmd.Parameters.AddWithValue("$t", n.Title);
            cmd.Parameters.AddWithValue("$nb", n.Notebook);
            cmd.Parameters.AddWithValue("$tg", n.Tags);
            cmd.Parameters.AddWithValue("$cr", n.Created);
            cmd.Parameters.AddWithValue("$md", n.Modified);
            cmd.Parameters.AddWithValue("$pl", n.Plain);
            cmd.Parameters.AddWithValue("$ct", (object?)n.Content ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$tc", n.TitleColor);
            cmd.Parameters.AddWithValue("$sp", n.SpellCheck ? 1 : 0);
            cmd.Parameters.AddWithValue("$so", n.SortOrder);
            cmd.Parameters.AddWithValue("$cp", n.CaretPos);
            cmd.Parameters.AddWithValue("$scp", n.ScrollPos);
            cmd.Parameters.AddWithValue("$sy", n.SyntaxHighlight ? 1 : 0);
            cmd.ExecuteNonQuery();
            _lastIssuedNoteId = Math.Max(_lastIssuedNoteId, n.Id);
            if (n.CaretPos != 0 || n.ScrollPos != 0) SetNotePosition(n.Id, n.CaretPos, n.ScrollPos);
        }

        /// <summary>Cross-note replace (#14): writes new content and plain text for a set of
        /// notes in ONE transaction, so a global replace either lands whole or not at all.
        /// Titles are deliberately untouched - replace works on note bodies.</summary>
        public static void UpdateContents(IEnumerable<(long Id, byte[] Content, string Plain)> updates)
        {
            if (_db == null || IsReadOnly) return;
            string now = Ts(DateTime.Now);
            var list = updates.ToList();
            using var tx = _db.BeginTransaction();
            // A replace touches many notes at once, so every one keeps its text, and those versions
            // ride in the same transaction: a replace that fails leaves no stray version behind.
            foreach (var (id, _, _) in list) Snapshot(id, force: true, tx);
            foreach (var (id, content, plain) in list)
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET content = $c, plain = $p, modified = $m WHERE id = $id";
                cmd.Parameters.AddWithValue("$c", content);
                cmd.Parameters.AddWithValue("$p", plain);
                cmd.Parameters.AddWithValue("$m", now);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            SweepAttachments(tx);   // the snapshots may have pruned the only version holding a payload
            tx.Commit();
        }

        /// <summary>Undo for a replace that may sit on the undo stack for a while: puts the captured
        /// rows back only when every note still holds exactly what the replace wrote. If any was
        /// edited since, nothing is written and the result is false, so the undo can never wipe
        /// out later work. Check and write share one transaction.</summary>
        public static bool RestoreContentsIfUnchanged(IEnumerable<NoteRow> rows, IEnumerable<(long Id, byte[] Content)> written)
        {
            if (_db == null || IsReadOnly) return false;
            using var tx = _db.BeginTransaction();
            foreach (var (id, content) in written)
            {
                using var check = _db.CreateCommand();
                check.Transaction = tx;
                check.CommandText = "SELECT content FROM notes WHERE id = $id";
                check.Parameters.AddWithValue("$id", id);
                if (check.ExecuteScalar() is not byte[] now || !now.AsSpan().SequenceEqual(content)) return false;
            }
            foreach (var n in rows)
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET content = $c, plain = $p, modified = $m WHERE id = $id";
                cmd.Parameters.AddWithValue("$c", (object?)n.Content ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$p", n.Plain);
                cmd.Parameters.AddWithValue("$m", n.Modified);
                cmd.Parameters.AddWithValue("$id", n.Id);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
            return true;
        }

        /// <summary>The undo half of <see cref="UpdateContents"/>: puts captured rows' content,
        /// plain text and modified stamps back, again in one transaction.</summary>
        public static void RestoreContents(IEnumerable<NoteRow> rows)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            foreach (var n in rows)
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET content = $c, plain = $p, modified = $m WHERE id = $id";
                cmd.Parameters.AddWithValue("$c", (object?)n.Content ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$p", n.Plain);
                cmd.Parameters.AddWithValue("$m", n.Modified);
                cmd.Parameters.AddWithValue("$id", n.Id);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>Remembers the reading position (caret offset + editor scroll) so the
        /// note reopens where the user left off instead of at the top (1.1.1).</summary>
        public static void SetNotePosition(long id, int caret, double scroll)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = TableExists("note_positions")
                ? "INSERT OR REPLACE INTO note_positions(note_id, caret, scroll) VALUES($id, $c, $s)"
                : "UPDATE notes SET caret_pos = $c, scroll_pos = $s WHERE id = $id";
            cmd.Parameters.AddWithValue("$c", caret);
            cmd.Parameters.AddWithValue("$s", scroll);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static (int Caret, double Scroll) GetNotePosition(long id)
        {
            if (_db == null) return (0, 0);
            using var cmd = _db.CreateCommand();
            // A read-only open never builds the schema, so a notepad no 1.7.0 copy has written
            // has no note_positions yet: read the old columns there (slow, but correct and rare).
            cmd.CommandText = TableExists("note_positions")
                ? "SELECT caret, scroll FROM note_positions WHERE note_id = $id"
                : "SELECT caret_pos, scroll_pos FROM notes WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return (0, 0);
            return (r.IsDBNull(0) ? 0 : (int)r.GetInt64(0), r.IsDBNull(1) ? 0 : r.GetDouble(1));
        }

        /// <summary>Sets the sidebar/title display color ("#RRGGBB"; "" = theme default).</summary>
        public static void SetTitleColor(long id, string color)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET title_color = $c WHERE id = $id";
            cmd.Parameters.AddWithValue("$c", color);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Persists the per-note spell check toggle.</summary>
        public static void SetSpellCheck(long id, bool on)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET spellcheck = $s WHERE id = $id";
            cmd.Parameters.AddWithValue("$s", on ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        // ── Wikilinks ────────────────────────────────────────────────────────────────────
        //
        // The note_links table is a CACHE of what the notes say, rebuilt from the text on save.
        // It is never the source of truth - deleting it and re-saving every note would reproduce
        // it exactly - which is why nothing here needs a migration and an older build that has
        // never heard of it simply leaves it stale until this one saves the note again.

        /// <summary>Replaces one note's outgoing links. Called from the save path with whatever
        /// WikiLinks.Parse found, so an edit that removes a link removes the edge.</summary>
        public static void SetLinks(long src, IEnumerable<string> targets)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            SetLinks(src, targets, tx);
            tx.Commit();
        }

        private static void SetLinks(long src, IEnumerable<string> targets, SqliteTransaction tx)
        {
            if (_db == null || IsReadOnly) return;
            using (var del = _db.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM note_links WHERE src = $s";
                del.Parameters.AddWithValue("$s", src);
                del.ExecuteNonQuery();
            }
            foreach (string t in targets)
            {
                string target = (t ?? "").Trim();
                if (target.Length == 0) continue;
                using var ins = _db.CreateCommand();
                ins.Transaction = tx;
                // OR IGNORE, not a uniqueness check: two spellings that differ only by case are
                // the same edge to the NOCASE index but distinct to the primary key.
                ins.CommandText = "INSERT OR IGNORE INTO note_links(src, target) VALUES ($s, $t)";
                ins.Parameters.AddWithValue("$s", src);
                ins.Parameters.AddWithValue("$t", target);
                ins.ExecuteNonQuery();
            }
        }

        /// <summary>Distinct outgoing targets, including links whose notes do not exist yet.</summary>
        public static List<(long Id, string Title)> OutgoingLinks(long source)
        {
            var list = new List<(long, string)>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            // Targets resolve through the title index, across case in every script (TitleIndex).
            cmd.CommandText = "SELECT l.target FROM note_links l " +
                "JOIN notes s ON s.id = l.src WHERE l.src = $s AND s.deleted = '' ORDER BY l.target COLLATE NOCASE";
            cmd.Parameters.AddWithValue("$s", source);
            using var r = cmd.ExecuteReader();
            var titles = TitleIndex();
            while (r.Read())
            {
                string target = r.GetString(0);
                list.Add((titles.TryGetValue(TextFold.Fold(target), out long id) ? id : -1, target));
            }
            return list;
        }

        // ---- Title index (KN-P07) ----
        // Folded live title -> the oldest note carrying it, for resolving wikilinks. Comparing with
        // COLLATE KNFOLD in SQL folds every title in the notebook on every lookup, which made the
        // backlinks strip refresh slowly on each save of a large notebook. Rebuilt only when a title
        // may have changed: a TEMP trigger counts this connection's changes, and SQLite's
        // data_version moves when any other connection writes. Every save writes the title, so the
        // trigger looks whether it's another one.
        private static Dictionary<string, long>? _titleIndex;
        private static (long Changes, long DataVersion) _titleIndexKey;

        private const string TitleIndexSql = @"
CREATE TEMP TABLE IF NOT EXISTS kn_title_changes(n INTEGER NOT NULL);
INSERT INTO kn_title_changes(n) SELECT 0 WHERE NOT EXISTS (SELECT 1 FROM kn_title_changes);
CREATE TEMP TRIGGER IF NOT EXISTS kn_titles_ai AFTER INSERT ON main.notes BEGIN UPDATE kn_title_changes SET n = n + 1; END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_titles_ad AFTER DELETE ON main.notes BEGIN UPDATE kn_title_changes SET n = n + 1; END;
CREATE TEMP TRIGGER IF NOT EXISTS kn_titles_au AFTER UPDATE OF title, deleted ON main.notes WHEN old.title IS NOT new.title OR old.deleted IS NOT new.deleted
BEGIN UPDATE kn_title_changes SET n = n + 1; END;";

        /// <summary>Moves with every write to what the notes list and the row of linked notes show, except a note's place.
        /// While it stands still, both are up to date.</summary>
        internal static ListMark ListMarkNow()
        {
            var (here, elsewhere) = _db == null ? default : Changes("kn_list_changes");
            return new(_timesClosed, here, elsewhere);
        }

        internal readonly record struct ListMark(int Notepad, long WrittenHere, long WrittenElsewhere);

        private static int _timesClosed;

        private static readonly string ListMarkSql =
            "CREATE TEMP TABLE IF NOT EXISTS kn_list_changes(n INTEGER NOT NULL);" +
            "INSERT INTO kn_list_changes(n) SELECT 0 WHERE NOT EXISTS (SELECT 1 FROM kn_list_changes);" +
            string.Concat(from table in new[] { "notes", "note_links", "groups", "tags" }
                          from write in new[] { "INSERT", "UPDATE", "DELETE" }
                          select $"CREATE TEMP TRIGGER IF NOT EXISTS kn_list_{table}_{write} AFTER {write} ON main.{table} BEGIN UPDATE kn_list_changes SET n = n + 1; END;");

        /// <summary>What a TEMP counter has counted on this connection, and SQLite's number for the writes of all others.</summary>
        private static (long Changes, long DataVersion) Changes(string counter)
        {
            long changes = 0;
            try
            {
                using var c = _db!.CreateCommand();
                c.CommandText = $"SELECT n FROM temp.{counter}";
                changes = c.ExecuteScalar() is long n ? n : 0;
            }
            catch (SqliteException) { /* a read-only open without the TEMP table: data_version still covers it */ }
            using var v = _db!.CreateCommand();
            v.CommandText = "PRAGMA data_version";
            return (changes, (long)v.ExecuteScalar()!);
        }

        private static Dictionary<string, long> TitleIndex()
        {
            var now = Changes("kn_title_changes");
            if (_titleIndex != null && _titleIndexKey == now) return _titleIndex;

            var index = new Dictionary<string, long>(StringComparer.Ordinal);
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "SELECT id, title FROM notes WHERE deleted = '' ORDER BY id";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    string key = TextFold.Fold(r.IsDBNull(1) ? "" : r.GetString(1));
                    if (!index.ContainsKey(key)) index[key] = r.GetInt64(0);
                }
            }
            _titleIndex = index;
            _titleIndexKey = now;
            return index;
        }

        /// <summary>Notes that link TO the given note, by its title. The backlinks panel.</summary>
        public static List<(long Id, string Title)> Backlinks(string title)
        {
            var list = new List<(long, string)>();
            if (_db == null || string.IsNullOrWhiteSpace(title)) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText =
                // COALESCE, because the title may belong to NO note: rename propagation asks for
                // the OLD title's backlinks after the rename has already saved, and a ghost title
                // has linkers before the note exists at all. Without it the self-exclusion
                // compares n.id <> NULL, which is never true, and every backlink disappears the
                // moment the title has no owner - which silently disabled both callers.
                "SELECT n.id, n.title FROM note_links l JOIN notes n ON n.id = l.src " +
                "WHERE l.target = $t COLLATE KNFOLD AND n.deleted = '' " +
                "  AND n.id <> COALESCE((SELECT id FROM notes WHERE title = $t COLLATE KNFOLD AND deleted = '' LIMIT 1), -1) " +
                "ORDER BY n.title COLLATE NOCASE";
            cmd.Parameters.AddWithValue("$t", title);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1)));
            return list;
        }

        /// <summary>Notes that SAY this title without linking it. The other half of a backlinks
        /// panel: forward links you wrote and backlinks you were told about are both explicit,
        /// while this is the connection that already exists in the text and nobody has made yet.
        ///
        /// Cheap because the plain-text shadow column is already there for search - this is one
        /// LIKE against it, minus everything that already links, minus the note itself. A note
        /// linking the title is excluded by the note_links subquery, which is also why a mention
        /// that IS inside [[brackets]] does not show up here.</summary>
        public static List<(long Id, string Title)> UnlinkedMentions(string title, int cap = 20)
        {
            var list = new List<(long, string)>();
            if (_db == null || string.IsNullOrWhiteSpace(title)) return list;
            // A one or two character title matches almost everything; the noise would drown the
            // signal and the query would scan the whole database to produce it.
            if (title.Trim().Length < 3) return list;

            using var cmd = _db.CreateCommand();
            cmd.CommandText =
                "SELECT id, title FROM notes " +
                $"WHERE instr(COALESCE((SELECT f.plain_fold FROM note_fold f WHERE f.id = notes.id AND f.modified = {TextFold.StampSql("notes.modified")}), " +
                "kn_fold(plain)), $q) > 0 AND deleted = '' " +
                "  AND title <> $t COLLATE KNFOLD " +
                "  AND id NOT IN (SELECT src FROM note_links WHERE target = $t COLLATE KNFOLD) " +
                "ORDER BY modified DESC LIMIT $n";
            cmd.Parameters.AddWithValue("$q", TextFold.Fold(title.Trim()));
            cmd.Parameters.AddWithValue("$t", title.Trim());
            cmd.Parameters.AddWithValue("$n", cap);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1)));
            return list;
        }

        /// <summary>Resolves a link target to a note id, or -1 when nothing carries that title.
        /// Case-insensitive, and the OLDEST match wins so a duplicate title cannot make an
        /// existing link start pointing somewhere new.</summary>
        public static long ResolveTitle(string title)
        {
            if (_db == null || string.IsNullOrWhiteSpace(title)) return -1;
            return TitleIndex().TryGetValue(TextFold.Fold(title.Trim()), out long id) ? id : -1;
        }

        /// <summary>Every edge in the database, resolved where possible: the graph's input.
        /// DstId is -1 for a link whose target does not exist yet, which the graph draws as a
        /// ghost rather than dropping - an unwritten note you keep linking to is a signal.</summary>
        public static List<(long SrcId, long DstId, string Target)> AllLinks()
        {
            var list = new List<(long, long, string)>();
            if (_db == null) return list;
            // Targets are resolved here, through one dictionary of folded titles, not with a SQL
            // join on COLLATE KNFOLD: a custom collation cannot use an index, so that join compared
            // every link with every title and took ten minutes on 50,000 notes. The oldest note
            // wins a shared title, the same rule as ResolveTitle.
            var byTitle = TitleIndex();
            using var cmd = _db.CreateCommand();
            // A trashed note neither links out nor can be linked to: its outbound edges drop with
            // the inner join on the source, and a target it owned becomes a ghost again until it
            // is restored (only live titles are in the dictionary).
            cmd.CommandText = "SELECT l.src, l.target FROM note_links l JOIN notes s ON s.id = l.src AND s.deleted = ''";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                string target = r.IsDBNull(1) ? "" : r.GetString(1);
                list.Add((r.GetInt64(0), byTitle.TryGetValue(TextFold.Fold(target), out long id) ? id : -1, target));
            }
            return list;
        }

        /// <summary>Titles matching a prefix, for the [[ autocomplete.</summary>
        public static List<(long Id, string Title)> TitlesStartingWith(string prefix, int cap = 12)
        {
            var list = new List<(long, string)>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = string.IsNullOrWhiteSpace(prefix)
                ? "SELECT id, title FROM notes WHERE title <> '' AND deleted = '' ORDER BY modified DESC LIMIT $n"
                : "SELECT id, title FROM notes WHERE instr(kn_fold(title), $p) > 0 AND title <> '' AND deleted = '' " +
                  "ORDER BY length(title), title COLLATE NOCASE LIMIT $n";
            if (!string.IsNullOrWhiteSpace(prefix))
                cmd.Parameters.AddWithValue("$p", TextFold.Fold(prefix.Trim()));
            cmd.Parameters.AddWithValue("$n", cap);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1)));
            return list;
        }

        /// <summary>Persists the per-note syntax highlighting toggle. Deliberately does NOT
        /// touch modified: highlighting is a view of the text, so turning it on must not make
        /// the note look edited or reorder a time-sorted sidebar.</summary>
        public static void SetSyntaxHighlight(long id, bool on)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET syntax = $s WHERE id = $id";
            cmd.Parameters.AddWithValue("$s", on ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        // ---- Graph layouts ----
        //
        // Where the graph view's nodes sit, saved under a name. Like note_links this is a view
        // of the notes rather than the notes themselves, so losing it costs an arrangement and
        // never any content - which is why nothing here migrates and an older build simply
        // ignores the table.

        /// <summary>One node's saved position. Locked means the layout pins it and a re-run of
        /// the force simulation must leave it where the user put it.</summary>
        public readonly struct GraphNodePos(long noteId, double x, double y, bool locked)
        {
            public readonly long NoteId = noteId;
            public readonly double X = x, Y = y;
            public readonly bool Locked = locked;
        }

        /// <summary>Writes one layout, replacing whatever that name held. A layout is a snapshot
        /// of the whole canvas, not a set of edits merged into an existing one, so the name's rows
        /// are dropped and rewritten inside a single transaction - a half-written arrangement
        /// would place some nodes from this save and the rest from the last one.
        /// name "" is the remembered last layout; any other name is a user-named arrangement.</summary>
        public static void SaveGraphLayout(string name, IEnumerable<GraphNodePos> rows)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            using (var del = _db.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM graph_layouts WHERE name = $n";
                del.Parameters.AddWithValue("$n", name ?? "");
                del.ExecuteNonQuery();
            }
            foreach (var p in rows)
            {
                using var ins = _db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT OR REPLACE INTO graph_layouts(name, note_id, x, y, locked) " +
                                  "VALUES ($n, $id, $x, $y, $l)";
                ins.Parameters.AddWithValue("$n", name ?? "");
                ins.Parameters.AddWithValue("$id", p.NoteId);
                ins.Parameters.AddWithValue("$x", p.X);
                ins.Parameters.AddWithValue("$y", p.Y);
                ins.Parameters.AddWithValue("$l", p.Locked ? 1 : 0);
                ins.ExecuteNonQuery();
            }
            // Sweep positions whose note is gone, across every layout. This cannot live in
            // Delete: that delete is undoable - RestoreRow re-inserts the row verbatim by the
            // same id - so dropping the note's coordinates there would bring the note back with
            // its place in every saved arrangement lost. Saving a layout is the moment the user
            // has settled on an arrangement, and by then an undo is long past.
            using (var sweep = _db.CreateCommand())
            {
                sweep.Transaction = tx;
                sweep.CommandText = "DELETE FROM graph_layouts WHERE note_id NOT IN (SELECT id FROM notes)";
                sweep.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>One layout's positions, empty when that name has none. Joined against notes
        /// so a row left by a note deleted since the save cannot resurrect that note as a node.</summary>
        public static List<GraphNodePos> LoadGraphLayout(string name)
        {
            var list = new List<GraphNodePos>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText =
                "SELECT g.note_id, g.x, g.y, g.locked FROM graph_layouts g " +
                "JOIN notes n ON n.id = g.note_id WHERE g.name = $n";
            cmd.Parameters.AddWithValue("$n", name ?? "");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new GraphNodePos(r.GetInt64(0), r.GetDouble(1), r.GetDouble(2), r.GetInt64(3) != 0));
            return list;
        }

        /// <summary>The user-named layouts, for the graph's load menu. The "" layout is the
        /// remembered last arrangement rather than something the user saved, so it is never
        /// listed as a choice.</summary>
        public static List<string> ListGraphLayouts()
        {
            var list = new List<string>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT DISTINCT name FROM graph_layouts WHERE name <> '' " +
                              "ORDER BY name COLLATE NOCASE";
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(r.IsDBNull(0) ? "" : r.GetString(0));
            return list;
        }

        public static void DeleteGraphLayout(string name)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM graph_layouts WHERE name = $n";
            cmd.Parameters.AddWithValue("$n", name ?? "");
            cmd.ExecuteNonQuery();
        }

        /// <summary>True when a layout of that name exists, for the overwrite prompt. Matches
        /// case-insensitively, because that is what saving under the name would collide with.</summary>
        public static bool GraphLayoutExists(string name)
        {
            if (_db == null) return false;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM graph_layouts WHERE name = $n";
            cmd.Parameters.AddWithValue("$n", name ?? "");
            return (long)cmd.ExecuteScalar()! > 0;
        }

        // ---- Tags (per-database definitions; assignment is the notes.tags CSV, which
        //      the FTS triggers already index, so tag search/filter costs nothing) ----

        public static List<(string Name, string Color)> ListTags()
        {
            var list = new List<(string, string)>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT name, color FROM tags ORDER BY rowid";
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetString(0), r.GetString(1)));
            return list;
        }

        /// <summary>Adds a tag definition; an existing name (case-insensitive) wins.</summary>
        public static void AddTag(string name, string color)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO tags(name, color) VALUES ($n, $c)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.ExecuteNonQuery();
        }

        public static void SetTagColor(string name, string color)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE tags SET color = $c WHERE name = $n";
            cmd.Parameters.AddWithValue("$c", color);
            cmd.Parameters.AddWithValue("$n", name);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Renames a tag definition and rewrites it inside every note's CSV.</summary>
        public static void RenameTag(string oldName, string newName)
        {
            if (_db == null || IsReadOnly) return;
            // One transaction for the definition and every note: a failed note write must not
            // leave a library where the definition and the notes disagree.
            using var tx = _db.BeginTransaction();
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE tags SET name = $new WHERE name = $old";
                cmd.Parameters.AddWithValue("$new", newName);
                cmd.Parameters.AddWithValue("$old", oldName);
                cmd.ExecuteNonQuery();
            }
            RewriteTagInNotes(oldName, newName, tx);
            tx.Commit();
        }

        /// <summary>Deletes a tag definition and removes it from every note's CSV.</summary>
        public static void DeleteTag(string name)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();   // all or nothing, as RenameTag
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM tags WHERE name = $n";
                cmd.Parameters.AddWithValue("$n", name);
                cmd.ExecuteNonQuery();
            }
            RewriteTagInNotes(name, null, tx);
            tx.Commit();
        }

        // ---- Custom order + groups (#4) ----
        // Manual order is one GLOBAL sort_order sequence; a group's internal order is just
        // that sequence filtered, so moving notes between groups never renumbers per-group.
        // Group definitions (order + collapsed state) live in the groups table; assignment
        // is the existing notes.notebook column.

        /// <summary>Renumbers the whole custom order in one transaction (reorder drops
        /// and the first-use seeding both rewrite every row; note counts are small).</summary>
        public static void SetNoteOrders(IEnumerable<(long Id, int Order)> orders)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            foreach (var (id, order) in orders)
            {
                using var cmd = _db!.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET sort_order = $o WHERE id = $id";
                cmd.Parameters.AddWithValue("$o", order);
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>Assigns a note to a group ("" = ungrouped).</summary>
        public static void SetNoteGroup(long id, string group)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET notebook = $g WHERE id = $id";
            cmd.Parameters.AddWithValue("$g", group);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static List<(string Name, bool Collapsed, string Color)> ListGroups()
        {
            var list = new List<(string, bool, string)>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT name, collapsed, color FROM groups ORDER BY sort_order, rowid";
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetString(0), r.GetInt64(1) != 0, r.IsDBNull(2) ? "" : r.GetString(2)));
            return list;
        }

        /// <summary>Sets a group's sidebar name color ("#RRGGBB"; "" = theme default).</summary>
        public static void SetGroupColor(string name, string color)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE groups SET color = $c WHERE name = $n";
            cmd.Parameters.AddWithValue("$c", color);
            cmd.Parameters.AddWithValue("$n", name);
            cmd.ExecuteNonQuery();
        }

        // ---- Subgroups (1.1.0): groups.name is a full PATH, groups.parent is the parent's
        //      path ("" = top level). GroupSep joins a parent path to a child's leaf name.
        //      Kept out of band (, an ASCII unit separator) so it can never collide
        //      with a name the user types.

        /// <summary>Path separator between a parent group path and a child's leaf name.</summary>
        public const string GroupSep = "";

        /// <summary>Parent path of a group path ("" for a top-level group).</summary>
        public static string GroupParentOf(string path)
        {
            int i = path.LastIndexOf(GroupSep, StringComparison.Ordinal);
            return i < 0 ? "" : path[..i];
        }

        /// <summary>Leaf name of a group path (the part after the last separator).</summary>
        public static string GroupNameOf(string path)
        {
            int i = path.LastIndexOf(GroupSep, StringComparison.Ordinal);
            return i < 0 ? path : path[(i + GroupSep.Length)..];
        }

        /// <summary>Joins a parent path and a leaf name into a child group path.</summary>
        public static string GroupPath(string parent, string leaf) =>
            string.IsNullOrEmpty(parent) ? leaf : parent + GroupSep + leaf;

        /// <summary>Adds a group definition; an existing path (case-insensitive) wins. A top-level
        /// group passes parent = "" (path == name); a subgroup passes its parent's full path, and
        /// its own path already carries that parent (see GroupPath). atTop (the default for user
        /// creation) lands it above its existing siblings - one below the current minimum sort_order
        /// for that parent; atTop = false appends it last (demo builds its tree that way).</summary>
        public static void AddGroup(string path, string parent = "", bool atTop = true)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            string order = atTop
                ? "(SELECT COALESCE(MIN(sort_order), 0) - 1 FROM groups WHERE parent = $p)"
                : "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM groups)";
            cmd.CommandText = "INSERT OR IGNORE INTO groups(name, parent, sort_order) VALUES ($n, $p, " + order + ")";
            cmd.Parameters.AddWithValue("$n", path);
            cmd.Parameters.AddWithValue("$p", parent);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Lists every group as (Path, Parent, Collapsed, Color) in sidebar order.
        /// The caller assembles the tree from Parent; ListGroups() stays for flat callers.</summary>
        public static List<(string Path, string Parent, bool Collapsed, string Color)> ListGroupTree()
        {
            var list = new List<(string, string, bool, string)>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT name, parent, collapsed, color FROM groups ORDER BY sort_order, rowid";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add((r.GetString(0), r.IsDBNull(1) ? "" : r.GetString(1),
                          r.GetInt64(2) != 0, r.IsDBNull(3) ? "" : r.GetString(3)));
            return list;
        }

        /// <summary>Renames a group's LEAF, keeping its place in the tree, and repaths the
        /// whole branch (the group, every descendant group, and every member note) so the
        /// new name flows down. The caller checks the new leaf does not clash with a sibling.</summary>
        public static void RenameGroup(string oldPath, string newLeaf)
        {
            if (_db == null || IsReadOnly) return;
            string newPath = GroupPath(GroupParentOf(oldPath), newLeaf);
            if (string.Equals(oldPath, newPath, StringComparison.Ordinal)) return;
            RepathBranch(oldPath, newPath);
        }

        /// <summary>Moves a whole group branch from oldPath to newPath in one transaction:
        /// the group row (name + parent), every descendant group (path prefix + parent prefix
        /// swapped), and every member note's notebook. Shared by rename and drag-to-renest.</summary>
        private static void RepathBranch(string oldPath, string newPath)
        {
            string likeDesc = EscapeLike(oldPath + GroupSep) + "%";   // descendants: path starts with oldPath + sep
            using var tx = _db!.BeginTransaction();

            // 1. The group itself: its new leaf/parent are exactly newPath.
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE groups SET name = $np, parent = $npar WHERE name = $op";
                cmd.Parameters.AddWithValue("$np", newPath);
                cmd.Parameters.AddWithValue("$npar", GroupParentOf(newPath));
                cmd.Parameters.AddWithValue("$op", oldPath);
                cmd.ExecuteNonQuery();
            }
            // 2. Descendant groups: swap the oldPath prefix for newPath in both name and parent.
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
UPDATE groups SET
    name   = $np || substr(name,   length($op) + 1),
    parent = $np || substr(parent, length($op) + 1)
WHERE name LIKE $like ESCAPE '\'";
                cmd.Parameters.AddWithValue("$np", newPath);
                cmd.Parameters.AddWithValue("$op", oldPath);
                cmd.Parameters.AddWithValue("$like", likeDesc);
                cmd.ExecuteNonQuery();
            }
            // 3. Member notes of the group and of every descendant.
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
UPDATE notes SET notebook = $np || substr(notebook, length($op) + 1)
WHERE notebook = $op OR notebook LIKE $like ESCAPE '\'";
                cmd.Parameters.AddWithValue("$np", newPath);
                cmd.Parameters.AddWithValue("$op", oldPath);
                cmd.Parameters.AddWithValue("$like", likeDesc);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>Deletes a group and its whole subtree; member notes (of the group and
        /// every descendant) are kept and become ungrouped.</summary>
        public static void DeleteGroup(string path)
        {
            if (_db == null || IsReadOnly) return;
            string likeDesc = EscapeLike(path + GroupSep) + "%";
            using var tx = _db.BeginTransaction();
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE notes SET notebook = '' WHERE notebook = $p OR notebook LIKE $like ESCAPE '\\'";
                cmd.Parameters.AddWithValue("$p", path);
                cmd.Parameters.AddWithValue("$like", likeDesc);
                cmd.ExecuteNonQuery();
            }
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM groups WHERE name = $p OR name LIKE $like ESCAPE '\\'";
                cmd.Parameters.AddWithValue("$p", path);
                cmd.Parameters.AddWithValue("$like", likeDesc);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>Escapes LIKE wildcards in a literal prefix (used with ESCAPE '\').</summary>
        private static string EscapeLike(string s) =>
            s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

        public static void SetGroupCollapsed(string name, bool collapsed)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE groups SET collapsed = $c WHERE name = $n";
            cmd.Parameters.AddWithValue("$c", collapsed ? 1 : 0);
            cmd.Parameters.AddWithValue("$n", name);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Writes sort_order for a set of group paths in one transaction.</summary>
        public static void SetGroupOrders(IEnumerable<(string Path, int Order)> orders)
        {
            if (_db == null || IsReadOnly) return;
            using var tx = _db.BeginTransaction();
            foreach (var o in orders)
            {
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE groups SET sort_order = $o WHERE name = $p";
                cmd.Parameters.AddWithValue("$o", o.Order);
                cmd.Parameters.AddWithValue("$p", o.Path);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        /// <summary>Drag-to-reorder / re-nest a group (1.1.0). Re-parents the branch (newParent
        /// "" = top level) when the parent changes, then orders it among its new siblings before
        /// beforePath (null = last), and renumbers every group's sort_order by a pre-order tree
        /// walk so sibling order is stable. Returns false (no change) when the move is invalid:
        /// onto itself, into its own subtree, or onto a sibling leaf that already exists.</summary>
        public static bool MoveGroup(string path, string newParent, string? beforePath)
        {
            if (_db == null || IsReadOnly) return false;
            // Into itself or its own descendant would orphan the branch.
            if (string.Equals(path, newParent, StringComparison.OrdinalIgnoreCase)) return false;
            if (newParent.StartsWith(path + GroupSep, StringComparison.OrdinalIgnoreCase)) return false;
            // Dropped before itself: it stays where it is, not at the end of its siblings.
            if (string.Equals(path, beforePath, StringComparison.OrdinalIgnoreCase)) return false;

            string leaf = GroupNameOf(path);
            string curParent = GroupParentOf(path);
            if (!string.Equals(newParent, curParent, StringComparison.OrdinalIgnoreCase))
            {
                // A different sibling already using this leaf would collide on the NOCASE key.
                bool clash = ListGroupTree().Any(x =>
                    string.Equals(x.Parent, newParent, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(GroupNameOf(x.Path), leaf, StringComparison.OrdinalIgnoreCase));
                if (clash) return false;
                string newPath = GroupPath(newParent, leaf);
                RepathBranch(path, newPath);
                if (string.Equals(beforePath, path, StringComparison.OrdinalIgnoreCase)) beforePath = newPath;
                path = newPath;
            }

            // Reorder within newParent's children, then renumber the whole tree pre-order so
            // every sibling group gets a stable, contiguous sort_order.
            var byParent = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in ListGroupTree())
            {
                if (!byParent.TryGetValue(g.Parent, out var lst)) { lst = []; byParent[g.Parent] = lst; }
                lst.Add(g.Path);
            }
            if (byParent.TryGetValue(newParent, out var sibs))
            {
                sibs.Remove(path);
                int idx = beforePath == null ? -1
                    : sibs.FindIndex(p => string.Equals(p, beforePath, StringComparison.OrdinalIgnoreCase));
                if (idx < 0) sibs.Add(path); else sibs.Insert(idx, path);
            }

            var order = new List<(string, int)>();
            int n = 0;
            void Walk(string parent)
            {
                if (!byParent.TryGetValue(parent, out var kids)) return;
                foreach (var p in kids) { order.Add((p, ++n)); Walk(p); }
            }
            Walk("");
            SetGroupOrders(order);
            return true;
        }

        public static void SetNoteTags(long id, string tags)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "UPDATE notes SET tags = $t WHERE id = $id";
            cmd.Parameters.AddWithValue("$t", tags);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Shared CSV parser for notes.tags ("a, b" style; commas are stripped
        /// from tag names at entry, so a plain split is safe).</summary>
        public static string[] SplitTags(string tags) =>
            [.. tags.Split([','], StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim()).Where(t => t.Length > 0)];

        // Renames (newName != null) or removes (null) one tag inside every note's CSV.
        // C#-side rewrite on purpose: CSV surgery in SQL is fragile, and note counts
        // are small. The FTS triggers keep the index in sync on each UPDATE.
        private static void RewriteTagInNotes(string name, string? newName, SqliteTransaction tx)
        {
            var rows = new List<(long Id, string Tags)>();
            using (var cmd = _db!.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT id, tags FROM notes WHERE tags <> ''";
                using var r = cmd.ExecuteReader();
                while (r.Read()) rows.Add((r.GetInt64(0), r.GetString(1)));
            }
            foreach (var (id, tags) in rows)
            {
                bool hit = false;
                var outParts = new List<string>();
                foreach (var p in SplitTags(tags))
                {
                    if (string.Equals(p, name, StringComparison.OrdinalIgnoreCase))
                    {
                        hit = true;
                        if (newName != null && !outParts.Contains(newName, StringComparer.OrdinalIgnoreCase))
                            outParts.Add(newName);
                    }
                    else outParts.Add(p);
                }
                if (!hit) continue;
                using var update = _db.CreateCommand();
                update.Transaction = tx;
                update.CommandText = "UPDATE notes SET tags = $t WHERE id = $id";
                update.Parameters.AddWithValue("$t", string.Join(", ", outParts));
                update.Parameters.AddWithValue("$id", id);
                update.ExecuteNonQuery();
            }
        }

        // ---- Password (SQLCipher) ----

        /// <summary>
        /// Sets, changes, or removes (null/empty) the database password by rewriting the file
        /// through sqlcipher_export with the new key, then reopening. The caller has already
        /// proven knowledge of the current password by having the db open.
        /// </summary>
        public static void SetPassword(string? newPassword)
            => SetPassword(newPassword, File.Replace);

        /// <summary>Changes the password using the supplied filesystem replacement operation.</summary>
        public static void SetPassword(string? newPassword, Action<string, string, string> replaceFile)
            => SetPassword(newPassword, replaceFile, File.Delete);

        /// <summary>Changes the password using supplied replacement and owned restoration-copy deletion operations.</summary>
        public static void SetPassword(string? newPassword, Action<string, string, string> replaceFile, Action<string> deleteRestorationCopy)
        {
            if (replaceFile == null) throw new ArgumentNullException(nameof(replaceFile));
            if (deleteRestorationCopy == null) throw new ArgumentNullException(nameof(deleteRestorationCopy));
            if (_db == null) throw new InvalidOperationException("database not open");
            if (IsReadOnly) throw new InvalidOperationException("database is open read-only");
            if (string.IsNullOrEmpty(newPassword)) newPassword = null;
            // A backup still reading the file would keep it from being replaced, and end up with the old password.
            BackupService.Stop();

            string? oldPassword = _password;   // Close() clears it; kept for rollback
            long reservedNoteId = _lastIssuedNoteId;   // organizational undo survives a password change
            DatabaseIdBeforeRekey = DatabaseId;
            string tmp = DbPath + ".rekey";
            if (File.Exists(tmp)) File.Delete(tmp);

            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "ATTACH DATABASE $file AS rekeyed KEY $key";
                cmd.Parameters.AddWithValue("$file", tmp);
                cmd.Parameters.AddWithValue("$key", newPassword ?? "");
                cmd.ExecuteNonQuery();
            }
            // The staged copy is detached and, on failure, removed whatever happens: left
            // attached, it kept the .rekey file open and every retry in this session failed
            // to delete it. The original database is untouched until the swap below.
            bool exported = false;
            try
            {
                Exec("SELECT sqlcipher_export('rekeyed')");
                // On the staged copy, so the id changes only if the swap below goes through.
                Exec($"UPDATE rekeyed.kn_meta SET value = '{Guid.NewGuid():N}' WHERE key = '{DatabaseIdKey}'");
                exported = true;
            }
            finally
            {
                try { Exec("DETACH DATABASE rekeyed"); } catch { /* not attached */ }
                if (!exported)
                {
                    try { File.Delete(tmp); } catch { /* best effort; the next attempt deletes it first */ }
                    try { File.Delete(tmp + "-journal"); } catch { }
                }
            }
            Close();

            // Pool clearing alone is not always enough (#3): a straggler sqlite3
            // handle kept alive by a finalizer still has the old file mapped, and
            // the swap below then throws "being used by another process" no matter
            // how long we retry. Force finalization so every native handle on both
            // files is truly closed before touching them.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            SqliteConnection.ClearAllPools();

            string bak = DbPath + ".bak";
            try
            {
                ReplaceWithRetry(tmp, DbPath, bak, replaceFile, deleteRestorationCopy);
            }
            catch (Exception swapError)
            {
                // Replacement can fail after moving the original to the backup. Keep both
                // complete copies until the old database has actually reopened.
                try
                {
                    RestoreReplacementDestination(DbPath, bak, deleteRestorationCopy);
                    using var existing = new FileStream(DbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    Open(oldPassword);
                    _lastIssuedNoteId = Math.Max(_lastIssuedNoteId, reservedNoteId);
                }
                catch (Exception recoveryError)
                {
                    throw new IOException("The database could not reopen after the password change failed. Recovery files were kept. Backup: " + bak
                        + ". Staged: " + tmp + ". Swap: " + swapError.Message + " Recovery: " + recoveryError.Message,
                        new AggregateException(swapError, recoveryError));
                }
                try { File.Delete(tmp); } catch { /* best effort */ }
                throw;
            }
            string? oldId = DatabaseIdBeforeRekey;
            Open(newPassword);
            _lastIssuedNoteId = Math.Max(_lastIssuedNoteId, reservedNoteId);
            if (oldId != null && DatabaseId != null) Rekeyed?.Invoke(oldId, DatabaseId);
            File.Delete(bak);   // only once the rewritten db opened cleanly
        }

        /// <summary>File.Replace with backoff retries. Antivirus and indexer scans of the
        /// freshly written rekey file cause transient sharing violations on the swap
        /// (issue #3); waiting a moment and retrying beats failing the password change.
        /// If Replace never succeeds, falls back to a plain move-based swap - Replace
        /// needs simultaneous exclusive access to all three paths, while the moves need
        /// one file at a time and restore the original if the second move fails.</summary>
        private static void ReplaceWithRetry(string source, string dest, string backup, Action<string, string, string> replaceFile, Action<string> deleteRestorationCopy)
        {
            for (int attempt = 1; attempt <= 8; attempt++)
            {
                try { replaceFile(source, dest, backup); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    RestoreReplacementDestination(dest, backup, deleteRestorationCopy);
                    System.Threading.Thread.Sleep(150 * attempt);   // ~150ms .. 1.2s
                }
            }
            RestoreReplacementDestination(dest, backup, deleteRestorationCopy);
            if (File.Exists(backup)) File.Delete(backup);   // the original is present at dest
            File.Move(dest, backup);
            try { File.Move(source, dest); }
            catch
            {
                File.Move(backup, dest);   // put the original back; caller reports the error
                throw;
            }
        }

        private static void RestoreReplacementDestination(string destination, string backup, Action<string> deleteRestorationCopy)
        {
            if (File.Exists(destination)) return;
            if (!File.Exists(backup)) throw new IOException("The original database is unavailable. Recovery files were kept.");
            string restored = destination + ".restore-" + Guid.NewGuid().ToString("N");
            using var input = new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.Read);
            bool ownsRestored = false;
            try
            {
                using (var output = new FileStream(restored, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsRestored = true;
                    input.CopyTo(output);
                    output.Flush(flushToDisk: true);
                }
                File.Move(restored, destination);
                ownsRestored = false;
            }
            catch (Exception recoveryError)
            {
                if (ownsRestored)
                {
                    try { deleteRestorationCopy(restored); }
                    catch (Exception cleanupError)
                    {
                        throw new IOException("The temporary database restoration copy could not be removed. Retained: " + restored,
                            new AggregateException(recoveryError, cleanupError));
                    }
                }
                throw;
            }
        }

        // ---- Backups (1.3.1, BackupService.cs) ----

        /// <summary>Copies the open database to destPath through SQLite's backup API, so the
        /// copy is consistent even while notes are being edited. The destination is keyed with
        /// the same password, which makes the copy open exactly like the original.</summary>
        public static void BackupTo(string destPath)
        {
            if (_db == null) throw new InvalidOperationException("database not open");
            if (File.Exists(destPath)) File.Delete(destPath);
            var csb = new SqliteConnectionStringBuilder { DataSource = destPath };
            if (_password != null) csb.Password = _password;
            try
            {
                using var dest = new SqliteConnection(csb.ConnectionString);
                dest.Open();
                _db.BackupDatabase(dest);
            }
            finally { SqliteConnection.ClearAllPools(); }   // release the destination file handle
        }

        /// <summary>The open database's file and key, taken on the UI thread so a worker can open
        /// its own connection to the file instead of sharing the live one.</summary>
        public readonly record struct BackupSource(string Path, string? Password);

        public static BackupSource? CaptureBackupSource() => _db == null ? null : new BackupSource(DbPath, _password);

        /// <summary>Copies a database to destPath through its own connection to the file, never the
        /// shared one, so it is safe off the UI thread while the store keeps working or closes. The
        /// copy is keyed with the same password, like BackupTo. It goes in small steps
        /// (VaultSnapshot.Copy), so a save in between doesn't wait for all of it, and it can be stopped.
        /// A writer holding the file for its commit makes SQLite answer busy without waiting, so the
        /// copy starts over a moment later.</summary>
        public static void BackupFrom(BackupSource source, string destPath, System.Threading.CancellationToken stop = default)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                try { CopyFrom(source, destPath, stop); return; }
                catch (SqliteException ex) when ((ex.SqliteErrorCode == 5 || ex.SqliteErrorCode == 6) && clock.Elapsed < TimeSpan.FromSeconds(30))
                {
                    System.Threading.Thread.Sleep(20);
                }
            }
        }

        private static void CopyFrom(BackupSource source, string destPath, System.Threading.CancellationToken stop)
        {
            if (File.Exists(destPath)) File.Delete(destPath);
            var from = new SqliteConnectionStringBuilder { DataSource = source.Path, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
            var to = new SqliteConnectionStringBuilder { DataSource = destPath, Pooling = false };
            if (!string.IsNullOrEmpty(source.Password)) { from.Password = source.Password; to.Password = source.Password; }
            using var reader = new SqliteConnection(from.ConnectionString);
            using var dest = new SqliteConnection(to.ConnectionString);
            reader.Open();
            dest.Open();
            using var copy = SQLitePCL.raw.sqlite3_backup_init(dest.Handle!, "main", reader.Handle!, "main");
            VaultSnapshot.Copy(copy, () => { }, stop, TimeSpan.FromMinutes(30));
        }

        // ---- Folder import (1.6.0, Services/FolderImporter.cs) ----
        // import_sources remembers which file, at which content hash, became which note, so
        // importing the same folder again skips what already came in. It is created on first use
        // rather than in the schema: a notepad that never imports never has it.

        private const string ImportSourcesSql =
            "CREATE TABLE IF NOT EXISTS import_sources(source TEXT NOT NULL, hash TEXT NOT NULL, note_id INTEGER NOT NULL, PRIMARY KEY(source, hash)) WITHOUT ROWID";

        /// <summary>What the folder import preview compares against: imported sources whose note is
        /// still live, folded titles of live notes, and every group path.</summary>
        internal static ImportState ImportState()
        {
            var sources = new HashSet<string>(StringComparer.Ordinal);
            var titles = new HashSet<string>(StringComparer.Ordinal);
            var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_db == null) return new ImportState(sources, titles, groups);
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'import_sources'";
                if ((long)cmd.ExecuteScalar()! > 0)
                {
                    cmd.CommandText = "SELECT s.source, s.hash FROM import_sources s JOIN notes n ON n.id = s.note_id WHERE n.deleted = ''";
                    using var r = cmd.ExecuteReader();
                    while (r.Read()) sources.Add(r.GetString(0) + "|" + r.GetString(1));
                }
            }
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "SELECT title, notebook FROM notes WHERE deleted = ''";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    titles.Add(TextFold.Fold((r.IsDBNull(0) ? "" : r.GetString(0)).Trim()));
                    if (!r.IsDBNull(1) && r.GetString(1).Length > 0) groups.Add(r.GetString(1));
                }
            }
            foreach (var group in ListGroups()) groups.Add(group.Name);
            return new ImportState(sources, titles, groups);
        }

        /// <summary>The live note a file at this content became, or null. Opening the same file
        /// again from Explorer opens that note instead of making a copy.</summary>
        internal static long? ImportedNoteFor(string source, string hash)
        {
            if (_db == null) return null;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'import_sources'";
            if ((long)cmd.ExecuteScalar()! == 0) return null;
            cmd.CommandText = "SELECT s.note_id FROM import_sources s JOIN notes n ON n.id = s.note_id WHERE s.source = $s AND s.hash = $h AND n.deleted = ''";
            cmd.Parameters.AddWithValue("$s", source);
            cmd.Parameters.AddWithValue("$h", hash);
            return cmd.ExecuteScalar() is long id ? id : null;
        }

        /// <summary>Writes prepared notes, their groups, tags, payloads and links in ONE transaction:
        /// a failure part way leaves the notepad exactly as it was. Returns the new ids in order.</summary>
        internal static List<long> ImportBatch(IReadOnlyList<PreparedImport> notes, object? expectedSession = null)
        {
            if (_db == null || IsReadOnly) throw new InvalidOperationException("The database is not writable.");
            if (expectedSession != null && !ReferenceEquals(expectedSession, OpenSession))
                throw new InvalidOperationException("The import belongs to a database session that has closed.");
            var ids = new List<long>();
            var db = _db;
            using var tx = db.BeginTransaction();
            SqliteCommand Command(string sql)
            {
                var cmd = db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                return cmd;
            }
            using (var create = Command(ImportSourcesSql)) create.ExecuteNonQuery();

            // Every level of every group path, parents first, appended after the existing groups.
            foreach (string path in notes.Select(n => n.Group).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string[] parts = path.Split([GroupSep], StringSplitOptions.None);
                for (int depth = 1; depth <= parts.Length; depth++)
                {
                    using var group = Command("INSERT OR IGNORE INTO groups(name, parent, sort_order) VALUES ($n, $p, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM groups))");
                    group.Parameters.AddWithValue("$n", string.Join(GroupSep, parts.Take(depth)));
                    group.Parameters.AddWithValue("$p", string.Join(GroupSep, parts.Take(depth - 1)));
                    group.ExecuteNonQuery();
                }
            }
            foreach (string tag in notes.SelectMany(n => n.Tags).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var add = Command("INSERT OR IGNORE INTO tags(name, color) VALUES ($n, '')");
                add.Parameters.AddWithValue("$n", tag);
                add.ExecuteNonQuery();
            }
            PutAttachments(notes.SelectMany(n => n.Attachments), tx);

            foreach (var note in notes)
            {
                using (var insert = Command(
                    "INSERT INTO notes(id, title, notebook, tags, created, modified, content, plain, title_color, format, pinned, sort_order) " +
                    "VALUES ($id, $t, $g, $tags, $c, $m, $content, $plain, $color, $f, $pin, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes)); " +
                    "SELECT last_insert_rowid()"))
                {
                    insert.Parameters.AddWithValue("$id", AllocateNoteId(tx));
                    insert.Parameters.AddWithValue("$t", note.Title);
                    insert.Parameters.AddWithValue("$g", note.Group);
                    insert.Parameters.AddWithValue("$tags", string.Join(", ", note.Tags));
                    insert.Parameters.AddWithValue("$c", Ts(note.Created));
                    insert.Parameters.AddWithValue("$m", Ts(note.Modified));
                    insert.Parameters.AddWithValue("$content", note.Content);
                    insert.Parameters.AddWithValue("$plain", note.Plain);
                    insert.Parameters.AddWithValue("$color", note.Color);
                    insert.Parameters.AddWithValue("$f", note.Format);
                    insert.Parameters.AddWithValue("$pin", note.Pinned ? 1 : 0);
                    ids.Add((long)insert.ExecuteScalar()!);
                }
                SetLinks(ids[ids.Count - 1], note.Links, tx);
                using var source = Command("INSERT OR REPLACE INTO import_sources(source, hash, note_id) VALUES ($s, $h, $id)");
                source.Parameters.AddWithValue("$s", note.SourceKey);
                source.Parameters.AddWithValue("$h", note.SourceHash);
                source.Parameters.AddWithValue("$id", ids[ids.Count - 1]);
                source.ExecuteNonQuery();
            }
            tx.Commit();
            return ids;
        }

        // ---- Saved searches (1.6.0, KN-P06) ----
        // Kept in the notepad, so they are encrypted with it and travel with its backups. The table
        // is made on first save.

        public static List<(string Name, string Query)> ListSavedSearches()
        {
            var list = new List<(string, string)>();
            if (_db == null) return list;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'saved_searches'";
            if ((long)cmd.ExecuteScalar()! == 0) return list;
            cmd.CommandText = "SELECT name, query FROM saved_searches ORDER BY name COLLATE NOCASE";
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetString(0), r.GetString(1)));
            return list;
        }

        /// <summary>Saves a search under a name; the same name (any case) is replaced.</summary>
        public static void SaveSearch(string name, string query)
        {
            if (_db == null || IsReadOnly) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "CREATE TABLE IF NOT EXISTS saved_searches(name TEXT PRIMARY KEY COLLATE NOCASE, query TEXT NOT NULL);" +
                              "INSERT INTO saved_searches(name, query) VALUES ($n, $q) " +
                              "ON CONFLICT(name) DO UPDATE SET name = excluded.name, query = excluded.query";
            cmd.Parameters.AddWithValue("$n", name.Trim());
            cmd.Parameters.AddWithValue("$q", query.Trim());
            cmd.ExecuteNonQuery();
        }

        public static void DeleteSavedSearch(string name)
        {
            if (_db == null || IsReadOnly || ListSavedSearches().Count == 0) return;
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "DELETE FROM saved_searches WHERE name = $n";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.ExecuteNonQuery();
        }

        /// <summary>Captures the source identity on the UI thread. Snapshot copying runs on the
        /// export worker, without reading changing settings or sharing the live connection.</summary>
        internal static Func<System.Threading.CancellationToken, VaultSource> CaptureVaultSource()
        {
            if (_db == null) throw new InvalidOperationException("database not open");
            var origin = new BackupSource(DbPath, _password);
            string? identity = DatabaseId;
            object session = _db;
            return cancellation => VaultSnapshot.Capture(origin, identity, session, cancellation);
        }

        internal static VaultSource OpenVaultSource() => CaptureVaultSource()(System.Threading.CancellationToken.None);

        internal sealed class VaultSource : IVaultSource, IDisposable
        {
            private readonly SqliteConnection _conn;
            internal string SnapshotFolder { get; }
            public IReadOnlyList<NoteRecord> Notes { get; }

            internal VaultSource(SqliteConnection conn, string folder)
            {
                _conn = conn;
                SnapshotFolder = folder;
                using var cmd = _conn.CreateCommand();
                cmd.CommandText = "SELECT id, title, notebook, tags, created, modified, plain, " +
                    "title_color, spellcheck, sort_order, format, syntax, pinned, deleted " +
                    "FROM notes WHERE deleted = '' ORDER BY created DESC, id DESC";
                Notes = ReadList<NoteRecord>(cmd);
            }

            public byte[]? LoadContent(long id)
            {
                using var cmd = _conn.CreateCommand();
                cmd.CommandText = "SELECT content FROM notes WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", id);
                using var reader = cmd.ExecuteReader();
                if (!reader.Read()) throw new IOException("The exported note is unavailable in the snapshot.");
                return reader.GetValue(0) as byte[];
            }

            public Attachment? GetAttachment(string hash)
            {
                using var cmd = _conn.CreateCommand();
                cmd.CommandText = "SELECT kind, payload, duration FROM attachments WHERE hash = $h";
                cmd.Parameters.AddWithValue("$h", hash);
                using var r = cmd.ExecuteReader();
                if (!r.Read()) return null;
                var found = new Attachment((AttachmentKind)r.GetInt64(0), (byte[])r.GetValue(1), (int)r.GetInt64(2));
                if (found.Hash != hash) return null;
                if (found.Kind == AttachmentKind.Recording) found.Transcript = TranscriptIn(_conn, hash);
                return found;
            }

            public void Dispose()
            {
                _conn.Dispose();
                VaultSnapshot.TryRemove(SnapshotFolder);
            }
        }

        /// <summary>Checks a copy BackupTo just wrote, with the open database's key (BackupService).</summary>
        public static void VerifyBackupCopy(string path) => BackupService.VerifyCopy(path, _password);

        public readonly record struct StoreCensus(int Notes, int Attachments);

        /// <summary>The open database's note (trash included) and attachment counts, which Test
        /// restore sets beside what a backup holds.</summary>
        public static StoreCensus Census()
        {
            if (_db == null) throw new InvalidOperationException("database not open");
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT (SELECT count(*) FROM notes), (SELECT count(*) FROM attachments)";
            using var reader = cmd.ExecuteReader();
            reader.Read();
            return new StoreCensus(reader.GetInt32(0), reader.GetInt32(1));
        }

        // ---- Sharing (.knote export / .knote and .kndb import) ----
        // A .knote is just a KillerNotes database containing one note, optionally
        // SQLCipher-encrypted with a share password - the same engine opens both.

        /// <summary>Writes a single note to destPath as a .knote. An existing file there is replaced
        /// only once the new one is complete (AtomicFile), so a failed export keeps it.</summary>
        public static void ExportNote(long id, string destPath, string? password)
        {
            if (_db == null) throw new InvalidOperationException("database not open");
            if (string.Equals(Path.GetFullPath(destPath), Path.GetFullPath(DbPath), StringComparison.OrdinalIgnoreCase))
                throw new IOException("A note cannot be exported over the open database.");
            if (GetNote<NoteRecord>(id) == null) throw new InvalidOperationException("note not found");
            AtomicFile.Write(destPath, staged => WriteKnote(id, staged, password));
        }

        private static void WriteKnote(long id, string destPath, string? password)
        {
            var csb = new SqliteConnectionStringBuilder { DataSource = destPath, Pooling = false };
            if (!string.IsNullOrEmpty(password)) csb.Password = password;
            try
            {
                using var dest = new SqliteConnection(csb.ConnectionString);
                dest.Open();
                using (var schema = dest.CreateCommand())
                {
                    schema.CommandText = SchemaSql + TranscriptsSql;
                    schema.ExecuteNonQuery();
                }

                using var read = _db!.CreateCommand();
                read.CommandText =
                    "SELECT title, notebook, tags, created, modified, content, plain, title_color, spellcheck, format, syntax " +
                    "FROM notes WHERE id = $id";
                read.Parameters.AddWithValue("$id", id);
                using var r = read.ExecuteReader();
                if (!r.Read()) throw new InvalidOperationException("note not found");

                using var ins = dest.CreateCommand();
                ins.CommandText =
                    "INSERT INTO notes(title, notebook, tags, created, modified, content, plain, title_color, spellcheck, format, syntax) " +
                    "VALUES ($t, $n, $g, $c, $m, $b, $p, $tc, $sc, $fmt, $sy)";
                ins.Parameters.AddWithValue("$t", r.GetString(0));
                ins.Parameters.AddWithValue("$n", r.GetString(1));
                ins.Parameters.AddWithValue("$g", r.GetString(2));
                ins.Parameters.AddWithValue("$c", r.GetString(3));
                ins.Parameters.AddWithValue("$m", r.GetString(4));
                ins.Parameters.AddWithValue("$b", r.GetValue(5));   // blob or DBNull
                ins.Parameters.AddWithValue("$p", r.GetString(6));
                ins.Parameters.AddWithValue("$tc", r.IsDBNull(7) ? "" : r.GetString(7));
                ins.Parameters.AddWithValue("$sc", r.IsDBNull(8) ? 0 : r.GetInt64(8));
                ins.Parameters.AddWithValue("$fmt", r.IsDBNull(9) ? 0 : r.GetInt64(9));
                ins.Parameters.AddWithValue("$sy", r.IsDBNull(10) ? 0 : r.GetInt64(10));
                ins.ExecuteNonQuery();
                CopyNoteAttachments(_db!, dest, id, LastInsertedId(dest), true, true);
                CopyPayloads(_db!, dest, null, Attachments.MarkersIn(r.GetValue(5) as byte[]));

                // Carry the note's tag definitions (name + color) so its chips keep their
                // colors on the receiving machine; the receiver's own defs win on import.
                foreach (string tag in SplitTags(r.GetString(2)))
                {
                    using var tc2 = _db!.CreateCommand();
                    tc2.CommandText = "SELECT color FROM tags WHERE name = $n";
                    tc2.Parameters.AddWithValue("$n", tag);
                    if (tc2.ExecuteScalar() is string col)
                    {
                        using var ti = dest.CreateCommand();
                        ti.CommandText = "INSERT OR IGNORE INTO tags(name, color) VALUES ($n, $c)";
                        ti.Parameters.AddWithValue("$n", tag);
                        ti.Parameters.AddWithValue("$c", col);
                        ti.ExecuteNonQuery();
                    }
                }
            }
            finally { SqliteConnection.ClearAllPools(); }   // release the dest file handle
        }

        /// <summary>Imports every note from a .knote/.kndb file into the OPEN database.
        /// Throws SqliteException on a wrong password. Returns the count imported.</summary>
        public static int ImportNotes(string sourcePath, string? password)
        {
            if (IsReadOnly) throw new InvalidOperationException("database is open read-only");
            var csb = new SqliteConnectionStringBuilder
            {
                DataSource = sourcePath,
                Mode = SqliteOpenMode.ReadOnly,
            };
            if (!string.IsNullOrEmpty(password)) csb.Password = password;
            try
            {
                using var src = new SqliteConnection(csb.ConnectionString);
                src.Open();

                // Files shared by a 1.0.0 install predate the title_color/spellcheck
                // columns - probe the source schema and substitute defaults, so old
                // .knote/.kndb files import forever.
                var srcCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var pi = src.CreateCommand())
                {
                    pi.CommandText = "PRAGMA table_info(notes)";
                    using var pr = pi.ExecuteReader();
                    while (pr.Read()) srcCols.Add(pr.GetString(1));
                }
                bool extras = srcCols.Contains("title_color") && srcCols.Contains("spellcheck");
                // Files shared before 1.3.0 have no format column, and every note in them is
                // rich text, so a literal 0 is the correct substitute. Probed separately from
                // the pair above because the two additions are generations apart. The value is
                // a column name this code chose, never anything the file supplied.
                string fmtCol = srcCols.Contains("format") ? "format" : "0";
                // Same treatment for the syntax toggle, probed on its own: a file shared by a
                // build between the format column and this one has one but not the other.
                string synCol = srcCols.Contains("syntax") ? "syntax" : "0";
                // A whole-database .kndb from 1.3.1 or later carries its trash; a shared file
                // should hand over the notes the sender can see, not the ones they threw away.
                string live = srcCols.Contains("deleted") ? " WHERE deleted = ''" : "";
                bool hasSketches = HasTable(src, "sketches");
                bool hasRecordings = HasTable(src, "recordings");
                bool hasPayloads = HasTable(src, "attachments");

                using var read = src.CreateCommand();
                read.CommandText = extras
                    ? $"SELECT title, notebook, tags, created, modified, content, plain, title_color, spellcheck, {fmtCol}, {synCol}, id FROM notes{live}"
                    : $"SELECT title, notebook, tags, created, modified, content, plain, '', 0, {fmtCol}, {synCol}, id FROM notes{live}";
                using var r = read.ExecuteReader();
                // All or nothing: a file that fails partway leaves the open database untouched,
                // so a retry does not duplicate the notes that came in before the failure.
                using var tx = _db!.BeginTransaction();
                int count = 0;
                while (r.Read())
                {
                    using var ins = _db!.CreateCommand();
                    ins.Transaction = tx;
                    EnsureGroupPath(r.GetString(1), tx);
                    // sort_order appends (see Create) so imports keep a custom arrangement intact.
                    ins.CommandText =
                        "INSERT INTO notes(id, title, notebook, tags, created, modified, content, plain, title_color, spellcheck, format, syntax, sort_order) " +
                        "VALUES ($id, $t, $n, $g, $c, $m, $b, $p, $tc, $sc, $fmt, $sy, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM notes))";
                    ins.Parameters.AddWithValue("$id", AllocateNoteId(tx));
                    ins.Parameters.AddWithValue("$t", r.GetString(0));
                    ins.Parameters.AddWithValue("$n", r.GetString(1));
                    ins.Parameters.AddWithValue("$g", r.GetString(2));
                    ins.Parameters.AddWithValue("$c", r.GetString(3));
                    ins.Parameters.AddWithValue("$m", r.GetString(4));
                    // Someone else's file: a picture that names a share or web address goes before it is stored.
                    ins.Parameters.AddWithValue("$b", r.GetValue(5) is byte[] content ? PackageCleaner.WithoutOutsideReferences(content) : r.GetValue(5));
                    ins.Parameters.AddWithValue("$p", r.GetString(6));
                    ins.Parameters.AddWithValue("$tc", r.IsDBNull(7) ? "" : r.GetString(7));
                    ins.Parameters.AddWithValue("$sc", r.IsDBNull(8) ? 0 : r.GetInt64(8));
                    ins.Parameters.AddWithValue("$fmt", r.IsDBNull(9) ? 0 : r.GetInt64(9));
                    ins.Parameters.AddWithValue("$sy", r.IsDBNull(10) ? 0 : r.GetInt64(10));
                    ins.ExecuteNonQuery();
                    long newId = LastInsertedId(_db!);
                    CopyNoteAttachments(src, _db!, r.GetInt64(11), newId, hasSketches, hasRecordings, tx);
                    var markers = Attachments.MarkersIn(r.GetValue(5) as byte[]);
                    if (hasPayloads) CopyPayloads(src, _db!, tx, markers);
                    // Index its wikilinks now, as a save would: without this an imported note
                    // had no backlinks or graph edges until it was opened and edited.
                    var labels = SketchLabels(src, r.GetInt64(11), markers, hasPayloads, hasSketches);
                    SetLinks(newId, WikiLinks.Parse(WithoutSketchLabels(r.GetString(6), labels)), tx);
                    count++;
                }

                // Merge tag definitions carried by the shared file (files from before the
                // tags feature have no tags table). Local names win via INSERT OR IGNORE.
                using (var tchk = src.CreateCommand())
                {
                    tchk.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='tags'";
                    if ((long)tchk.ExecuteScalar()! > 0)
                    {
                        var defs = new List<(string N, string C)>();
                        using (var td = src.CreateCommand())
                        {
                            td.CommandText = "SELECT name, color FROM tags";
                            using var tr = td.ExecuteReader();
                            while (tr.Read()) defs.Add((tr.GetString(0), tr.GetString(1)));
                        }
                        foreach (var (n, c) in defs) AddTag(n, c);
                    }
                }
                tx.Commit();
                return count;
            }
            finally { SqliteConnection.ClearAllPools(); }
        }

        private static bool HasTable(SqliteConnection db, string name)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
            cmd.Parameters.AddWithValue("$name", name);
            return (long)cmd.ExecuteScalar()! > 0;
        }

        private static long LastInsertedId(SqliteConnection db)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT last_insert_rowid()";
            return (long)cmd.ExecuteScalar()!;
        }

        /// <summary>Indexes the wikilinks of notes that mention [[...]] but have none recorded:
        /// notes imported before imports indexed links (1.6.0). Cheap when there is nothing to
        /// do: one filtered query over the plain text.</summary>
        /// <summary>Gives every group path a note uses its own group row, parents first (1.7.0).
        /// A path that exists only on notes (imported from another notepad, or left by an older
        /// build) is drawn in the sidebar but was missing from every Group menu, which list the
        /// groups table. Runs on each writable open; with nothing to adopt it is one small query.
        /// The notebook column sits before the content blob, so this never reads note content.</summary>
        private static void AdoptOrphanGroups()
        {
            var paths = new List<string>();
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "SELECT DISTINCT notebook FROM notes WHERE notebook <> '' " +
                                  "AND notebook NOT IN (SELECT name FROM groups)";
                using var r = cmd.ExecuteReader();
                while (r.Read()) paths.Add(r.GetString(0));
            }
            foreach (string path in paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string parent = "";
                foreach (string leaf in path.Split(new[] { GroupSep }, StringSplitOptions.None))
                {
                    string full = parent.Length == 0 ? leaf : parent + GroupSep + leaf;
                    AddGroup(full, parent, atTop: false);   // INSERT OR IGNORE: existing rows stay put
                    parent = full;
                }
            }
        }

        private static void IndexUnlinkedNotes()
        {
            // Once per database: the repair is for notes imported before imports indexed links,
            // and a note whose [[ ]] resolves to nothing would otherwise be re-read every open.
            const string migration = "index-imported-links-1.6.0";
            Exec("CREATE TABLE IF NOT EXISTS kn_migrations(name TEXT PRIMARY KEY)");
            using (var done = _db!.CreateCommand())
            {
                done.CommandText = "SELECT count(*) FROM kn_migrations WHERE name = $n";
                done.Parameters.AddWithValue("$n", migration);
                if ((long)done.ExecuteScalar()! > 0) return;
            }
            IndexUnlinkedNotesOnce();
            using var mark = _db!.CreateCommand();
            mark.CommandText = "INSERT OR IGNORE INTO kn_migrations(name) VALUES ($n)";
            mark.Parameters.AddWithValue("$n", migration);
            mark.ExecuteNonQuery();
        }

        private static void IndexUnlinkedNotesOnce()
        {
            var rows = new List<(long Id, string Plain, byte[]? Content)>();
            using (var cmd = _db!.CreateCommand())
            {
                cmd.CommandText = "SELECT id, plain, content FROM notes WHERE instr(plain, '[[') > 0 " +
                                  "AND id NOT IN (SELECT src FROM note_links)";
                using var r = cmd.ExecuteReader();
                while (r.Read()) rows.Add((r.GetInt64(0), r.GetString(1), r.GetValue(2) as byte[]));
            }
            if (rows.Count == 0) return;
            using var tx = _db.BeginTransaction();
            foreach (var (id, plain, content) in rows)
            {
                var labels = SketchLabels(_db, id, Attachments.MarkersIn(content), hasPayloads: true, hasLegacySketches: true);
                var links = WikiLinks.Parse(WithoutSketchLabels(plain, labels));
                if (links.Count > 0) SetLinks(id, links, tx);
            }
            tx.Commit();
        }

        /// <summary>Re-derives a note's links from its stored text, leaving out the sketch labels a
        /// save appended to it, as the save path does by parsing the body alone. For a note whose
        /// text was swapped underneath it, such as a restored version.</summary>
        internal static void ReindexLinks(long id)
        {
            if (_db == null || IsReadOnly) return;
            string plain;
            byte[]? content;
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = "SELECT plain, content FROM notes WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", id);
                using var r = cmd.ExecuteReader();
                if (!r.Read()) return;
                plain = r.GetString(0);
                content = r.GetValue(1) as byte[];
            }
            var labels = SketchLabels(_db, id, Attachments.MarkersIn(content), hasPayloads: true, hasLegacySketches: true);
            SetLinks(id, WikiLinks.Parse(WithoutSketchLabels(plain, labels)));
        }

        /// <summary>The text labels inside a source note's sketches, one line each: the lines a
        /// save appends to the stored plain text for search (Editor.Sketch.cs).</summary>
        private static List<string> SketchLabels(SqliteConnection src, long noteId, IEnumerable<string> markers,
            bool hasPayloads, bool hasLegacySketches)
        {
            var payloads = new List<byte[]>();
            if (hasPayloads)
                foreach (string hash in markers)
                {
                    using var cmd = src.CreateCommand();
                    cmd.CommandText = "SELECT payload FROM attachments WHERE hash = $h AND kind = 1";
                    cmd.Parameters.AddWithValue("$h", hash);
                    if (cmd.ExecuteScalar() is byte[] p) payloads.Add(p);
                }
            if (payloads.Count == 0 && hasLegacySketches)
            {
                using var cmd = src.CreateCommand();
                cmd.CommandText = "SELECT payload FROM sketches WHERE note_id = $id ORDER BY ord";
                cmd.Parameters.AddWithValue("$id", noteId);
                using var rows = cmd.ExecuteReader();
                while (rows.Read()) if (rows.GetValue(0) is byte[] p) payloads.Add(p);
            }
            var lines = new List<string>();
            foreach (var payload in payloads)
                foreach (var o in SketchData.Deserialize(payload))
                    if (o.Kind == Models.SketchKind.Text && !string.IsNullOrWhiteSpace(o.Text))
                        lines.AddRange(o.Text!.Trim().Split('\n'));
            return lines;
        }

        /// <summary>Stored plain text minus the sketch label lines a save appended to it, so a
        /// [[...]] drawn in a sketch is not taken for a link. Left whole when the tail does not
        /// match those labels exactly.</summary>
        private static string WithoutSketchLabels(string plain, List<string> labels)
        {
            if (labels.Count == 0) return plain;
            var lines = plain.Split('\n');
            if (lines.Length <= labels.Count) return plain;
            var tail = lines.Skip(lines.Length - labels.Count).OrderBy(l => l, StringComparer.Ordinal);
            if (!tail.SequenceEqual(labels.OrderBy(l => l, StringComparer.Ordinal), StringComparer.Ordinal)) return plain;
            return string.Join("\n", lines.Take(lines.Length - labels.Count));
        }

        /// <summary>Copies the named payloads between databases. Content-addressed, so a payload
        /// the target already has is simply kept.</summary>
        private static void CopyPayloads(SqliteConnection source, SqliteConnection target,
            SqliteTransaction? targetTx, IEnumerable<string> hashes)
        {
            foreach (string hash in hashes)
            {
                using var read = source.CreateCommand();
                read.CommandText = "SELECT kind, payload, duration FROM attachments WHERE hash = $h";
                read.Parameters.AddWithValue("$h", hash);
                using var row = read.ExecuteReader();
                if (!row.Read()) continue;
                // A shared file states its own hashes: store a payload only under the hash of its
                // actual bytes, and only as a kind this app writes, so a crafted file can never
                // plant other content under a name a real sketch or recording will use.
                if (row.GetValue(1) is not byte[] bytes || Attachments.HashOf(bytes) != hash ||
                    row.GetInt64(0) is not ((long)AttachmentKind.Sketch or (long)AttachmentKind.Recording)) continue;
                using var insert = target.CreateCommand();
                insert.Transaction = targetTx;
                insert.CommandText = "INSERT OR IGNORE INTO attachments(hash, kind, payload, duration) VALUES ($h, $k, $p, $d)";
                insert.Parameters.AddWithValue("$h", hash);
                insert.Parameters.AddWithValue("$k", row.GetInt64(0));
                insert.Parameters.AddWithValue("$p", row.GetValue(1));
                insert.Parameters.AddWithValue("$d", row.GetInt64(2));
                insert.ExecuteNonQuery();
                if (row.GetInt64(0) == (long)AttachmentKind.Recording) PutTranscript(target, hash, TranscriptIn(source, hash), targetTx);
            }
        }

        private static void CopyNoteAttachments(SqliteConnection source, SqliteConnection target,
            long sourceId, long targetId, bool sketches, bool recordings, SqliteTransaction? targetTx = null)
        {
            if (sketches) Copy(false);
            if (recordings) Copy(true);

            void Copy(bool hasDuration)
            {
                using var read = source.CreateCommand();
                read.CommandText = hasDuration
                    ? "SELECT ord, payload, duration FROM recordings WHERE note_id = $id"
                    : "SELECT ord, payload FROM sketches WHERE note_id = $id";
                read.Parameters.AddWithValue("$id", sourceId);
                using var rows = read.ExecuteReader();
                while (rows.Read())
                {
                    using var insert = target.CreateCommand();
                    insert.Transaction = targetTx;
                    insert.CommandText = hasDuration
                        ? "INSERT INTO recordings(note_id, ord, payload, duration) VALUES ($id, $ord, $payload, $duration)"
                        : "INSERT INTO sketches(note_id, ord, payload) VALUES ($id, $ord, $payload)";
                    insert.Parameters.AddWithValue("$id", targetId);
                    insert.Parameters.AddWithValue("$ord", rows.GetInt64(0));
                    insert.Parameters.AddWithValue("$payload", rows.GetValue(1));
                    if (hasDuration) insert.Parameters.AddWithValue("$duration", rows.GetInt64(2));
                    insert.ExecuteNonQuery();
                }
            }
        }

        // ---- Helpers ----

        private static void EnsureGroupPath(string path, SqliteTransaction transaction)
        {
            if (path.Length == 0) return;
            string parent = "";
            foreach (string leaf in path.Split(new[] { GroupSep }, StringSplitOptions.None))
            {
                string full = GroupPath(parent, leaf);
                using var cmd = _db!.CreateCommand();
                cmd.Transaction = transaction;
                cmd.CommandText = "INSERT OR IGNORE INTO groups(name, parent, sort_order) " +
                                  "VALUES ($n, $p, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM groups))";
                cmd.Parameters.AddWithValue("$n", full);
                cmd.Parameters.AddWithValue("$p", parent);
                cmd.ExecuteNonQuery();
                parent = full;
            }
        }

        // Undo holds note ids until the database closes. SQLite's automatic rowid allocation
        // can reuse a permanently deleted highest id, so reserve ids for the whole session.
        // Reading the current maximum also accounts for RestoreRow's explicit original ids.
        private static long AllocateNoteId(SqliteTransaction? transaction = null)
        {
            long maximum = Math.Max(_lastIssuedNoteId, ReadMaximumNoteId(transaction));
            _lastIssuedNoteId = checked(maximum + 1);
            return _lastIssuedNoteId;
        }

        private static long ReadMaximumNoteId(SqliteTransaction? transaction = null)
        {
            using var cmd = _db!.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT COALESCE(MAX(id), 0) FROM notes";
            return Math.Max(0, (long)cmd.ExecuteScalar()!);
        }

        // The host goes first: the Windows app's SqlCipherBootstrap extracts and preloads the
        // embedded native e_sqlcipher.dll. The static provider (not Batteries_V2.Init) is deliberate: the
        // bundle's dynamic loader probes Assembly.Location, which is empty for Costura
        // in-memory assemblies and throws. Plain DllImport resolves to the preloaded module.
        static NoteStore()
        {
            EngineHost.LoadDatabaseLibrary();
            SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlcipher());
        }

        private static void Exec(string sql)
        {
            using var cmd = _db!.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        private static string Ts(DateTime dt) =>
            dt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

        private static DateTime ParseTs(string s) =>
            DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var dt) ? dt : DateTime.MinValue;

        /// <summary>What a row in the notes list says under the title.</summary>
        internal static string FirstLine(string s)
        {
            if (s.Length > 120) s = s[..120];
            s = s.TrimStart();
            int nl = s.IndexOfAny(['\r', '\n']);
            return nl < 0 ? s : s[..nl];
        }
    }
}
