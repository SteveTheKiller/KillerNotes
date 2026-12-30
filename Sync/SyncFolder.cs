using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// Syncing through a folder that all devices reach, or that another program keeps the same on all of them.
    ///
    /// Each device writes only in a folder of its own, so two never write the same file. A file with items is written once and
    /// never changed. Its name says how long it is, so one that's only half there is seen in the list and read later. Files may
    /// arrive late, twice, in any order or never, because the items in them merge the same way in any order.
    ///
    ///   (copy)/(device)/i/(when)(random)(length)          items that the device stored, several in one file
    ///   (copy)/(device)/s/(when)(random)(length)          steps of the device list, its own and those it has read
    ///   (copy)/(device)/p/(file)(part)(parts)(length)     parts of big files
    ///   (copy)/(device)/h                                 what the device has put there, so it notices when something is gone
    ///   (copy)/(device)/u                                 the big files it needs, and since when it doesn't need others anymore
    ///   b(number)                                         a box, where a new device finds it that doesn't know the copy yet
    ///   r(number)(device)                                 a recovery code's entry
    ///
    /// All names are hex digits: numbers made with the sync key, random ones and counts.
    /// </summary>
    public sealed class SyncFolder : ISyncPlace
    {
        private const int Named = 32, Counted = 16, Sized = 8;
        /// <summary>A file with more than one item is at most about this long, so nobody needs much memory to read one.</summary>
        private const int MostInOne = 8 * 1024 * 1024;
        private const int Together = 8;
        private static readonly int[] Levels = { 32 * 1024, 256 * 1024, 2 * 1024 * 1024 };

        /// <summary>How long a big file stays after its device stopped needing it. Another device may name it and not have said so yet.</summary>
        internal TimeSpan Stays = TimeSpan.FromDays(7);
        /// <summary>A box is still found this long after its time, because two devices' clocks can differ.</summary>
        internal TimeSpan ClocksDiffer = TimeSpan.FromDays(1);
        /// <summary>When a file that has its full length and still can't be used is read again. A program may be filling it.</summary>
        internal TimeSpan TryAgain = TimeSpan.FromMinutes(5);
        internal TimeSpan Pause = TimeSpan.FromSeconds(30);
        internal Func<DateTime> Now = () => DateTime.UtcNow;

        private readonly ISyncFiles _files;
        private readonly string _copy, _me;
        private readonly SemaphoreSlim _one = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, DateTime> _bad = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> _steps = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        /// <summary>The files this device has written since the app started. It knows what's in them.</summary>
        private readonly HashSet<string> _written = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Big files whose use couldn't be written down yet.</summary>
        private readonly HashSet<string> _need = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The count that was last used, and the one that lies in h for certain.</summary>
        private long _count, _said;

        /// <param name="copy"><see cref="SyncKeys.NumberOfCopy"/></param>
        /// <param name="device"><see cref="SyncKeys.NumberOfDevice"/> of this device.</param>
        /// <param name="way">Google Drive holds the same files.</param>
        public SyncFolder(ISyncFiles files, byte[] copy, byte[] device, SyncWay way = SyncWay.Folder) : this(files, Short(copy), way) => _me = _copy + "/" + Short(device);
        private SyncFolder(ISyncFiles files, string copy, SyncWay way) { _files = files; Way = way; _copy = _me = copy; }
        /// <summary>For a device that has only a code: the boxes, and nothing else.</summary>
        public static SyncFolder ForBoxes(ISyncFiles files, SyncWay way = SyncWay.Folder) => new SyncFolder(files, "", way);

        public SyncWay Way { get; }
        public bool Ordered => false;
        public Task Admit(byte[] device, byte[] pass, CancellationToken stop) => Task.CompletedTask;
        public Task Wait(CancellationToken stop) => Task.Delay(Pause, stop);

        // ---- items ----

        public Task<SyncFound> Fetch(byte[]? since, CancellationToken stop) => Alone(async () =>
        {
            var mark = Mark.From(since);
            var devices = await Everybody(stop).ConfigureAwait(false);
            await SayNeeds(stop).ConfigureAwait(false);
            var next = await Missing(mark, devices, stop).ConfigureAwait(false);
            bool lost = next.Reported.Any(r => !mark.Reported.Contains(r));
            // What's still there doesn't have to be sent again, so all of it is read once more.
            if (lost) mark.Read.Clear();
            if (lost || since == null) _written.Clear();

            var items = new List<SealedItem>(); long size = 0; bool more = false; int unread = 0;
            // Its own files too: after an old backup of the notepad came back, they have what's newer.
            foreach (string device in devices)
            {
                IReadOnlyList<SyncListed> there;
                try { there = await _files.List(device + "/i", stop).ConfigureAwait(false); }
                catch (SyncPlaceException ex) when (ex.Problem == SyncProblem.Unreachable)
                {
                    await IsThere(stop).ConfigureAwait(false);
                    next.Read.UnionWith(mark.Read);
                    continue;
                }
                foreach (var file in there.Where(f => !f.IsFolder && f.Length > Frame.Least && !IsUnfinished(f.Name)).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    string path = device + "/i/" + file.Name, id = Mark.IdOf(path + ":" + file.Length);
                    if (mark.Read.Contains(id) || _written.Contains(path)) { next.Read.Add(id); continue; }
                    // One with another name can be a copy that a sync program made. It's as good as any, if all of it is there.
                    bool ours = IsHex(file.Name, Counted + Named + Sized);
                    // But not one of its own files: it would count as delivered, and h can't notice when it goes.
                    if (!ours && device == _me) continue;
                    if (ours ? LengthOf(file.Name) != file.Length : file.Length > 2L * MostInOne) continue;
                    if (_bad.TryGetValue(id, out var until) && Now() < until) { if (ours) unread++; continue; }
                    if (size > 0 && size + file.Length > MostInOne) { more = true; continue; }
                    var (read, found) = await Items(path, stop).ConfigureAwait(false);
                    if (!read) continue;
                    if (found == null) { _bad[id] = Now() + TryAgain; if (ours) unread++; continue; }
                    items.AddRange(found); size += file.Length; next.Read.Add(id);
                }
            }
            return new SyncFound(items, next.ToBytes(), more, lost) { Unread = unread };
        }, stop);

        /// <summary>
        /// The next mark, with what's gone: this device's own files, big files it needs, and other devices as a whole. A device
        /// that's gone may never come back, and then this one is maybe the last that has its items.
        /// </summary>
        private async Task<Mark> Missing(Mark mark, IReadOnlyList<string> devices, CancellationToken stop)
        {
            var next = new Mark(); var gone = new List<string>();
            next.Count = Math.Max(mark.Count, _said);

            var (read, bytes) = await ReadNow(_me + "/h", stop).ConfigureAwait(false);
            if (read)
            {
                var had = Had.From(bytes); var here = new HashSet<string>(await Own(stop).ConfigureAwait(false), StringComparer.Ordinal);
                long count = CountIn(had, here);
                if (count < next.Count) gone.Add(Less(count, next.Count));
                next.Count = Math.Max(next.Count, count);
                if (had != null) gone.AddRange(had.Files.Where(f => !here.Contains(f)));
            }
            else next.Reported.UnionWith(mark.Reported);

            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (string device in devices.Where(d => d != _me))
                if ((await _files.List(device, stop).ConfigureAwait(false)).Any(f => f.Name == "h")) present.Add(Mark.IdOf(device));
            next.Known.UnionWith(mark.Known.Concat(present));
            next.Reported.UnionWith(mark.Known.Where(k => !present.Contains(k)));

            if (Uses.From((await ReadNow(_me + "/u", stop).ConfigureAwait(false)).Bytes) is { } uses && uses.All.Any(u => u.Value <= Uses.Whole))
            {
                var parts = await Parts(stop).ConfigureAwait(false); bool changed = false;
                foreach (var u in uses.All.Where(u => u.Value <= Uses.Whole).ToArray())
                {
                    bool whole = There(parts, u.Key).Whole;
                    if (!whole && u.Value == Uses.Whole) gone.Add("p" + u.Key);
                    if (whole && u.Value == Uses.Needed) { uses.All[u.Key] = Uses.Whole; changed = true; }
                }
                if (changed) await IfPossible(() => _files.Write(_me + "/u", uses.ToBytes(), stop)).ConfigureAwait(false);
            }
            next.Reported.UnionWith(gone.Select(Mark.IdOf));
            return next;
        }

        /// <summary>
        /// The items are there now, but only the next <see cref="Fetch"/> gives a mark that knows of it. If the app ends before that and the
        /// folder is emptied, nothing here can tell. So they're <see cref="SyncBook.Delivered(SyncWay, SyncEntry)"/> once that Fetch
        /// came back without Lost, in the transaction that keeps its mark. Until then they may be stored twice, which does no harm.
        /// </summary>
        public Task<IReadOnlyList<bool>> Store(IReadOnlyList<SealedItem> items, byte[]? since, CancellationToken stop) => Alone<IReadOnlyList<bool>>(async () =>
        {
            if (items.Count == 0) return Array.Empty<bool>();
            var had = await Begin(Mark.From(since), stop).ConfigureAwait(false);
            for (int at = 0; at < items.Count;)
            {
                var some = new List<SealedItem>(); long size = 0;
                do { some.Add(items[at]); size += items[at++].Bytes.Length; } while (at < items.Count && size + items[at].Bytes.Length <= MostInOne);
                had.Files.Add(await Put(some, ++_count, stop).ConfigureAwait(false));
            }
            await Say(had, stop).ConfigureAwait(false);
            // The items are there now. What follows only keeps the folder small.
            await IfPossible(() => PutTogether(had, stop)).ConfigureAwait(false);
            await IfPossible(() => LetGo(Array.Empty<string>(), stop)).ConfigureAwait(false);
            return items.Select(_ => true).ToArray();
        }, stop);

        public Task Drop(IReadOnlyList<byte[]> items, CancellationToken stop) => Alone(async () =>
        {
            var without = new HashSet<string>(items.Select(SyncBytes.ToHex), StringComparer.Ordinal);
            var own = (await Own(stop).ConfigureAwait(false)).Where(IsItems).ToArray();
            if (without.Count == 0 || own.Length == 0) return true;
            Had? had = null; var old = new List<string>();
            foreach (string file in own)
            {
                var (read, inside) = await Items(_me + "/" + file, stop).ConfigureAwait(false);
                if (!read) throw new SyncPlaceException(SyncProblem.Unreachable);
                if (inside == null || !inside.Any(i => without.Contains(SyncBytes.ToHex(i.Number)))) continue;
                had ??= await Begin(new Mark(), stop).ConfigureAwait(false);
                var rest = inside.Where(i => !without.Contains(SyncBytes.ToHex(i.Number))).ToArray();
                if (rest.Length > 0) had.Files.Add(await Put(rest, WhenOf(file), stop).ConfigureAwait(false));
                old.Add(file);
            }
            if (had != null) await Replace(had, old, stop).ConfigureAwait(false);
            return true;
        }, stop);

        // ---- this device's own files ----

        /// <summary>Before it writes: what's there, and what was there and hasn't been reported as gone yet.</summary>
        private async Task<Had> Begin(Mark mark, CancellationToken stop)
        {
            var had = Had.From(await Read(_me + "/h", stop).ConfigureAwait(false)); var own = await Own(stop).ConfigureAwait(false);
            long there = CountIn(had, own), known = Math.Max(_said, mark.Count);
            _count = Math.Max(_count, Math.Max(there, known));
            // From its first file on, the others can see what this device needs.
            if (await Read(_me + "/u", stop).ConfigureAwait(false) == null) await _files.Write(_me + "/u", new Uses().ToBytes(), stop).ConfigureAwait(false);
            await IfPossible(() => Tidy(stop)).ConfigureAwait(false);
            var now = new Had { Whole = had?.Whole ?? 0 };
            now.Files.UnionWith(own);
            if (had != null) now.Files.UnionWith(had.Files.Where(f => !mark.Reported.Contains(Mark.IdOf(f))));
            // The next file has a higher count again and would hide this from the next Fetch, so it's written down before that.
            if (there < known && !mark.Reported.Contains(Mark.IdOf(Less(there, known)))) { now.Files.Add(Less(there, known)); await Say(now, stop).ConfigureAwait(false); }
            return now;
        }

        /// <summary>The highest count that lies there. Files count too, because the disk can be full right before h names them, and they're read all the same.</summary>
        private static long CountIn(Had? had, IEnumerable<string> own) => own.Select(WhenOf).Concat(new[] { had?.Count ?? 0 }).Max();
        /// <summary>What a loss is called that no file's name tells: there was more here. Never a file, so h can hold it until it's reported.</summary>
        private static string Less(long there, long known) => "h" + there.ToString(CultureInfo.InvariantCulture) + "<" + known.ToString(CultureInfo.InvariantCulture);

        private async Task Say(Had had, CancellationToken stop)
        {
            had.Count = ++_count;
            await _files.Write(_me + "/h", had.ToBytes(), stop).ConfigureAwait(false);
            _said = had.Count;
        }

        /// <summary>First the new ones are there, then h names them, and then the old ones go. It may end anywhere in between.</summary>
        private async Task Replace(Had had, IReadOnlyList<string> old, CancellationToken stop)
        {
            had.Files.ExceptWith(old);
            await Say(had, stop).ConfigureAwait(false);
            foreach (string file in old) await _files.Delete(_me + "/" + file, stop).ConfigureAwait(false);
        }

        private async Task<string> Put(IReadOnlyList<SealedItem> items, long when, CancellationToken stop)
        {
            var to = new MemoryStream(); to.Number(items.Count);
            foreach (var i in items) { to.Bytes(i.Number); to.Bytes(i.Bytes); }
            return await PutNew("i/", when, Frame.Around(Frame.Items, to.ToArray()), stop).ConfigureAwait(false);
        }

        private async Task<string> PutNew(string folder, long when, byte[] bytes, CancellationToken stop)
        {
            string file = folder + when.ToString("x16", CultureInfo.InvariantCulture) + SyncBytes.ToHex(SyncCrypto.Random(Named / 2)) + Hex(bytes.Length);
            await _files.Write(_me + "/" + file, bytes, stop).ConfigureAwait(false);
            _written.Add(_me + "/" + file);
            return file;
        }

        /// <summary>
        /// Many small files become few, so a new device reads little twice. It always takes the newest ones in a row, because of
        /// two states of an item the newer one stays. When there are far more than after the last time, it takes all of them.
        /// </summary>
        private async Task PutTogether(Had had, CancellationToken stop)
        {
            foreach (int most in Levels)
            {
                var newest = had.Files.Where(IsItems).OrderByDescending(f => f, StringComparer.Ordinal).TakeWhile(f => LengthOf(f) <= most).ToArray();
                if (newest.Length >= Together && !await Merge(had, newest, false, stop).ConfigureAwait(false)) return;
            }
            var all = had.Files.Where(IsItems).OrderByDescending(f => f, StringComparer.Ordinal).ToArray();
            if (all.Length > 2 * had.Whole + Together * Levels.Length) await Merge(had, all, true, stop).ConfigureAwait(false);
        }

        private async Task<bool> Merge(Had had, IReadOnlyList<string> newestFirst, bool whole, CancellationToken stop)
        {
            long when = WhenOf(newestFirst[0]), size = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal); var some = new List<SealedItem>(); var files = new List<string>();
            async Task Flush() { files.Add(await Put(some, when, stop).ConfigureAwait(false)); some.Clear(); size = 0; }
            foreach (string file in newestFirst)
            {
                var (read, items) = await Items(_me + "/" + file, stop).ConfigureAwait(false);
                if (!read) return false;
                // h still names it, so the next Fetch says that it's gone, and its items are sent again.
                if (items == null) { await _files.Delete(_me + "/" + file, stop).ConfigureAwait(false); return false; }
                foreach (var i in items.Where(i => seen.Add(SyncBytes.ToHex(i.Number))))
                {
                    if (some.Count > 0 && size + i.Bytes.Length > MostInOne) await Flush().ConfigureAwait(false);
                    some.Add(i); size += i.Bytes.Length;
                }
            }
            if (some.Count > 0) await Flush().ConfigureAwait(false);
            had.Files.UnionWith(files);
            if (whole) had.Whole = files.Count;
            await Replace(had, newestFirst, stop).ConfigureAwait(false);
            return true;
        }

        private async Task<IReadOnlyList<string>> Own(CancellationToken stop)
        {
            var all = new List<string>();
            foreach (string folder in new[] { "i", "s" })
                all.AddRange((await _files.List(_me + "/" + folder, stop).ConfigureAwait(false)).Where(f => Whole(f, Counted + Named)).Select(f => folder + "/" + f.Name)
                    .Where(f => WhenOf(f) is >= 0 and <= MostCount));
            return all;
        }
        /// <summary>No device ever gets there. A name that counts higher isn't one of ours, and counting on from it would leave no number for the next file.</summary>
        private const long MostCount = 1L << 53;

        /// <summary>Takes away what was half written when the app ended.</summary>
        private async Task Tidy(CancellationToken stop)
        {
            foreach (string folder in new[] { "", "/i", "/p", "/s" })
                foreach (var f in await _files.List(_me + folder, stop).ConfigureAwait(false))
                    if (!f.IsFolder && IsUnfinished(f.Name)) await _files.Delete(_me + folder + "/" + f.Name, stop).ConfigureAwait(false);
        }

        // ---- big files ----

        public Task<IReadOnlyList<SyncFileThere>> FilesThere(IReadOnlyList<byte[]> files, CancellationToken stop) => Alone<IReadOnlyList<SyncFileThere>>(async () =>
        {
            var parts = await Parts(stop).ConfigureAwait(false);
            var there = files.Select(f => There(parts, Short(f))).ToArray();
            // Another device's file is as good as one of its own, but that device has to know that somebody counts on it.
            _need.UnionWith(files.Where((_, i) => there[i].Parts > 0).Select(Short));
            await SayNeeds(stop).ConfigureAwait(false);
            return there;
        }, stop);

        public Task<byte[]?> LoadPart(byte[] file, int part, CancellationToken stop) => Alone<byte[]?>(async () =>
        {
            foreach (var p in (await Parts(stop).ConfigureAwait(false))[Short(file)].Where(p => p.Number == part))
                if (Frame.Inside(Frame.Part, (await ReadNow(p.Path, stop).ConfigureAwait(false)).Bytes) is { } inside) return inside;
            return null;
        }, stop);

        public Task SavePart(byte[] file, int part, int parts, byte[] bytes, CancellationToken stop) => Alone(async () =>
        {
            if (part < 0 || part >= parts) throw new ArgumentOutOfRangeException(nameof(part));
            _need.Add(Short(file));
            await SayNeeds(stop).ConfigureAwait(false);
            byte[] all = Frame.Around(Frame.Part, bytes);
            await _files.Write(_me + "/p/" + Short(file) + Hex(part) + Hex(parts) + Hex(all.Length), all, stop).ConfigureAwait(false);
            return true;
        }, stop);

        public Task Forget(IReadOnlyList<byte[]> files, CancellationToken stop) => Alone(async () => { await LetGo(files.Select(Short).ToArray(), stop).ConfigureAwait(false); return true; }, stop);

        private async Task LetGo(IReadOnlyList<string> files, CancellationToken stop)
        {
            _need.ExceptWith(files);
            var uses = Uses.From(await Read(_me + "/u", stop).ConfigureAwait(false)) ?? new Uses(); long now = Now().Ticks; bool changed = false;
            foreach (string f in files)
                if (!uses.All.TryGetValue(f, out long since) || since <= Uses.Whole) { uses.All[f] = now; changed = true; }
            var old = uses.All.Where(u => u.Value > Uses.Whole && now - u.Value >= Stays.Ticks).Select(u => u.Key).ToArray();
            if (old.Length > 0)
            {
                var mine = (await Parts(stop).ConfigureAwait(false)).SelectMany(p => p).Where(p => p.Path.StartsWith(_me + "/", StringComparison.Ordinal)).ToLookup(p => p.File);
                var needed = new HashSet<string>(StringComparer.Ordinal);
                foreach (string device in (await Everybody(stop).ConfigureAwait(false)).Where(d => d != _me))
                {
                    // One that isn't there yet, or can't be read, may name any of them.
                    if (Uses.From((await ReadNow(device + "/u", stop).ConfigureAwait(false)).Bytes) is not { } theirs) { needed.UnionWith(old); break; }
                    needed.UnionWith(theirs.All.Where(u => u.Value <= Uses.Whole).Select(u => u.Key));
                }
                foreach (string f in old.Where(f => !mine[f].Any() || !needed.Contains(f)))
                {
                    foreach (var p in mine[f]) await _files.Delete(p.Path, stop).ConfigureAwait(false);
                    uses.All.Remove(f); changed = true;
                }
            }
            if (changed) await _files.Write(_me + "/u", uses.ToBytes(), stop).ConfigureAwait(false);
        }

        /// <summary>Tries again later if it can't be written now. Whoever reads must not wait for that.</summary>
        private Task SayNeeds(CancellationToken stop) => _need.Count == 0 ? Task.CompletedTask : IfPossible(async () =>
        {
            var uses = Uses.From(await Read(_me + "/u", stop).ConfigureAwait(false)) ?? new Uses(); bool changed = false;
            foreach (string f in _need) if (!uses.All.TryGetValue(f, out long since) || since > Uses.Whole) { uses.All[f] = Uses.Needed; changed = true; }
            if (changed) await _files.Write(_me + "/u", uses.ToBytes(), stop).ConfigureAwait(false);
            _need.Clear();
        });

        private async Task<ILookup<string, Part>> Parts(CancellationToken stop)
        {
            var all = new List<Part>();
            foreach (string device in await Everybody(stop).ConfigureAwait(false))
                foreach (var f in (await _files.List(device + "/p", stop).ConfigureAwait(false)).Where(f => Whole(f, Named + 2 * Sized)))
                {
                    var part = new Part(device + "/p/" + f.Name, f.Name.Substring(0, Named), (int)FromHex(f.Name.Substring(Named, Sized)), (int)FromHex(f.Name.Substring(Named + Sized, Sized)));
                    if (part.Number >= 0 && part.Number < part.Parts) all.Add(part);
                }
            return all.ToLookup(p => p.File, StringComparer.Ordinal);
        }

        private static SyncFileThere There(ILookup<string, Part> all, string file)
        {
            var best = all[file].GroupBy(p => p.Parts).Select(p => new SyncFileThere(p.Key, p.Select(x => x.Number).Distinct().OrderBy(x => x).ToArray())).OrderByDescending(p => p.There.Count).ThenBy(p => p.Parts).ToArray();
            return best.Length == 0 ? new SyncFileThere(0, Array.Empty<int>()) : best[0];
        }

        private sealed class Part
        {
            internal Part(string path, string file, int number, int parts) { Path = path; File = file; Number = number; Parts = parts; }
            internal readonly string Path, File;
            internal readonly int Number, Parts;
        }

        // ---- the device list ----

        public Task<IReadOnlyList<SyncListStep>> Steps(byte[]? since, CancellationToken stop) => Alone<IReadOnlyList<SyncListStep>>(async () =>
        {
            var steps = await AllSteps(stop).ConfigureAwait(false);
            // Each step is needed to read the next one. So every device keeps them all, and one folder that somebody deletes
            // does no harm. A device that has nothing of its own there yet doesn't start with this.
            var others = steps.Values.Where(s => !s.Mine).Select(s => s.Step).ToArray();
            if (others.Length > 0 && (await _files.List(_me, stop).ConfigureAwait(false)).Count > 0) await IfPossible(() => PutSteps(others, stop)).ConfigureAwait(false);
            return steps.Values.Select(s => new SyncListStep(s.Step, Now(), null)).ToArray();
        }, stop);

        public Task AddStep(byte[] step, CancellationToken stop) => Alone(async () =>
        {
            if (!(await AllSteps(stop).ConfigureAwait(false)).TryGetValue(SyncBytes.ToHex(SyncCrypto.Sha256(step)), out var there) || !there.Mine) await PutSteps(new[] { step }, stop).ConfigureAwait(false);
            return true;
        }, stop);

        private async Task<Dictionary<string, (byte[] Step, bool Mine)>> AllSteps(CancellationToken stop)
        {
            var steps = new Dictionary<string, (byte[] Step, bool Mine)>(StringComparer.Ordinal);
            foreach (string device in await Everybody(stop).ConfigureAwait(false))
                foreach (var f in (await _files.List(device + "/s", stop).ConfigureAwait(false)).Where(f => Whole(f, Counted + Named)).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    string path = device + "/s/" + f.Name;
                    if (!_steps.TryGetValue(path, out var step))
                    {
                        if (Frame.Inside(Frame.Step, (await ReadNow(path, stop).ConfigureAwait(false)).Bytes) is not { } read) continue;
                        _steps[path] = step = read;
                    }
                    string id = SyncBytes.ToHex(SyncCrypto.Sha256(step));
                    steps[id] = (step, device == _me || steps.TryGetValue(id, out var other) && other.Mine);
                }
            return steps;
        }

        private async Task PutSteps(IReadOnlyList<byte[]> steps, CancellationToken stop)
        {
            var had = await Begin(new Mark(), stop).ConfigureAwait(false);
            foreach (var step in steps) had.Files.Add(await PutNew("s/", ++_count, Frame.Around(Frame.Step, step), stop).ConfigureAwait(false));
            await Say(had, stop).ConfigureAwait(false);
        }

        // ---- boxes ----

        public Task<byte[]?> ReadBox(byte[] number, CancellationToken stop, Func<byte[], bool>? opens = null) => Alone<byte[]?>(async () =>
        {
            byte[]? found = null; bool fromEntry = false, newer = false;
            foreach (var f in (await _files.List("", stop).ConfigureAwait(false)).Where(f => !f.IsFolder))
            {
                bool entry = IsEntry(f.Name), box = f.Name.StartsWith("b", StringComparison.Ordinal) && IsHex(f.Name.Substring(1), Named);
                bool wanted = (entry || box) && f.Name.Substring(1, Named) == Short(number);
                if (!box && !wanted) continue;
                byte[]? file = (await ReadNow(f.Name, stop).ConfigureAwait(false)).Bytes;
                if (Frame.Inside(Frame.Box, file) is not { } inside) { newer |= wanted && Frame.IsNewer(file); continue; }
                long until; byte[] bytes;
                try { var from = new SyncReader(inside); until = from.Number(); bytes = from.Bytes(); }
                catch (SyncFormatException) { continue; }
                if (box && Now().Ticks - until > ClocksDiffer.Ticks) await IfPossible(() => _files.Delete(f.Name, stop)).ConfigureAwait(false);
                else if (wanted && !fromEntry && opens?.Invoke(bytes) != false) { found = bytes; fromEntry = entry; }
            }
            // Only if none of them is the right one.
            return found ?? (newer ? throw new SyncPlaceException(SyncProblem.Newer) : (byte[]?)null);
        }, stop);

        public Task WriteBox(byte[] number, byte[]? bytes, TimeSpan keep, CancellationToken stop) => Alone(async () =>
        {
            string name = "b" + Short(number);
            await (bytes == null ? _files.Delete(name, stop) : _files.Write(name, Box((Now() + keep).Ticks, bytes), stop)).ConfigureAwait(false);
            return true;
        }, stop);

        public Task Paper(byte[] device, byte[] pass, byte[] box, byte[] entry, CancellationToken stop) => Alone(async () =>
        {
            await _files.Write("r" + Short(box) + Short(device), Box(0, entry), stop).ConfigureAwait(false);
            return true;
        }, stop);

        public Task LockOut(byte[] device, CancellationToken stop) => Alone(async () =>
        {
            foreach (var f in (await _files.List("", stop).ConfigureAwait(false)).Where(f => !f.IsFolder && IsEntry(f.Name) && f.Name.EndsWith(Short(device), StringComparison.Ordinal)))
                await _files.Delete(f.Name, stop).ConfigureAwait(false);
            return true;
        }, stop);

        private static bool IsEntry(string name) => name.StartsWith("r", StringComparison.Ordinal) && IsHex(name.Substring(1), 2 * Named);
        private static byte[] Box(long until, byte[] bytes) { var to = new MemoryStream(); to.Number(until); to.Bytes(bytes); return Frame.Around(Frame.Box, to.ToArray()); }

        // ---- names ----

        private static string Short(byte[] number) => number?.Length == 32 ? SyncBytes.ToHex(number).Substring(0, Named) : throw new ArgumentException("A number has 32 bytes.");
        private static string Hex(int number) => number.ToString("x8", CultureInfo.InvariantCulture);
        private static long FromHex(string hex) => long.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        private static bool IsHex(string name, int length) => name.Length == length && name.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        private static bool IsUnfinished(string name) => name.StartsWith(SyncDisk.Unfinished, StringComparison.Ordinal) && IsHex(name.Substring(SyncDisk.Unfinished.Length), 32);
        private static bool IsItems(string file) => file.StartsWith("i/", StringComparison.Ordinal);
        /// <summary>One of ours, and all of it is there.</summary>
        private static bool Whole(SyncListed f, int before) => !f.IsFolder && IsHex(f.Name, before + Sized) && LengthOf(f.Name) == f.Length;
        private static long LengthOf(string file) => FromHex(file.Substring(file.Length - Sized));
        private static long WhenOf(string file) => FromHex(file.Substring(2, Counted));

        // ---- reading and writing ----

        private async Task<IReadOnlyList<string>> Everybody(CancellationToken stop) =>
            (await _files.List(_copy, stop).ConfigureAwait(false)).Where(f => f.IsFolder && IsHex(f.Name, Named)).Select(f => _copy + "/" + f.Name).OrderBy(f => f, StringComparer.Ordinal).ToArray();

        /// <summary>Throws if the whole folder isn't there.</summary>
        private Task IsThere(CancellationToken stop) => _files.List("", stop);

        /// <summary>No device writes anything near these lengths. Whatever is longer was put there by somebody else, and only fills the memory.</summary>
        private Task<byte[]?> Read(string path, CancellationToken stop)
        {
            const int mega = 1024 * 1024; int at = path.LastIndexOf('/');
            return _files.Read(path, at < 0 || path[at - 1] == 's' ? mega : path[at - 1] == 'p' ? 5 * mega : 2 * MostInOne, stop);
        }

        /// <summary>Not read if somebody has it open, or if it lies online only and there's no connection.</summary>
        private async Task<(bool Read, byte[]? Bytes)> ReadNow(string path, CancellationToken stop)
        {
            try { return (true, await Read(path, stop).ConfigureAwait(false)); }
            catch (SyncPlaceException ex) when (ex.Problem == SyncProblem.Unreachable)
            {
                await IsThere(stop).ConfigureAwait(false);
                return (false, null);
            }
        }

        /// <summary>Read, with null: all of it was read, and it's damaged.</summary>
        private async Task<(bool Read, IReadOnlyList<SealedItem>? Items)> Items(string path, CancellationToken stop)
        {
            var (read, bytes) = await ReadNow(path, stop).ConfigureAwait(false);
            if (!read || bytes == null) return (false, null);
            if (Frame.Inside(Frame.Items, bytes) is not { } inside) return (true, null);
            try
            {
                var from = new SyncReader(inside); var items = new List<SealedItem>();
                for (int left = from.Many(2); left > 0; left--) items.Add(new SealedItem(from.Bytes(), from.Bytes()));
                return (true, items);
            }
            catch (SyncFormatException) { return (true, null); }
        }

        /// <summary>For what isn't needed now, such as on a full disk. Reading goes on without it.</summary>
        private static async Task IfPossible(Func<Task> what)
        {
            try { await what().ConfigureAwait(false); }
            catch (SyncPlaceException) { }
        }

        // One thing at a time on this device, because h and u are read, changed and written again.
        private async Task<T> Alone<T>(Func<Task<T>> what, CancellationToken stop)
        {
            await _one.WaitAsync(stop).ConfigureAwait(false);
            try { return await what().ConfigureAwait(false); }
            finally { _one.Release(); }
        }

        // ---- what's in the files ----

        /// <summary>Each file ends with its SHA-256, so one that a program is still filling, or has mixed up, is seen too. What's inside is encrypted already.</summary>
        private static class Frame
        {
            internal const byte Items = 1, Part = 2, Step = 3, Box = 4, List = 5, Use = 6;
            internal const int Least = 6 + 32;
            private static readonly byte[] Start = { 0xD7, 0x4B, 0x53, 0xF1 };

            internal static byte[] Around(byte kind, byte[] inside)
            {
                var to = new MemoryStream(inside.Length + Least);
                to.Raw(Start); to.WriteByte(1); to.WriteByte(kind); to.Raw(inside);
                to.Raw(SyncCrypto.Sha256(to.ToArray()));
                return to.ToArray();
            }

            /// <summary>
            /// Null if it isn't there, isn't whole or has a later format. Nobody needs a key for this much, so one such file must never
            /// stop anything. A device with a newer app says so in an item of its own.
            /// </summary>
            internal static byte[]? Inside(byte kind, byte[]? file) => IsWhole(file) && file![4] == 1 && file[5] == kind ? SyncBytes.Cut(file, 6, file.Length - Least) : null;
            internal static bool IsNewer(byte[]? file) => IsWhole(file) && file![4] != 1;
            private static bool IsWhole(byte[]? file) => file != null && file.Length >= Least && Start.SequenceEqual(file.Take(Start.Length))
                && SyncBytes.Compare(SyncCrypto.Sha256(SyncBytes.Cut(file, 0, file.Length - 32)), SyncBytes.Cut(file, file.Length - 32, 32)) == 0;
        }

        /// <summary>h: the files with items and steps that this device has put there.</summary>
        private sealed class Had
        {
            internal long Count;
            /// <summary>How many files there were after all of them were put together the last time.</summary>
            internal long Whole;
            internal readonly SortedSet<string> Files = new SortedSet<string>(StringComparer.Ordinal);
            internal byte[] ToBytes()
            {
                var to = new MemoryStream(); to.Number(Count); to.Number(Whole); to.Number(Files.Count);
                foreach (string f in Files) to.Text(f);
                return Frame.Around(Frame.List, to.ToArray());
            }
            internal static Had? From(byte[]? file)
            {
                if (Frame.Inside(Frame.List, file) is not { } inside) return null;
                try
                {
                    var from = new SyncReader(inside); var had = new Had { Count = from.Number(), Whole = from.Number() };
                    // Anybody who can write here can put a name in. One that no device makes would lead somewhere else, and that's never read or deleted.
                    for (int left = from.Many(1); left > 0; left--) if (from.Text() is var f && (IsOwn(f) || IsLess(f))) had.Files.Add(f);
                    return had;
                }
                catch (SyncFormatException) { return null; }
            }
            private static bool IsOwn(string f) => (IsItems(f) || f.StartsWith("s/", StringComparison.Ordinal)) && IsHex(f.Substring(2), Counted + Named + Sized) && WhenOf(f) is >= 0 and <= MostCount;
            /// <summary><see cref="Less"/></summary>
            private static bool IsLess(string f) => f.Split('<') is { Length: 2 } two && two[0].StartsWith("h", StringComparison.Ordinal) && IsNumber(two[0].Substring(1)) && IsNumber(two[1]);
            private static bool IsNumber(string text) => text.Length is > 0 and < 20 && text.All(c => c >= '0' && c <= '9');
        }

        /// <summary>u: the big files this device counts on, and those it has let go of, with the time by its own clock.</summary>
        private sealed class Uses
        {
            internal const long Needed = 0, Whole = 1;
            internal readonly SortedDictionary<string, long> All = new SortedDictionary<string, long>(StringComparer.Ordinal);
            internal byte[] ToBytes()
            {
                var to = new MemoryStream(); to.Number(All.Count);
                foreach (var u in All) { to.Text(u.Key); to.Number(u.Value); }
                return Frame.Around(Frame.Use, to.ToArray());
            }
            internal static Uses? From(byte[]? file)
            {
                if (Frame.Inside(Frame.Use, file) is not { } inside) return null;
                try
                {
                    var from = new SyncReader(inside); var uses = new Uses();
                    for (int left = from.Many(2); left > 0; left--) { string f = from.Text(); uses.All[f] = from.Number(); }
                    return uses;
                }
                catch (SyncFormatException) { return null; }
            }
        }

        /// <summary>What the app keeps for this device between two times. The sets hold the first 12 bytes of a SHA-256, in hex.</summary>
        private sealed class Mark
        {
            /// <summary>The highest count that lay there, in h or in a file's name.</summary>
            internal long Count;
            /// <summary>The files that were read and are still there, what's gone and has been reported, and the devices that were there.</summary>
            internal readonly HashSet<string> Read = Set(), Reported = Set(), Known = Set();
            private static HashSet<string> Set() => new HashSet<string>(StringComparer.Ordinal);
            internal static string IdOf(string what) => SyncBytes.ToHex(SyncCrypto.Sha256(SyncBytes.Utf8.GetBytes(what))).Substring(0, 24);

            internal byte[] ToBytes()
            {
                var to = new MemoryStream(); to.WriteByte(1); to.Number(Count);
                foreach (var set in new[] { Read, Reported, Known })
                {
                    to.Number(set.Count);
                    foreach (string id in set.OrderBy(i => i, StringComparer.Ordinal)) to.Raw(SyncBytes.FromHex(id) ?? throw SyncReader.Damaged());
                }
                return to.ToArray();
            }
            /// <summary>One that can't be read means from the start.</summary>
            internal static Mark From(byte[]? bytes)
            {
                if (bytes == null) return new Mark();
                try
                {
                    var from = new SyncReader(bytes); var mark = new Mark();
                    if (from.One() != 1) return mark;
                    mark.Count = from.Number();
                    foreach (var set in new[] { mark.Read, mark.Reported, mark.Known }) for (int left = from.Many(12); left > 0; left--) set.Add(SyncBytes.ToHex(from.Raw(12)));
                    return mark;
                }
                catch (SyncFormatException) { return new Mark(); }
            }
        }
    }
}
