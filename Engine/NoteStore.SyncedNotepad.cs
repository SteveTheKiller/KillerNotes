using System.Globalization;
using KillerFamily.Sync;
using KillerNotes.Documents;
using Microsoft.Data.Sqlite;

namespace KillerNotes.Services
{
    public static partial class NoteStore
    {
        /// <summary>
        /// The open notepad as KillerUI's <see cref="SyncLoop"/> sees it: a place for the core's book (<see cref="ISyncStore"/>), and
        /// the few calls the loop makes. It asks <see cref="Changes"/> until nothing is left and gives each step to the book, shows
        /// what the book says is <see cref="Ready"/>, and asks again. All of that and everything the book does happens inside
        /// <see cref="Together(Action)"/>. The part that compares and writes notes, groups and tags is in NoteStore.SyncPass.cs.
        /// </summary>
        internal sealed partial class SyncedNotepad : ISyncApp, ISyncStore
        {
            private const SyncWay Keeping = SyncWay.Server | SyncWay.Folder | SyncWay.Drive;
            private static readonly TimeSpan UnusedFilesStay = TimeSpan.FromDays(7);

            private readonly SqliteConnection _db = NoteStore._db ?? throw new InvalidOperationException("No database is open.");

            /// <summary>Notes with something typed that is not saved yet. Their changes wait.</summary>
            internal Func<IReadOnlyCollection<long>> Busy { get; init; } = () => [];
            /// <summary>Null from an app that has no such groups, which then says nothing about them.</summary>
            internal Func<GroupRoles?> Roles { get; init; } = () => null;
            /// <summary>The title that this app gives a new note, in its language.</summary>
            internal Func<string> NoTitle { get; init; } = () => "";
            /// <summary>Called after each transaction, for the app to load again what changed.</summary>
            internal Action<SyncResult> Done { get; init; } = _ => { };
            /// <summary>Called once, after the transaction in which a notepad that had never synced got its IDs. From here on an open
            /// note can be changed by others, so it needs its stamp.</summary>
            internal Action Began { get; init; } = () => { };
            /// <summary>Does a transaction on the thread that the notepad belongs to, which is the window's. The loop is on another one.</summary>
            internal Func<Func<bool>, CancellationToken, Task<bool>> OnItsThread { get; init; } = (work, _) => Task.FromResult(work());

            /// <summary>How many notes that were never synced <see cref="Changes"/> names in one call.</summary>
            internal int NewNotesAtOnce { get; init; } = 50;

            ISyncStore ISyncApp.Store => this;
            public Task<bool> Together(Action work, CancellationToken stop) => OnItsThread(() => Together(work), stop);

            // All of this is only true inside one transaction.
            private SqliteTransaction? _open;
            private readonly Dictionary<ItemName, SyncEntry?> _entries = [];
            private readonly Dictionary<ItemName, Dictionary<string, PartValue>?> _rows = [];      // what the notepad shows of an item whose state is another one now
            private readonly Dictionary<ItemName, Dictionary<string, PartValue>> _reported = [];   // the same for what was changed here, and the book hasn't got it yet
            private readonly HashSet<ItemName> _toWrite = [];
            private readonly HashSet<long> _notes = [];
            private readonly HashSet<long> _stay = [], _behind = [];            // not sent for now: still in an old form, and of those, the ones that can't be read
            private readonly Dictionary<string, byte[]> _pictures = new(StringComparer.Ordinal);   // from the texts that were replaced
            private HashSet<string>? _busy;
            private bool _compared, _asked;   // whether Changes was called, and whether it got to the end
            private long? _lastPlace;   // of the notes in the list. Finding it reads the whole notepad, so not for each note that arrives.
            private bool _never;   // It has never synced. Then nothing is found, and the first thing that's written makes the tables for it.

            private SqliteTransaction Open => _open ?? throw new InvalidOperationException("This belongs inside Together.");

