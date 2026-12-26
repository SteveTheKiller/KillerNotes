using System.Diagnostics;
using KillerFamily.Sync;
using KillerNotes.Services;

namespace KillerNotes.Engine.Tests
{
    /// <summary>
    /// Somebody has a second device, and the two meet in a folder on the disk. Unlike with <see cref="OtherDevice"/>, nothing is in
    /// sync at first: one of the two turns it on, and the other one comes in with the code, each through a sync window of its own
    /// (<see cref="SyncDesk"/>). Its notepad is only a list in memory. All of it is called on the thread of the window that is
    /// tested, which needs a <see cref="SynchronizationContext"/>.
    /// </summary>
    internal sealed class SecondDevice : ISyncApp, ISyncStore, IDisposable
    {
        internal const string Name = "Pixel 8a", Notepad = "Pocket";
        private static readonly Stopwatch Time = Stopwatch.StartNew();

        private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "kn-second-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly object _door = new();
        private Dictionary<ItemName, SyncEntry> _entries = [];
        private Dictionary<string, byte[]> _book = new(StringComparer.Ordinal);
        private readonly Dictionary<SyncFile, byte[]> _files = [];
        private readonly List<(ItemName Name, PartChange[] Parts)> _made = [];
        private List<ItemChange> _changes = [];
        private int _asked;

