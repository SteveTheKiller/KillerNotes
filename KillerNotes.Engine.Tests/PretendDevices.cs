using KillerFamily.Sync;
using KillerNotes.Documents;
using KillerNotes.Models;
using KillerNotes.Services;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Notepads of devices that sync with each other through KillerUI's own loop, each in a folder of its own, with real books,
    /// keys, encrypted items and encrypted files. Between them is a pretend server and a pretend folder. One notepad is open at a
    /// time, and opening another one is like a restart of the app.
    /// </summary>
    internal sealed class PretendDevices : IDisposable
    {
        internal sealed class Secrets : ISyncSecrets
        {
            internal readonly Dictionary<string, byte[]> Kept = new(StringComparer.Ordinal);
            /// <summary>They're there, and the system doesn't give them out.</summary>
            internal volatile bool IsClosed;
            // A window that is open asks for them while a loop runs.
            public byte[]? Load(string name) { lock (Kept) return IsClosed ? throw new SyncSecretsException("It's closed.") : Kept.TryGetValue(name, out var secret) ? secret : null; }
            public void Save(string name, byte[]? secret) { lock (Kept) { if (secret == null) Kept.Remove(name); else Kept[name] = secret; } }
        }

        // Keys take a while to make, so all tests have the same devices. Each one has only its own keys.
        private static readonly Dictionary<string, Secrets> Made = new[] { "pc", "phone", "laptop", "newer", Again }.ToDictionary(n => n, _ => new Secrets());
        private static readonly Dictionary<string, DeviceKeys> Devices = Made.ToDictionary(m => m.Key, m => { var self = SyncSelf.Make(m.Value, m.Key); self.Save(); return self.Keys; });
        private static readonly SyncList List = Devices.Skip(1).Aggregate(SyncList.First(Devices.First().Value, Devices.First().Key, DeviceKeys.Make().Public), (list, d) => list.With(d.Value.Public, d.Key));

        /// <summary>The same devices for a test in which the loop runs by itself.</summary>
        internal static DeviceKeys KeysOf(string device) => Devices[device];
        internal static SyncList Everybody => List;
        internal static Secrets SecretsOf(string device)
        {
            var own = new Secrets();
            foreach (var secret in Made[device].Kept) own.Save(secret.Key, secret.Value);
            return own;
        }

        /// <summary>What lies on one way. A server keeps the last state of an item, and in a folder every device has its own.</summary>
        internal sealed class Place
        {
            internal readonly Dictionary<string, (SealedItem Item, long At)> Items = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, byte[]?[]> Files = new(StringComparer.Ordinal);
            internal int Loaded;   // how many parts of files were asked for
            /// <summary>Whoever uses it, and what the trash of each has let go of.</summary>
            internal readonly HashSet<string> Users = [];
            internal readonly HashSet<(string Item, string Device)> Dropped = [];
            internal long Last, Times;
            internal void Store(SealedItem item, string from = "")
            {
                string number = SyncBytes.ToHex(item.Number);
                Items[from + number] = (item, ++Last);
                Dropped.RemoveWhere(d => d.Item == number);
            }
        }

        /// <summary>A device's way to such a place. It gives out a few items at a time. A loop that runs by itself uses it from other threads than the test.</summary>
        internal sealed class Road(Place place, SyncWay way, string device, Func<bool> canStore) : ISyncPlace
        {
            private const int Page = 5;
            private bool IsServer => way == SyncWay.Server;
            public SyncWay Way => way;
            public bool Ordered => IsServer;

            public Task<SyncFound> Fetch(byte[]? since, CancellationToken stop) { lock (place) return Task.FromResult(Fetch(since)); }
            private SyncFound Fetch(byte[]? since)
            {
                bool lost = since != null && BitConverter.ToInt64(since, 8) != place.Times;
                long at = since == null || lost ? 0 : BitConverter.ToInt64(since, 0);
                // In a folder a device only reads its own files again after it lost them.
                var there = place.Items.Where(i => i.Value.At > at && (IsServer || at == 0 || !i.Key.StartsWith(device, StringComparison.Ordinal))).Select(i => i.Value).OrderBy(i => i.At).ToList();
                bool more = there.Count > Page;
                long next = more ? there[Page - 1].At : place.Last;
                return new SyncFound([.. there.Take(Page).Select(i => i.Item)], [.. BitConverter.GetBytes(next), .. BitConverter.GetBytes(place.Times)], more, lost);
            }

            public Task<IReadOnlyList<bool>> Store(IReadOnlyList<SealedItem> items, byte[]? since, CancellationToken stop) { lock (place) return Task.FromResult(Store(items, since)); }
            private IReadOnlyList<bool> Store(IReadOnlyList<SealedItem> items, byte[]? since)
            {
                if (!canStore()) throw new SyncPlaceException(SyncProblem.Full);
                long at = since == null ? 0 : BitConverter.ToInt64(since, 0);
                var stored = new List<bool>();
                foreach (var item in items)
                {
                    // Somebody else was faster, so this device has to read that first.
                    bool can = !IsServer || !place.Items.TryGetValue(SyncBytes.ToHex(item.Number), out var other) || other.At <= at;
                    if (can) place.Store(item, IsServer ? "" : device);
                    stored.Add(can);
                }
                return stored;
            }

            public Task<IReadOnlyList<SyncListStep>> Steps(byte[]? since, CancellationToken stop) => Task.FromResult<IReadOnlyList<SyncListStep>>([]);
            /// <summary>A server deletes an item when everybody has let go of it. In a folder a device only takes away its own.</summary>
            public Task Drop(IReadOnlyList<byte[]> items, CancellationToken stop)
            {
                lock (place) foreach (string item in items.Select(SyncBytes.ToHex))
                {
                    place.Dropped.Add((item, device));
                    if (!IsServer) place.Items.Remove(device + item);
                    else if (place.Users.All(u => place.Dropped.Contains((item, u)))) place.Items.Remove(item);
                }
                return Task.CompletedTask;
            }

            public Task Forget(IReadOnlyList<byte[]> files, CancellationToken stop) => Task.CompletedTask;
            public Task<IReadOnlyList<SyncFileThere>> FilesThere(IReadOnlyList<byte[]> files, CancellationToken stop) => Task.FromResult<IReadOnlyList<SyncFileThere>>([.. files.Select(f =>
                place.Files.TryGetValue(SyncBytes.ToHex(f), out var parts) ? new SyncFileThere(parts.Length, [.. Enumerable.Range(0, parts.Length).Where(p => parts[p] != null)]) : new SyncFileThere(0, []))]);
            public Task<byte[]?> LoadPart(byte[] file, int part, CancellationToken stop, Func<byte[], bool>? opens = null)
            {
                place.Loaded++;
                return Task.FromResult(place.Files.TryGetValue(SyncBytes.ToHex(file), out var parts) ? parts[part] : null);
            }
            public Task SavePart(byte[] file, int part, int parts, byte[] bytes, CancellationToken stop)
            {
                if (!place.Files.TryGetValue(SyncBytes.ToHex(file), out var there)) place.Files[SyncBytes.ToHex(file)] = there = new byte[]?[parts];
                there[part] = bytes;
                return Task.CompletedTask;
            }

            public Task AddStep(byte[] step, CancellationToken stop) => throw new NotSupportedException();
            public Task Admit(byte[] newcomer, byte[] pass, CancellationToken stop) => throw new NotSupportedException();
            public Task LockOut(byte[] who, CancellationToken stop) => throw new NotSupportedException();
            public Task Paper(byte[] paper, byte[] pass, byte[] box, byte[] entry, CancellationToken stop) => throw new NotSupportedException();
            public Task<byte[]?> ReadBox(byte[] number, CancellationToken stop, Func<byte[], bool>? opens = null) => throw new NotSupportedException();
            public Task WriteBox(byte[] number, byte[]? bytes, TimeSpan keep, CancellationToken stop) => throw new NotSupportedException();
            // It never calls back, so whoever wants to know has to ask.
            public Task Wait(CancellationToken stop) => Task.FromException(new SyncPlaceException(SyncProblem.Unreachable));
        }

        private readonly string _folder = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "kn-devices-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly SyncKeys _keys = SyncKeys.Make();
        private readonly Dictionary<SyncWay, Place> _places = new() { [SyncWay.Server] = new(), [SyncWay.Folder] = new() };
        private readonly Dictionary<string, Secrets> _secrets = Made.ToDictionary(m => m.Key, m => SecretsOf(m.Key));
        private NoteStore.SyncedNotepad? _notepad;
        private SyncBook? _book;
        private SyncLoop? _loop;
        private bool _canStore = true;
        private IReadOnlyCollection<long> _busy = [];
        private SyncResult _result = Nothing;
        private static readonly SyncResult Nothing = new([], false, null, []);
        /// <summary>What each transaction said it changed, since a test cleared it.</summary>
        internal List<SyncResult> Transactions { get; } = [];
        /// <summary>What somebody does here before a transaction gets its turn on the window's thread.</summary>
        internal Action? Between { get; set; }
        /// <summary>How many new notes a notepad names in one call. With fewer than usual, <see cref="Pass(string)"/> also ends a
        /// transaction after each call, as the loop does after about 200 changes.</summary>
        internal int NewNotesAtOnce { get; set; } = Usual;
        private const int Usual = 50;
        /// <summary>The computer is so slow that the loop ends each transaction as early as it may. What arrives is shown one by one then.</summary>
        internal bool Slow { get; set; }

        /// <summary>A device that joins asks first, as after pairing.</summary>
        internal bool Asks { get; set; }
        /// <summary>The ways a device has. One that isn't in here has the server.</summary>
        internal Dictionary<string, SyncWay> Ways { get; } = [];
        /// <summary>What each device's app has chosen as the groups for templates and daily notes. A device that isn't in here doesn't know of them.</summary>
        /// <summary>What these devices call a new note.</summary>
        internal const string Untitled = "Untitled";
        internal Dictionary<string, GroupRoles> Roles { get; } = [];
        internal string Open { get; private set; } = "";

        /// <summary>The items on the server, opened.</summary>
        internal IReadOnlyDictionary<ItemName, SyncItem> Server => _places[SyncWay.Server].Items.Values.Select(i => Opened(i.Item)).ToDictionary(i => i.Name);
        /// <summary>Another device put this on the server.</summary>
        internal void Put(string device, SyncItem item) => _places[SyncWay.Server].Store(new SealedItem(_keys.NumberOf(item.Name), _keys.Seal(item, Devices[device])));
        /// <summary>The server is as empty as on its first day, and says so.</summary>
        internal void LoseServer()
        {
            var server = _places[SyncWay.Server];
            server.Items.Clear();
            server.Files.Clear();
            server.Dropped.Clear();
            (server.Last, server.Times) = (0, server.Times + 1);
        }
        private SyncItem Opened(SealedItem sealedItem) => _keys.Open(sealedItem.Number, sealedItem.Bytes, List.Find, out var item) == SyncRefusal.None && item != null ? item : throw new InvalidOperationException("The item can't be opened.");

        internal NoteStore.SyncedNotepad Notepad => _notepad ?? throw new InvalidOperationException("No notepad with sync is open.");
        internal SyncBook Book => _book ?? throw new InvalidOperationException("No notepad with sync is open.");
        internal SyncLoop Loop => _loop ?? throw new InvalidOperationException("No notepad with sync is open.");
        /// <summary>Nothing in these tests really waits.</summary>
        internal static T Now<T>(Task<T> task) => task.GetAwaiter().GetResult();

        public void Dispose()
        {
            NoteStore.Close();
            NoteStore.DbDirOverride = null;
            Directory.Delete(_folder, recursive: true);
        }

        internal static SyncId IdOf(string device) => Devices[device].Id;
        /// <summary>A device that turns sync off throws its keys away. If it comes back, it's another one for the others.</summary>
        private const string Again = "again";
        private readonly HashSet<string> _cameBack = [];
        private string KeysFor(string device) => _cameBack.Contains(device) ? Again : device;

        /// <summary>Sync is turned off on the open notepad. The next <see cref="On"/> after a <see cref="Restart"/> joins again.</summary>
        internal void TurnOff()
        {
            Assert(Now(Loop.TurnOff(CancellationToken.None)));
            if (_secrets[KeysFor(Open)].Kept.Count > 0) throw new InvalidOperationException("The keys are still there.");
            _cameBack.Add(Open);
        }

        /// <summary>Opens a device's notepad, with sync turned on unless it is said otherwise.</summary>
        internal void On(string device, bool sync = true)
        {
            if (Open != device)
            {
                NoteStore.Close();
                (_notepad, _book, _loop) = (null, null, null);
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
                NoTitle = () => Untitled,
                Done = r => { _result = new([.. _result.Notes.Union(r.Notes)], _result.Lists || r.Lists, r.Roles ?? _result.Roles, r.Behind ?? _result.Behind); Transactions.Add(r); },
                OnItsThread = (work, _) => { Between?.Invoke(); return Task.FromResult(work()); },
                NewNotesAtOnce = NewNotesAtOnce,
            };
            var ways = Ways.TryGetValue(device, out var some) ? some : SyncWay.Server;
            string keys = KeysFor(device);
            Ways[device] = ways;
            foreach (var place in _places) place.Value.Users.UnionWith(Ways.Where(w => (w.Value & place.Key) != 0).Select(w => w.Key));   // it knows them before they come
            _loop = Open_();
            if (_loop == null)
            {
                var me = SyncSelf.Load(_secrets[keys], IdOf(keys)) ?? throw new InvalidOperationException("The device has no keys.");
                Assert(Now(SyncLoop.Begin(_notepad, me, List, _keys, ways, CancellationToken.None, ask: Asks)));
                _loop = Open_();
            }
            int looked = 0;
            if (Slow && _loop != null) _loop.Spent = () => TimeSpan.FromSeconds(looked++);
            _notepad.Together(() => _book = new SyncBook(_notepad, Devices[keys], List, _keys));

            SyncLoop? Open_() => Now(SyncLoop.Open(_notepad, _secrets[keys], NoteStore.DbPath, _ => _places.Where(p => (ways & p.Key) != 0).Select(p => new Road(p.Value, p.Key, device, () => _canStore)), CancellationToken.None));
        }
        private static void Assert(bool open) { if (!open) throw new InvalidOperationException("The notepad isn't open."); }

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
        /// <paramref name="files"/> it is like a phone without Wi-Fi, so no file goes or comes. If somebody has to decide
        /// something first (<see cref="Go"/>), it only reads.</summary>
        internal SyncResult Talk(string device, bool files = true, params long[] busy)
        {
            On(device);
            (_busy, _result, Loop.BigFiles) = (busy, Nothing, files);
            var ways = _places.Keys.Where(w => (Book.Ways & w) != 0).ToList();
            int rounds = 0;
            do
            {
                if (++rounds > 8) throw new InvalidOperationException(device + " never comes to an end: " + string.Join(", ", ways.SelectMany(Left)));
                Loop.Heard();
                Assert(Now(Loop.Pass(CancellationToken.None)));
                foreach (var way in ways)
                    if (Loop.Trouble(way) is { } trouble) throw new InvalidOperationException(way + " doesn't work: " + trouble);
            }
            while (Loop.Status?.Question == null && ways.SelectMany(Left).Any());
            Assert(Now(Loop.Refresh(CancellationToken.None)));
            if (Between == null && Loop.Status is { Question: null } status && (status.ToSend > 0 || files && status.State != SyncState.UpToDate))
                throw new InvalidOperationException(device + " has nothing left to do, and the status says " + status.State + ", to send: " + status.ToSend + " and " + string.Join(", ", status.Ways.Select(w => w.FilesToSend)) + " files");
            Apply();
            _busy = [];
            return _result;

            IEnumerable<string> Left(SyncWay way) => Book.Missing(way).Select(e => way + " " + e.Name.Kind + " " + e.Name.Id)
                .Concat(files ? Book.Files(way).Where(f => Notepad.OpenFile(f) != null).Select(f => way + " file " + SyncBytes.ToHex(f.Sha256)) : []);
        }

        /// <summary>Somebody answers the question that the open notepad has asked. The next <see cref="Talk"/> does it.</summary>
        internal void Go(SyncChoice choice) => Assert(Now(Loop.Go(choice, CancellationToken.None)));

        /// <summary>Takes what is on the server and can't send anything. The app doesn't put the groups for templates and daily notes into its settings.</summary>
        internal SyncResult Fetch(string device)
        {
            On(device);
            (_result, _canStore) = (Nothing, false);
            Assert(Now(Loop.Pass(CancellationToken.None)));
            _canStore = true;
            return _result;
        }

        /// <summary>One pass with nothing new from anywhere.</summary>
        internal SyncResult Pass(string device)
        {
            On(device);
            _result = Nothing;
            for (bool more = NewNotesAtOnce < Usual; more; Between?.Invoke()) Notepad.Together(() => more = ReportSome());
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

        /// <summary>The connection breaks off after these of another device's items.</summary>
        internal void Hear(string device, IEnumerable<SyncItem> items) => Hear(device, items.Select(i => new SealedItem(_keys.NumberOf(i.Name), _keys.Seal(i, Devices["newer"]))).ToList());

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

        private void Report() { while (ReportSome()) { } }
        private bool ReportSome()
        {
            var steps = Notepad.Changes();
            foreach (var step in steps) Notepad.Write(Book.Change(step, f => !Notepad.FilesToLoad().Contains(f)));
            return steps.Count > 0;
        }

        internal static KeyValuePair<SyncFile, byte[]> FileOf(byte[] bytes) => new(new SyncFile(SyncedText.Hash(Attachments.HashOf(bytes))), bytes);

        /// <summary>These files arrive.</summary>
        internal void TakeFiles(params byte[][] files) => Notepad.Together(() =>
        {
            Notepad.TakeFiles([.. files.Select(FileOf)]);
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

        /// <summary>How many parts of files were downloaded, by all devices.</summary>
        internal int Loaded => _places.Values.Sum(p => p.Loaded);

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