            /// <summary>Whether what is being written right now comes from here.</summary>
            internal bool IsWriting => _open != null;
            /// <summary>Whether something was changed that <see cref="Changes"/> hasn't named yet. Outside of a transaction too.</summary>
            internal bool HasChanges => ReferenceEquals(NoteStore._db, _db) && HasSyncIds && AnyDirty();

            /// <summary>Does something in one transaction. All of it or nothing is written.</summary>
            /// <returns>False if this notepad isn't open anymore, or can't sync. Then nothing was done.</returns>
            internal bool Together(Action work)
            {
                if (_open != null) throw new InvalidOperationException("One is still going on.");
                if (!ReferenceEquals(NoteStore._db, _db) || IsReadOnly) return false;
                bool had = HasSyncIds;
                SyncResult? result = null;
                using (var tx = _db.BeginTransaction())
                {
                    Forget();
                    (_open, _never) = (tx, !had);
                    try
                    {
                        work();
                        if (!_never) result = Finish();
                        tx.Commit();
                    }
                    finally
                    {
                        (_open, _never) = (null, false);
                        Forget();
                    }
                }
                if (result == null) return true;
                if (!had) Began();
                Done(result);
                return true;
            }

            private void Forget()
            {
                _entries.Clear();
                _rows.Clear();
                _reported.Clear();
                _toWrite.Clear();
                _notes.Clear();
                _stay.Clear();
                _behind.Clear();
                _pictures.Clear();
                (_busy, _lastPlace) = (null, null);
                (_compared, _asked, _listsStale, _rewriteLists, _listsWritten) = (false, false, true, false, false);
            }

            private SyncResult Finish()
            {
                if (_reported.Count > 0) throw new InvalidOperationException("The book never got what was changed here.");
                if (!_compared) LeaveRows();
                WriteWaiting();
                foreach (var row in _rows)
                    if (!Shows(row.Value, Get(row.Key)?.State)) throw new InvalidOperationException("The notepad never got what the book shows.");
                PlaceFiles();
                // While something was changed here that the book hasn't heard of, nobody can say what a note needs.
                if (!AnyDirty())
                {
                    ExtractOld();
                    // A file that has its place goes at once, and one that nothing asks for waits a while for its note.
                    Do("DELETE FROM sync_files WHERE hash NOT IN (SELECT hash FROM sync_needs WHERE missing = 1) AND hash NOT IN (SELECT hash FROM sync_named WHERE text = 1) " +
                       "AND hash NOT IN (SELECT n.hash FROM sync_items i JOIN sync_named n ON n.uid = i.uid WHERE i.kind = 'note' AND i.held IS NOT NULL) " +
                       "AND (hash IN (SELECT hash FROM sync_needs) OR since < $a AND NOT " + LookedAfterSql("sync_files.hash") + ")", Ts(DateTime.Now - UnusedFilesStay));
                    if (_notes.Count > 0) SweepAttachments(Open);
                }
                return new SyncResult([.. _notes], _listsWritten, _asked && _roles != null ? new GroupRoles(RoleNow(Templates), RoleNow(Daily)) : null, _asked ? [.. _behind] : null);
            }

            /// <summary>
            /// Somebody put a backup back and wants everybody to go back to it. Then the book takes what the others have without asking
            /// what was changed here and without showing any of it, and from there on the notepad's rows are what was changed.
            /// </summary>
            private void LeaveRows()
            {
                foreach (var name in _rows.Where(r => !_toWrite.Contains(r.Key) && !Shows(r.Value, Get(r.Key)?.State)).Select(r => r.Key).ToList())
                {
                    if (name.Kind != Notepad) Do("INSERT OR IGNORE INTO sync_dirty(kind, uid, what) VALUES ($a, $b, $c)", name.Kind, name.Id.ToString(), name.Kind == Note ? "text" : "row");
                    _rows.Remove(name);
                }
                if (_rewriteLists && AnyDirty()) RewriteListsLater();
            }

            // ---- The book's entries and notes ----

            public long Count
            {
                get => Meta("count") is { } count ? long.Parse(count, CultureInfo.InvariantCulture) : 0;
                set => SetMeta("count", value.ToString(CultureInfo.InvariantCulture));
            }

