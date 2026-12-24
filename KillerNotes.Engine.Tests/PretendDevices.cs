using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Notepads of devices that sync with each other, each in a folder of its own, with real books, keys and encrypted items.
    /// Between them is a pretend server and a pretend folder, and a small loop that does what KillerUI's will do. One notepad
    /// is open at a time, and opening another one is like a restart of the app.
    /// </summary>
    internal sealed class PretendDevices : IDisposable
    {
        private static readonly Dictionary<string, DeviceKeys> Devices = new[] { "pc", "phone", "laptop", "newer" }.ToDictionary(n => n, _ => DeviceKeys.Make());
        private static readonly SyncList List = Devices.Skip(1).Aggregate(SyncList.First(Devices.First().Value, Devices.First().Key, DeviceKeys.Make().Public), (list, d) => list.With(d.Value.Public, d.Key));

        /// <summary>What lies on one way. A server keeps the last state of an item, and in a folder every device has its own.</summary>
        private sealed class Place
        {
            internal readonly Dictionary<string, (SealedItem Item, long At)> Items = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, byte[]> Files = new(StringComparer.Ordinal);
            internal long Last;
            internal void Store(SealedItem item, string from = "") => Items[from + SyncBytes.ToHex(item.Number)] = (item, ++Last);
        }

        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-devices-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly SyncKeys _keys = SyncKeys.Make();
        private readonly Dictionary<SyncWay, Place> _places = new() { [SyncWay.Server] = new(), [SyncWay.Folder] = new() };
        private NoteStore.SyncedNotepad? _notepad;
        private SyncBook? _book;
        private IReadOnlyCollection<long> _busy = [];
        private SyncResult _result = Nothing;
        private static readonly SyncResult Nothing = new([], false, null, []);

        /// <summary>The ways a device has. One that isn't in here has the server.</summary>
        internal Dictionary<string, SyncWay> Ways { get; } = [];
        /// <summary>What each device's app has chosen as the groups for templates and daily notes. A device that isn't in here doesn't know of them.</summary>
        internal Dictionary<string, GroupRoles> Roles { get; } = [];
        internal string Open { get; private set; } = "";

        /// <summary>The items on the server, opened.</summary>
        internal IReadOnlyDictionary<ItemName, SyncItem> Server => _places[SyncWay.Server].Items.Values.Select(i => Opened(i.Item)).ToDictionary(i => i.Name);
        /// <summary>Another device put this on the server.</summary>
        internal void Put(string device, SyncItem item) => _places[SyncWay.Server].Store(new SealedItem(_keys.NumberOf(item.Name), _keys.Seal(item, Devices[device])));
        internal void LoseServer() { _places[SyncWay.Server].Items.Clear(); _places[SyncWay.Server].Files.Clear(); }
        private SyncItem Opened(SealedItem sealedItem) => _keys.Open(sealedItem.Number, sealedItem.Bytes, List.Find, out var item) == SyncRefusal.None && item != null ? item : throw new InvalidOperationException("The item can't be opened.");

        internal NoteStore.SyncedNotepad Notepad => _notepad ?? throw new InvalidOperationException("No notepad with sync is open.");
        internal SyncBook Book => _book ?? throw new InvalidOperationException("No notepad with sync is open.");

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        internal static SyncId IdOf(string device) => Devices[device].Id;

        /// <summary>Opens a device's notepad, with sync turned on unless it is said otherwise.</summary>
        internal void On(string device, bool sync = true)
        {
            if (Open != device)
            {
                NoteStore.Close();
                (_notepad, _book) = (null, null);
                NoteStore.DbDirOverride = Directory.CreateDirectory(Path.Combine(_folder, device)).FullName;
                NoteStore.Open();
                Open = device;
            }
            if (!sync || _notepad != null) return;
            if (!NoteStore.HasSyncIds) NoteStore.CreateSyncIds();
            _notepad = new NoteStore.SyncedNotepad
            {
                Busy = () => _busy,
                Roles = () => Roles.TryGetValue(device, out var mine) ? mine : null,
                Done = r => _result = new([.. _result.Notes.Union(r.Notes)], _result.Lists || r.Lists, r.Roles ?? _result.Roles, r.Behind ?? _result.Behind),
            };
            _notepad.Together(() =>
            {
                _book = new SyncBook(_notepad, Devices[device], List, _keys);
                var ways = Ways.TryGetValue(device, out var some) ? some : SyncWay.Server;
                if (_book.Ways != ways) _book.Use(ways);
            });
        }

        /// <summary>The app is ended and started again.</summary>
        internal void Restart() { string device = Open; Open = ""; On(device); }

        /// <summary>Another device starts with a copy of the open notepad.</summary>
        internal void CopyTo(string device)
        {
            string from = NoteStore.DbPath;
            NoteStore.Close();
            Open = "";
            File.Copy(from, Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, device)).FullName, Path.GetFileName(from)));
        }

        /// <summary>Keeps the open notepad as it is now.</summary>
        internal void Backup()
        {
            string from = NoteStore.DbPath;
            NoteStore.Close();
            Open = "";
            File.Copy(from, from + ".backup", overwrite: true);
        }

        /// <summary>And here it is again. The device and its keys are the same as before.</summary>
        internal void PutBack(string device)
        {
            On(device);
            string to = NoteStore.DbPath;
            NoteStore.Close();
            Open = "";
            File.Copy(to + ".backup", to, overwrite: true);
        }

        // ---- The loop ----

        /// <summary>The device takes everything that lies on its ways, and sends what is new here, texts first. Without
        /// <paramref name="files"/> it is cut off before any file goes or comes.</summary>
        internal SyncResult Talk(string device, bool files = true, params long[] busy)
        {
            On(device);
            (_busy, _result) = (busy, Nothing);
            var ways = _places.Keys.Where(w => (Book.Ways & w) != 0).ToList();
            int rounds = 0;
            do
            {
                if (++rounds > 8) throw new InvalidOperationException(device + " never comes to an end: " + string.Join(", ", ways.SelectMany(Left)));
                foreach (var way in ways)
                {
                    Texts(way);
                    if (!files) continue;
                    SendFiles(way);
                    LoadFiles(way);
                    Texts(way);
                    SendFiles(way);
                }
            }
            while (ways.SelectMany(Left).Any());   // what came on the last way can have to go out on the first
            Apply();
            _busy = [];
            return _result;

            IEnumerable<string> Left(SyncWay way) => Book.Missing(way).Select(e => way + " " + e.Name.Kind + " " + e.Name.Id)
                .Concat(files ? Book.Files(way).Where(f => Notepad.OpenFile(f) != null).Select(f => way + " file " + SyncBytes.ToHex(f.Sha256)) : []);
        }

        /// <summary>Takes what is on the server and sends nothing. The app doesn't put the groups for templates and daily notes into its settings.</summary>
        internal SyncResult Fetch(string device)
        {
            On(device);
            _result = Nothing;
            Notepad.Together(() => { Receive(SyncWay.Server); Pass(); });
            return _result;
        }

        /// <summary>One pass with nothing new from anywhere.</summary>
        internal SyncResult Pass(string device)
        {
            On(device);
            _result = Nothing;
            Notepad.Together(Pass);
            Apply();
            return _result;
        }

        /// <summary>A device nearby sends these. They can come late, twice or in the wrong order.</summary>
        internal void Hear(string device, IEnumerable<SealedItem> items)
        {
            On(device);
            _result = Nothing;
            Notepad.Together(() => { foreach (var (number, bytes) in items) Book.Receive(SyncWay.Local, number, bytes); Pass(); });
            Apply();
        }

        /// <summary>The same for one item, which the book only keeps.</summary>
        internal SyncRefusal Hear(SyncItem item) => Book.Receive(SyncWay.Local, _keys.NumberOf(item.Name), _keys.Seal(item, Devices["newer"]));

        /// <summary>The states that a way doesn't have yet.</summary>
        internal List<SyncItem> Outbox(SyncWay way = SyncWay.Server) => [.. Book.Missing(way).Select(e => e.Full)];

        /// <summary>The same encrypted. The device looks after their files from then on.</summary>
        internal List<SealedItem> Seal(SyncWay way = SyncWay.Server)
        {
            var found = new List<SealedItem>();
            Notepad.Together(() => found.AddRange(Book.Missing(way).ToList().Select(Book.Seal)));
            return found;
        }

        private void Apply()
        {
            if (_result.Roles is not { } roles) return;
            Roles[Open] = roles;
            NoteStore.SyncRolesApplied(roles);
        }

        private void Pass()
        {
            Report();
            var show = Book.Show(Notepad.Ready);
            if (show.Count > 0) Notepad.Write(show);   // the real loop doesn't call it for nothing either
            Report();
        }

        private void Report()
        {
            while (Notepad.Changes() is { Count: > 0 } steps)
                foreach (var step in steps) Notepad.Write(Book.Change(step));
        }

        private void Receive(SyncWay way)
        {
            // Only what is new since the last time. Everything that is received is owed to the other ways again.
            long since = Book.Mark(way) is { } mark ? BitConverter.ToInt64(mark, 0) : 0;
            foreach (var ((number, bytes), _) in _places[way].Items.Values.Where(i => i.At > since).OrderBy(i => i.At).ToList())
                if (Book.Receive(way, number, bytes) is var refusal && refusal != SyncRefusal.None) throw new InvalidOperationException("Refused: " + refusal);
            Book.SetMark(way, BitConverter.GetBytes(_places[way].Last));
        }

        private void Texts(SyncWay way)
        {
            var stored = new List<SyncEntry>();
            for (int round = 0; ; round++)
            {
                if (round > 8) throw new InvalidOperationException(Open + " sends the same again and again: " + string.Join(", ", stored.Select(e => e.Name.Kind + " " + e.Name.Id)));
                Notepad.Together(() =>
                {
                    Receive(way);
                    foreach (var entry in stored) Book.Delivered(way, entry);
                    Pass();
                });
                stored.Clear();
                var going = new List<SealedItem>();
                Notepad.Together(() => { foreach (var entry in Book.Missing(way).ToList()) { stored.Add(entry); going.Add(Book.Seal(entry)); } });
                if (going.Count == 0) return;
                foreach (var item in going) _places[way].Store(item, way == SyncWay.Folder ? Open : "");
            }
        }

        private void SendFiles(SyncWay way) => Notepad.Together(() =>
        {
            var nowhere = new List<SyncFile>();
            foreach (var file in Book.Files(way))
            {
                string hash = SyncBytes.ToHex(file.Sha256);
                if (!_places[way].Files.ContainsKey(hash))
                {
                    if (Notepad.OpenFile(file) is not { } bytes) { nowhere.Add(file); continue; }
                    if (Attachments.HashOf(bytes) != hash) throw new InvalidOperationException("Those are another file's bytes.");
                    _places[way].Files[hash] = bytes;
                }
                Book.Delivered(way, file);
            }
            Book.NotHere(nowhere);
        });

        private void LoadFiles(SyncWay way)
        {
            for (int left = int.MaxValue; There() is { Count: > 0 } there && there.Count < left; left = there.Count) Take(there);

            List<SyncFile> There() => [.. Notepad.FilesToLoad().Where(f => _places[way].Files.ContainsKey(SyncBytes.ToHex(f.Sha256)))];
            void Take(List<SyncFile> files) => TakeFiles([.. files.Select(f => _places[way].Files[SyncBytes.ToHex(f.Sha256)])]);
        }

        /// <summary>These files arrive.</summary>
        internal void TakeFiles(params byte[][] files) => Notepad.Together(() =>
        {
            Notepad.TakeFiles([.. files.Select(f => (new SyncFile(SyncedText.Hash(Attachments.HashOf(f))), f))]);
            Pass();
        });

        /// <summary>Everybody talks until nobody has anything to say in a whole round. That the ways look the same as before isn't enough:
        /// one can put something there and another one put it right again, and the first one has yet to read that.</summary>
        internal void Settle(params string[] devices)
        {
            for (int round = 0; round < 16; round++)
            {
                string before = State();
                foreach (string device in devices) Talk(device);
                if (State() == before) return;
            }
            throw new InvalidOperationException("The devices never agree.");

            string State() => string.Join(" ", _places.Values.Select(p => p.Last + "/" + p.Files.Count));
        }

        /// <summary>What a device finds when it compares its whole notepad with the book, and not only what was changed. After a pass that is nothing.</summary>
        internal List<string> Differences(string device)
        {
            On(device);
            var gone = Notepad.Dropped();
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={NoteStore.DbPath};Pooling=False"))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "INSERT OR IGNORE INTO sync_dirty SELECT 'note', uid, 'text' FROM sync_notes UNION ALL SELECT 'group', uid, 'row' FROM sync_groups UNION ALL SELECT 'tag', uid, 'row' FROM sync_tags";
                cmd.ExecuteNonQuery();
            }
            var found = new List<string>();
            try
            {
                Notepad.Together(() =>
                {
                    found.AddRange(Notepad.Changes().SelectMany(s => s).Select(c => device + " " + c.Name.Kind + " " + c.Name.Id + ": " + (c.Parts.Length == 0 ? "deleted" : string.Join(", ", c.Parts.Select(p => p.Name)))));
                    found.AddRange(Notepad.Dropped().Except(gone).Select(d => device + " " + d.Kind + " " + d.Id + ": isn't here"));
                });
            }
            catch (InvalidOperationException) when (found.Count > 0) { }   // nobody gave them to the book
            return found;
        }

        /// <summary>Every state in a device's book, readable enough to see what is different in two of them.</summary>
        internal List<string> States(string device)
        {
            On(device);
            return [.. Notepad.All().Select(e => (e.Held == null ? "" : "waiting ") + Line(e.Full))];
        }

        /// <summary>The same for what lies on the ways.</summary>
        internal List<string> Lying() => [.. _places.SelectMany(p => p.Value.Items.Select(i => p.Key + " " + i.Key.Substring(0, i.Key.Length - 64) + " " + i.Value.At + " " + Line(Opened(i.Value.Item))))];

        private static string Line(SyncItem item)
        {
            return item.Kind + " " + item.Id + " " + Marks(item.Seen) + " gone " + Marks(item.Gone) + ": " +
                string.Join(", ", item.Parts.Select(p => p + "=" + string.Join("|", item.Values(p).Select(v => (v.Here is { Length: < 40 } here ? SyncBytes.ToHex(here) : "...") + "@" + Name(v.Mark.Device) + v.Mark.Count))));

            static string Marks(IReadOnlyDictionary<SyncId, long> counts) => string.Join(" ", counts.OrderBy(c => c.Value).Select(c => Name(c.Key) + c.Value));
            static string Name(SyncId id) => Devices.Where(d => d.Value.Id.Equals(id)).Select(d => d.Key).Single();
        }

        /// <summary>Everything in a device's notepad that has to be the same on all.</summary>
        internal string Show(string device)
        {
            On(device);
            var lines = new List<string>();
            foreach (var n in NoteStore.List<NoteRecord>().Concat(NoteStore.ListTrash<NoteRecord>()))
            {
                byte[]? content = NoteStore.LoadContent(n.Id);
                var files = content == null ? [] : NoteParts.TakeOut(content).Files;
                var row = NoteStore.CaptureRow(n.Id) ?? throw new InvalidOperationException("The note is gone.");
                lines.Add(string.Join(" | ", "note", NoteStore.NoteSyncId(n.Id), row.Title, row.Notebook.Replace(NoteStore.GroupSep, "/"), row.Tags, row.Created, row.Modified, row.TitleColor,
                    row.Pinned ? "pinned" : "", row.SpellCheck ? "spelling" : "", row.SyntaxHighlight ? "syntax" : "", row.Deleted, row.Format, row.Plain.Replace("\r\n", "\\n").Replace("\n", "\\n"), NoteForm.HashOf(content, row.Format == NoteRecord.FormatMarkdown).Substring(0, 8),
                    string.Join(",", files.Select(f => f.Hash.Substring(0, 8) + (f.Payload is { } kind ? NoteStore.GetAttachment(f.Hash) is { } a && a.Kind == kind ? ":" + kind + a.DurationMs : ":missing" : f.Bytes == null ? ":gray" : "")))));
            }
            lines.AddRange(NoteStore.ListGroupTree().Select(g => "group | " + g.Path.Replace(NoteStore.GroupSep, "/") + " | " + g.Parent.Replace(NoteStore.GroupSep, "/") + " | " + g.Color + " | " + NoteStore.GroupSyncId(g.Path)));
            lines.AddRange(NoteStore.ListTags().Select(t => "tag | " + t.Name + " | " + t.Color + " | " + NoteStore.TagSyncId(t.Name)));
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n", lines);
        }
    }
}