        internal SecondDevice()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "shared"));
            Here = Means(new PretendDevices.Secrets(), () => Interlocked.Increment(ref _asked), way => Around(way));
            Host = new SyncHost(Means(new PretendDevices.Secrets(), () => { }));
            Fast(Host);
            Desk = new SyncDesk(Host, Name, "https://killernotes.net/join", () => Task.FromResult<string?>(null));
            var window = SynchronizationContext.Current ?? throw new InvalidOperationException("The window's thread has no context.");
            Host.Changed += () => window.Post(_ => Desk.Look(), null);
            Host.Open(new SyncOpened(this, Path.Combine(_folder, "list"), Notepad));
        }

        /// <summary>What the app that is tested gets for <see cref="EngineHost.SyncMeans"/>.</summary>
        internal SyncMeans Here { get; }
        /// <summary>How often that app has asked for a way to somewhere else.</summary>
        internal int Asked => Volatile.Read(ref _asked);
        internal SyncHost Host { get; }
        internal SyncDesk Desk { get; }

        /// <summary>The app's own system doesn't give out its keys.</summary>
        internal bool IsVaultClosed { set => ((PretendDevices.Secrets)Here.Secrets).IsClosed = value; }

        /// <summary>What a test puts between the app and the folder.</summary>
        internal Func<ISyncPlace, ISyncPlace> Around { get; set; } = way => way;

        // Each has its own way there, as two computers have.
        private SyncMeans Means(ISyncSecrets secrets, Action asked, Func<ISyncPlace, ISyncPlace>? around = null) => new(secrets, door =>
        {
            asked();
            var folder = new SyncFolder(Disk, door.Copy, door.Device) { Pause = TimeSpan.FromSeconds(0.3) };
            return [around?.Invoke(folder) ?? folder];
        }, _ => { asked(); return SyncFolder.ForBoxes(Disk); });
        private SyncDisk Disk => new(Path.Combine(_folder, "shared"));

        /// <summary>The shared folder is on a stick, and somebody pulls it out or puts it back.</summary>
        internal void Pull(bool isOut)
        {
            string[] places = [Path.Combine(_folder, "shared"), Path.Combine(_folder, "away")];
            var end = Time.Elapsed + TimeSpan.FromSeconds(10);
            while (true)
            {
                try
                {
                    Directory.Move(places[isOut ? 0 : 1], places[isOut ? 1 : 0]);
                    return;
                }
                // Windows doesn't move a folder while one of the two reads a file in it.
                catch (IOException) when (Time.Elapsed < end) { Thread.Sleep(5); }
            }
        }

        /// <summary>Its pauses take a twentieth of the time.</summary>
        internal static void Fast(SyncHost host)
        {
            host.Pause = Pause;
            host.Opening = loop =>
            {
                loop.Clock = () => TimeSpan.FromTicks(Time.Elapsed.Ticks * 20);
                loop.Pause = Pause;
            };

            static Task Pause(TimeSpan time, CancellationToken stop) => Task.Delay(TimeSpan.FromTicks(time.Ticks / 20), stop);
        }

        public void Dispose()
        {
            Desk.Dispose();
            Host.Close(locked: false);
            Host.Ended.Wait(TimeSpan.FromSeconds(10));
            // The app that is tested can still be reading there.
            for (var end = Time.Elapsed + TimeSpan.FromSeconds(10); ;)
            {
                try { Directory.Delete(_folder, recursive: true); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && Time.Elapsed < end) { Thread.Sleep(20); }
            }
        }

        /// <summary>The titles and texts, one line for each note that isn't deleted or in the trash.</summary>
        internal List<string> Notes
        {
            get { lock (_door) return [.. _entries.Values.Select(e => e.State).OfType<SyncItem>().Where(Counts).Select(OtherDevice.LineOf).OrderBy(t => t, StringComparer.Ordinal)]; }
        }

        internal ItemName Add(string title, string text)
        {
            var name = new ItemName("note", SyncId.From(Guid.NewGuid().ToByteArray()));
            Save(name, OtherDevice.Created, OtherDevice.Text(title, text));
            return name;
        }
        internal void Write(ItemName note, string title, string text) => Save(note, OtherDevice.Text(title, text));
        /// <summary>Somebody empties the trash with these in it.</summary>
        internal void Delete(IEnumerable<ItemName> notes)
        {
            lock (_door) _changes.AddRange(notes.Select(ItemChange.Delete));
            Host.Saved();
        }
        private void Save(ItemName name, params PartChange[] parts)
        {
            lock (_door)
            {
                _made.Add((name, parts));
                _changes.Add(ItemChange.Write(name, parts));
            }
            Host.Saved();
        }

        // ---- The app that the loop sees ----

        public ISyncStore Store => this;
        public Task<bool> Together(Action work, CancellationToken stop)
        {
            lock (_door)
            {
                var (entries, book, changes, count) = (new Dictionary<ItemName, SyncEntry>(_entries), new Dictionary<string, byte[]>(_book, StringComparer.Ordinal), new List<ItemChange>(_changes), Count);
                try { work(); }
                catch
                {
                    (_entries, _book, _changes, Count) = (entries, book, changes, count);
                    throw;
                }
            }
            return Task.FromResult(true);
        }
        public void Clear()
        {
            _entries.Clear();
            _book.Clear();
            (_changes, Count) = ([.. _made.Select(m => ItemChange.Write(m.Name, m.Parts))], 0);
        }
        public IReadOnlyList<IReadOnlyList<ItemChange>> Changes()
        {
            if (_changes.Count == 0) return [];
            var step = _changes;
            _changes = [];
            return [step];
        }
        public int NotReported() => _changes.Count;
        public bool Ready(SyncItem item) => true;
        public void Write(IReadOnlyList<SyncItem> items) { }
        public bool Counts(SyncItem item) => item is { Kind: "note", Deleted: false } && item.Shown("trash")?.Here == null;
        public IReadOnlyList<ItemName> Dropped() => [];
        public IReadOnlyList<SyncFile> FilesToLoad() => [.. _entries.Values.SelectMany(e => e.Full.Files).Distinct().Where(f => !_files.ContainsKey(f))];
        public byte[]? OpenFile(SyncFile file) => _files.TryGetValue(file, out var bytes) ? bytes : null;
        public void TakeFiles(IReadOnlyList<KeyValuePair<SyncFile, byte[]>> files) { foreach (var file in files) _files[file.Key] = file.Value; }

        public long Count { get; set; }
        public SyncEntry? Get(ItemName name) => _entries.TryGetValue(name, out var entry) ? entry : null;
        public void Put(SyncEntry entry) => _entries[entry.Name] = entry;
        public IEnumerable<SyncEntry> All() => [.. _entries.Values];
        public IEnumerable<ItemName> Waiting() => [.. _entries.Values.Where(e => e.Held != null).Select(e => e.Name)];
        public IEnumerable<ItemName> Lacking(SyncWay way) => [.. _entries.Values.Where(e => (e.Missing & way) != 0).Select(e => e.Name)];
        public byte[]? GetNote(string name) => _book.TryGetValue(name, out var value) ? value : null;
        public void PutNote(string name, byte[]? value) { if (value == null) _book.Remove(name); else _book[name] = value; }
        IEnumerable<string> ISyncStore.Notes(string start) => [.. _book.Keys.Where(k => k.StartsWith(start, StringComparison.Ordinal))];
    }
}