            public SyncEntry? Get(ItemName name)
            {
                if (_entries.TryGetValue(name, out var entry)) return entry;
                foreach (var (state, held, missing) in Read("SELECT state, held, missing FROM sync_items WHERE kind = $a AND uid = $b",
                             r => (r.GetValue(0) as byte[], r.GetValue(1) as byte[], (SyncWay)r.GetInt64(2)), name.Kind, name.Id.ToString()))
                    entry = new SyncEntry(state == null ? null : SyncItem.Read(state), held == null ? null : SyncItem.Read(held), missing);
                if (_open != null) _entries[name] = entry;
                return entry;
            }

            public void Put(SyncEntry entry)
            {
                _ = Open;
                var name = entry.Name;
                string uid = name.Id.ToString();
                var old = Get(name);
                bool sameState = old != null && ReferenceEquals(old.State, entry.State), sameBoth = sameState && ReferenceEquals(old?.Held, entry.Held);
                bool changed = !sameBoth && !Same(old?.Full, entry.Full);
                // One that every way is missing was never sent, or all of them lost it. Only what changed tells the two apart, and 2 leaves it as it was.
                int unsent = (entry.Missing & Keeping) != Keeping ? 0 : changed ? 1 : 2;
                if (sameBoth) Do("UPDATE sync_items SET missing = $c, unsent = CASE $d WHEN 2 THEN unsent ELSE $d END WHERE kind = $a AND uid = $b", name.Kind, uid, (int)entry.Missing, unsent);
                else
                    Do("INSERT INTO sync_items(kind, uid, missing, unsent, state, held) VALUES ($a, $b, $c, $d, $e, $f) ON CONFLICT(kind, uid) DO UPDATE SET " +
                       "missing = excluded.missing, unsent = CASE excluded.unsent WHEN 2 THEN unsent ELSE excluded.unsent END, state = excluded.state, held = excluded.held",
                        name.Kind, uid, (int)entry.Missing, unsent, entry.State is { } state ? state.ToBytes() : DBNull.Value, entry.Held is { } held ? held.ToBytes() : DBNull.Value);
                if (!sameBoth && name.Kind == Note)
                {
                    Do("DELETE FROM sync_named WHERE uid = $a", uid);
                    // Also the long text that is shown while a newer one waits, because the note can still get it back.
                    var texts = new HashSet<SyncFile>(new[] { entry.Full, entry.State }.OfType<SyncItem>().SelectMany(i => i.Values(TextPart)).Select(v => v.AsFile).OfType<SyncFile>());
                    foreach (var file in entry.Full.Files.Union(texts)) Do("INSERT INTO sync_named(uid, hash, text) VALUES ($a, $b, $c)", uid, SyncBytes.ToHex(file.Sha256), texts.Contains(file) ? 1 : 0);
                }
                _entries[name] = entry;
                if (sameState || !IsOurs(name.Kind)) return;

                // What was found in the rows is what they show. The book can make something else of it: a device that joins takes over
                // what the others have, and what a backup had lost comes back. That has to be written, also if the book doesn't say so.
                if (entry.State != null && _reported.TryGetValue(name, out var found))
                {
                    _reported.Remove(name);
                    _rows[name] = found;
                    if (!Shows(found, entry.State)) _toWrite.Add(name);
                }
                else if (!_rows.ContainsKey(name)) _rows[name] = Shown(old?.State);
                if (name.Kind is not (Group or Tag)) return;
                _listsStale = true;
                if (old?.State is { Deleted: true } && entry.State is { Deleted: false }) _rewriteLists = true;   // it is here again, and other items can still name it
            }

            public IEnumerable<SyncEntry> All() => Names("").Select(n => Get(n)).OfType<SyncEntry>();
            public IEnumerable<ItemName> Waiting() => Names("WHERE held IS NOT NULL");
            public IEnumerable<ItemName> Lacking(SyncWay way) => Names("WHERE missing & $a <> 0", (int)way);

            // Notes come last. The loop shows and sends some at a time, and a note that comes before its tags is written twice.
            private List<ItemName> Names(string where, params object[] values) =>
                Read("SELECT kind, uid FROM sync_items " + where + " ORDER BY kind = 'note', kind, uid", r => new ItemName(r.GetString(0), SyncId.Parse(r.GetString(1))), values);

            public byte[]? GetNote(string name) => Read("SELECT value FROM sync_book WHERE name = $a", r => (byte[])r.GetValue(0), name).FirstOrDefault();

            public void PutNote(string name, byte[]? value)
            {
                _ = Open;
                if (value == null) { if (!_never) Do("DELETE FROM sync_book WHERE name = $a", name); }
                else Do("INSERT OR REPLACE INTO sync_book(name, value) VALUES ($a, $b)", name, value);
            }

            public IEnumerable<string> Notes(string start) => start.Length == 0 ? Read("SELECT name FROM sync_book ORDER BY name", r => r.GetString(0))
                : Read("SELECT name FROM sync_book WHERE name >= $a AND name < $b ORDER BY name", r => r.GetString(0), start, After(start));

            /// <summary>The first name behind all that start like this.</summary>
            private static string After(string start) => start.Substring(0, start.Length - 1) + (char)(start[start.Length - 1] + 1);

            /// <summary>Forgets everything it synced with, for a notepad that syncs with something else from now on. The notes, groups
            /// and tags stay as they are, and so do their IDs.</summary>
            public void Clear()
            {
                // What a note needs stays, because a gray picture can still get its file. So does a file that waits for its place.
                foreach (string table in new[] { "sync_items", "sync_book", "sync_named", "sync_meta" }) Do("DELETE FROM " + table);
                Do(AllChangedSql);
                _entries.Clear();
                _rows.Clear();
                _reported.Clear();
                _toWrite.Clear();
                (_listsStale, _rewriteLists) = (true, false);
            }

            // ---- Pictures, drawings, recordings and long texts ----

            /// <summary>What a note here needs and doesn't have, also for a change that waits, and what this device still has to pass on.
            /// A note that is only in the others' trash needs nothing, and nobody keeps its files for this device.</summary>
            public IReadOnlyList<SyncFile> FilesToLoad()
            {
                var found = new SortedSet<string>(Read("SELECT hash FROM sync_needs WHERE missing = 1 AND hash NOT IN (SELECT hash FROM sync_files)", r => r.GetString(0)), StringComparer.Ordinal);
                found.UnionWith(Read("SELECT substr(name, " + (SyncBook.Owed.Length + 1) + ") AS file FROM sync_book WHERE name >= $a AND name < $b AND " + NotHereSql("file"), r => r.GetString(0), SyncBook.Owed, After(SyncBook.Owed)));
                foreach (var note in Read("SELECT n.hash, n.uid FROM sync_named n JOIN sync_items i ON i.kind = $a AND i.uid = n.uid WHERE (n.text = 1 OR i.held IS NOT NULL) AND " + NotHereSql("n.hash"), r => (Hash: r.GetString(0), Uid: r.GetString(1)), Note))
                    if (Get(new(Note, SyncId.Parse(note.Uid))) is { } entry && (entry.Full.InConflict || !IsAway(entry.Full))) found.Add(note.Hash);   // of two texts, one becomes a copy
                return [.. found.Select(h => new SyncFile(SyncedText.Hash(h)))];
            }

            // It can wait here for its place, be among the attachments, or be a picture in some note.
            private static string NotHereSql(string hash) => $"{hash} NOT IN (SELECT hash FROM sync_files) AND {hash} NOT IN (SELECT hash FROM attachments) AND {hash} NOT IN (SELECT hash FROM sync_needs WHERE missing = 0)";

            /// <summary>A file's bytes, or null when it isn't here.</summary>
            public byte[]? OpenFile(SyncFile file) => SyncFileOf(SyncBytes.ToHex(file.Sha256));

            /// <summary>Keeps files that arrived. The pictures get their places when the transaction ends, and a long text when it is shown.</summary>
            public void TakeFiles(IReadOnlyList<KeyValuePair<SyncFile, byte[]>> files)
            {
                _ = Open;
                foreach (var file in files)
                {
                    string hash = SyncBytes.ToHex(file.Key.Sha256);
                    if (Attachments.HashOf(file.Value) != hash) throw new ArgumentException("Those are another file's bytes.");
                    Do("INSERT OR IGNORE INTO sync_files(hash, since, bytes) VALUES ($a, $b, $c)", hash, Ts(DateTime.Now), file.Value);
                }
            }

            /// <summary>Puts what has arrived into every note that shows a gray picture for it, wherever it was moved or copied to.</summary>
            private void PlaceFiles()
            {
                foreach (string uid in Read("SELECT DISTINCT uid FROM sync_needs d WHERE missing = 1 AND (hash IN (SELECT hash FROM sync_files) OR hash IN (SELECT hash FROM attachments) " +
                                            "OR EXISTS (SELECT 1 FROM sync_needs h WHERE h.hash = d.hash AND h.kind = d.kind AND h.missing = 0))", r => r.GetString(0)))
                {
                    if (IsBusy(uid) || RowOf(SyncId.Parse(uid)) is not { } row || LoadContent(row.Id) is not { } content) continue;
                    var missing = new HashSet<string>(Read("SELECT hash FROM sync_needs WHERE uid = $a AND missing = 1 AND kind > 0", r => r.GetString(0), uid));
                    var parts = NoteParts.TakeOut(content);
                    bool placed = false;
                    foreach (var file in parts.Files)
                    {
                        if (file.Payload is not { } kind || !missing.Contains(file.Hash)) continue;
                        if (GetAttachment(file.Hash) == null)
                        {
                            if (FileHere(file.Hash) is not { } payload) continue;
                            PutAttachments([new Attachment(kind, payload, kind == AttachmentKind.Recording ? AudioCodec.DurationMs(payload) : 0)], Open);
                        }
                        placed = true;
                    }
                    var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                    foreach (var file in parts.Files)
                        if (file.Payload == null && (file.Bytes ?? Picture(file.Hash)) is { } picture)
                        {
                            found[file.Hash] = picture;
                            placed |= file.Bytes == null;
                        }
                    if (!placed) continue;
                    if (parts.Files.Any(f => f.Payload == null && f.Bytes == null)) content = NoteParts.PutBack(parts.Text, hash => found.TryGetValue(hash, out var picture) ? picture : null);
                    // Somebody can have changed the same note since the last pass, and then it stays marked.
                    bool wasDirty = Read("SELECT 1 FROM sync_dirty WHERE kind = $a AND uid = $b AND what = 'text'", _ => true, Note, uid).Count > 0;
                    Store(row.Id, row.Title, row.Format, content, row.Modified);
                    if (!wasDirty) Do("DELETE FROM sync_dirty WHERE kind = $a AND uid = $b AND what = 'text'", Note, uid);
                    Needs(SyncId.Parse(uid), NoteParts.TakeOut(content).Files);
                    _notes.Add(row.Id);
                }
            }

            /// <summary>Takes the pictures that somebody still needs out of the texts the triggers have kept, and lets go of the texts.</summary>
            private void ExtractOld()
            {
                foreach (string uid in Read("SELECT uid FROM sync_old", r => r.GetString(0)))
                {
                    foreach (var file in Read("SELECT content FROM sync_old WHERE uid = $a", r => (byte[])r.GetValue(0), uid).SelectMany(c => NoteParts.TakeOut(c).Files))
                        if (file is { Payload: null, Bytes: { } bytes })
                            Do("INSERT OR IGNORE INTO sync_files(hash, since, bytes) SELECT $a, '', $b WHERE " + LookedAfterSql("$a") + " AND NOT EXISTS (SELECT 1 FROM sync_needs WHERE hash = $a AND kind = 0 AND missing = 0)", file.Hash, bytes);
                    Do("DELETE FROM sync_old WHERE uid = $a", uid);
                }
            }

            /// <summary>The pictures of a text that is about to be replaced. A copy made at the same time can need them.</summary>
            private void Keep(long id)
            {
                if (LoadContent(id) is not { } content) return;
                foreach (var file in NoteParts.TakeOut(content).Files)
                    if (file is { Payload: null, Bytes: { } bytes }) _pictures[file.Hash] = bytes;
            }

            private byte[]? Picture(string hash) => _pictures.TryGetValue(hash, out var kept) ? kept : FileHere(hash) ?? PictureOf(_db, hash);

            private byte[]? FileHere(string hash) => Read("SELECT bytes FROM sync_files WHERE hash = $a", r => (byte[])r.GetValue(0), hash).FirstOrDefault();

            private void Needs(SyncId note, IReadOnlyList<NoteFile> files)
            {
                Do("DELETE FROM sync_needs WHERE uid = $a", note.ToString());
                foreach (var file in files)
                    Do("INSERT OR IGNORE INTO sync_needs(uid, hash, kind, missing) VALUES ($a, $b, $c, $d)", note.ToString(), file.Hash, (int?)file.Payload ?? 0,
                        (file.Payload == null ? file.Bytes == null : GetAttachment(file.Hash) == null) ? 1 : 0);
            }

            private bool AnyMissing(SyncId note) => Read("SELECT 1 FROM sync_needs WHERE uid = $a AND missing = 1 LIMIT 1", _ => true, note.ToString()).Count > 0;

            // ---- Reading and writing ----

            private bool AnyDirty() => Read("SELECT 1 FROM sync_dirty LIMIT 1", _ => true).Count > 0;
            // Emptying an empty table writes to the file all the same, and a notepad in OneDrive would be uploaded again after every pass.
            private void ForgetDirty() { if (AnyDirty()) Do("DELETE FROM sync_dirty"); }
            private bool IsBusy(string uid) => (_busy ??= new HashSet<string>(Busy().Select(NoteSyncId).OfType<string>())).Contains(uid);

            private string? Meta(string key) => Read("SELECT value FROM sync_meta WHERE key = $a", r => r.GetString(0), key).FirstOrDefault();
            private void SetMeta(string key, string value) => Do("INSERT OR REPLACE INTO sync_meta(key, value) VALUES ($a, $b)", key, value);

            private void Do(string sql, params object[] values)
            {
                var tx = Open;
                if (_never) CreateSyncIds(_db, tx);
                _never = false;
                using var cmd = SyncCommand(_db, sql, values);
                cmd.ExecuteNonQuery();
            }

            private List<T> Read<T>(string sql, Func<SqliteDataReader, T> row, params object[] values)
            {
                var found = new List<T>();
                if (_never) return found;
                using var cmd = SyncCommand(_db, sql, values);
                using var r = cmd.ExecuteReader();
                while (r.Read()) found.Add(row(r));
                return found;
            }

            /// <summary>What a state shows, part by part. Empty for one that is deleted, and null for one that isn't there.</summary>
            private static Dictionary<string, PartValue>? Shown(SyncItem? item) => item?.Parts.Select(p => (Name: p, Value: item.Shown(p))).Where(p => p.Value is { IsNone: false }).ToDictionary(p => p.Name, p => p.Value!, StringComparer.Ordinal);

            /// <summary>Whether that is all that the state shows, whoever wrote it.</summary>
            private static bool Shows(Dictionary<string, PartValue>? rows, SyncItem? state) => Shown(state) is not { } now ? rows == null
                : rows != null && rows.Count == now.Count && rows.All(p => now.TryGetValue(p.Key, out var value) && (ReferenceEquals(p.Value, value) || SyncBytes.Compare(p.Value.Written(), value.Written()) == 0));

            private static bool Same(SyncItem? a, SyncItem? b) => ReferenceEquals(a, b) || a != null && b != null && SyncBytes.Compare(a.ToBytes(), b.ToBytes()) == 0;
        }
    }
}
