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
    ///   (copy)/(device)/h                                 the device's list of the files in i and s, signed by it
    ///   (copy)/(device)/u                                 the same for p, with the big files it needs, and since when it doesn't need others anymore
    ///   (copy)/m                                          a marker, because a folder that isn't connected can look like an empty one
    ///   b(number)                                         a box, where a new device finds it that doesn't know the copy yet
    ///   r(number)(device)                                 a recovery code's entry
    ///
    /// All names are hex digits: numbers made with the sync key, random ones and counts.
    ///
    /// Anybody who can write to the folder can put anything there, or take it away. So a device goes by what it has written down
    /// about its own files in the app's store (<see cref="ISyncRecord"/>), and by the signed lists of the others.
    /// </summary>
    public sealed class SyncFolder : ISyncPlace
    {
        private const int Named = 32, Counted = 16, Sized = 8;
        /// <summary>A file with more than one item is at most about this long, so nobody needs much memory to read one.</summary>
        private const int MostInOne = 8 * 1024 * 1024;
        private const int Together = 8;
        private static readonly int[] Levels = { 32 * 1024, 256 * 1024, 2 * 1024 * 1024 };
        /// <summary>No device ever gets near this. Whatever counts higher isn't one of ours, and there's room above it.</summary>
        private const long MostCount = 1L << 52;
        private const string Items_ = "h", Big = "u";

        /// <summary>How long a big file stays after its device stopped needing it. Another device may name it and not have said so yet.</summary>
        internal TimeSpan Stays = TimeSpan.FromDays(7);
        /// <summary>A box is still found this long after its time, because two devices' clocks can differ.</summary>
        internal TimeSpan ClocksDiffer = TimeSpan.FromDays(1);
        /// <summary>When a file that has its full length and still can't be used is read again. A program may be filling it.</summary>
        internal TimeSpan TryAgain = TimeSpan.FromMinutes(5);
        /// <summary>How often a few of this device's older files are read again, to see whether they're still right.</summary>
        internal TimeSpan LookAgain = TimeSpan.FromHours(1);
        internal TimeSpan Pause = TimeSpan.FromSeconds(30);
        internal Func<DateTime> Now = () => DateTime.UtcNow;

        private readonly ISyncFiles _files;
        private readonly string _copy, _me;
        private readonly Func<ISyncRecord?> _record = () => null;
        private readonly SemaphoreSlim _one = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, DateTime> _bad = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> _steps = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        /// <summary>The files this device has written since the app started. It knows what's in them.</summary>
        private readonly HashSet<string> _written = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Big files whose use couldn't be written down yet.</summary>
        private readonly HashSet<string> _need = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The highest count that another device's list of big files has had here.</summary>
        private readonly Dictionary<string, long> _newest = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTime> _looks = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly Random _any = new Random();

        /// <param name="way">Google Drive holds the same files.</param>
        public SyncFolder(ISyncFiles files, SyncDoor door, SyncWay way = SyncWay.Folder) : this(files, door.Copy, door.Device, way) => _record = () => door.Record;
        /// <summary>Only for reading.</summary>
        /// <param name="copy"><see cref="SyncKeys.NumberOfCopy"/></param>
        /// <param name="device"><see cref="SyncKeys.NumberOfDevice"/> of this device.</param>
        internal SyncFolder(ISyncFiles files, byte[] copy, byte[] device, SyncWay way = SyncWay.Folder) : this(files, Short(copy), way) => _me = _copy + "/" + Short(device);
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
            await Connected(false, stop).ConfigureAwait(false);
            var mark = Mark.From(since); var next = new Mark(); var devices = await Everybody(stop).ConfigureAwait(false);
            var own = new Page(); var says = new Dictionary<string, Page>(StringComparer.Ordinal); bool behind = false; int late = 0; var damaged = new HashSet<string>(StringComparer.Ordinal); var apart = new HashSet<string>(StringComparer.Ordinal);
            if (_record() != null)
            {
                await SayNeeds(stop).ConfigureAwait(false);
                var gone = new List<string>();
                own = await Look(Items_, mark, gone, stop).ConfigureAwait(false);
                await Look(Big, mark, gone, stop).ConfigureAwait(false);
                next.Reported.UnionWith(gone.Select(Mark.IdOf));
                (behind, late) = await Others(mark, next, devices, says, apart, stop).ConfigureAwait(false);
            }
            else if (since != null)
            {
                // Locked: nothing can be looked up or checked, but a device's list that's gone can be seen.
                var present = new HashSet<string>(StringComparer.Ordinal); foreach (string d in devices) if (d != _me && (await _files.List(d, stop).ConfigureAwait(false)).Any(f => f.Name == Items_)) present.Add(Mark.IdOf(d));
                next.Known.UnionWith(mark.Known); next.Reported.UnionWith(mark.Known.Where(k => !present.Contains(k))); foreach (var c in mark.Counts) next.Counts[c.Key] = c.Value;
            }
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
                if (says.TryGetValue(device, out var said))
                {
                    var here = new HashSet<string>(there.Where(f => Whole(f, Counted + Named)).Select(f => "i/" + f.Name), StringComparer.Ordinal);
                    late += said.All.Keys.Count(f => IsItems(f) && !here.Contains(f));
                }
                foreach (var file in there.Where(f => !f.IsFolder && f.Length > Frame.Least && !IsUnfinished(f.Name)).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    string path = device + "/i/" + file.Name, id = Mark.IdOf(path + ":" + file.Length);
                    // In its own folder only what it has put there itself. Anything else would count as delivered, and nobody would notice when it goes.
                    if (device == _me && _record() != null && !own.Has("i/" + file.Name)) continue;
                    if (mark.Read.Contains(id) || _written.Contains(path)) { next.Read.Add(id); continue; }
                    // One with another name can be a copy that a sync program made. It's as good as any, if all of it is there.
                    bool ours = IsHex(file.Name, Counted + Named + Sized);
                    if (!ours && device == _me) continue;
                    if (ours ? LengthOf(file.Name) != file.Length : file.Length > 2L * MostInOne) continue;
                    if (_bad.TryGetValue(id, out var until) && Now() < until) { Unread(); continue; }
                    if (size > 0 && size + file.Length > MostInOne) { more = true; continue; }
                    var (read, found) = await Items(path, stop).ConfigureAwait(false);
                    if (!read) continue;
                    if (found == null) { _bad[id] = Now() + TryAgain; Unread(); continue; }
                    items.AddRange(found); size += file.Length; next.Read.Add(id);

                    void Unread() { if (!ours) return; unread++; damaged.Add(IdIn(device)); }
                }
            }
            return new SyncFound(items, next.ToBytes(), more, lost) { Unread = unread, Late = late, Behind = behind, Damaged = damaged, Apart = apart };
        }, stop);

        /// <summary>
        /// Compares this device's files with what it has written down, which is the only thing that can tell when they're gone or
        /// aren't the same anymore. A new one is read back once, because a NAS can keep the length of a file and lose the rest.
        /// </summary>
        private async Task<Page> Look(string page, Mark mark, List<string> gone, CancellationToken stop)
        {
            var own = await Mine(page, stop).ConfigureAwait(false); var there = await Listed(page, stop).ConfigureAwait(false);
            foreach (var f in own.All.ToArray())
            {
                bool any = there.TryGetValue(f.Key, out long length), whole = any && length == LengthOf(f.Key);
                if (f.Value.State != State.Leaving)
                {
                    if (mark.Reported.Contains(Mark.IdOf(f.Key)) || f.Value.State == State.Planned && !whole) { own.Said &= !own.Has(f.Key); f.Value.State = State.Leaving; own.Changed = true; }
                    else if (!whole) { gone.Add(f.Key); continue; }
                    else if (f.Value.State == State.Planned) { f.Value.State = State.There; own.Changed = true; }
                    if (f.Value.State == State.There && !await IsRight(f.Key, f.Value).ConfigureAwait(false)) gone.Add(f.Key);
                }
                if (f.Value.State != State.Leaving) continue;
                if (any && !await Off(f.Key, stop).ConfigureAwait(false)) continue;
                own.All.Remove(f.Key); own.Changed = true;
            }
            // Now and then a few of the older ones, in no order, so that it doesn't matter how long the app is open.
            if (!_looks.TryGetValue(page, out var at)) _looks[page] = Now() + TimeSpan.FromTicks(LookAgain.Ticks / 6);
            else if (Now() >= at)
            {
                _looks[page] = Now() + LookAgain; long size = 0; int files = 0;
                foreach (var f in own.All.Where(f => f.Value.State == State.Read && !gone.Contains(f.Key)).OrderBy(_ => _any.Next()).ToArray())
                {
                    if (files++ == 50 || size > 0 && size + LengthOf(f.Key) > 2 * MostInOne) break;
                    size += LengthOf(f.Key); if (!await IsRight(f.Key, f.Value).ConfigureAwait(false)) gone.Add(f.Key);
                }
            }
            if (page == Big && own.Needs.Any(u => u.Value <= Page.Whole))
            {
                var parts = await Parts(stop, own).ConfigureAwait(false);
                foreach (var u in own.Needs.Where(u => u.Value <= Page.Whole).ToArray())
                {
                    bool whole = There(parts, u.Key).Whole;
                    if (!whole && u.Value == Page.Whole) gone.Add("p" + u.Key);
                    if (whole && u.Value == Page.Needed) { own.Needs[u.Key] = Page.Whole; own.Changed = true; own.Said = false; }
                }
            }
            if (own.Changed) await Keep(own, stop).ConfigureAwait(false);
            if (!own.Said) await IfPossible(() => Say(own, stop)).ConfigureAwait(false);
            return own;

            async Task<bool> IsRight(string file, Filed what)
            {
                var (read, bytes) = await ReadNow(_me + "/" + file, stop).ConfigureAwait(false); if (!read) return true;
                if (bytes == null || SyncBytes.Compare(SyncCrypto.Sha256(bytes), what.Hash) != 0) { _written.Remove(_me + "/" + file); return false; }
                if (what.State != State.Read) { what.State = State.Read; own.Changed = true; }
                return true;
            }
        }

        /// <summary>
        /// What the other devices say about their files. A device that's gone may never come back, and then this one is maybe the last
        /// that has its items. So that's a loss too.
        /// </summary>
        /// <returns>Whether somebody knows a newer device list, and how many lists should be there and aren't yet.</returns>
        private async Task<(bool Behind, int Late)> Others(Mark mark, Mark next, IReadOnlyList<string> devices, Dictionary<string, Page> says, HashSet<string> apart, CancellationToken stop)
        {
            bool behind = false; int late = 0; var present = new HashSet<string>(StringComparer.Ordinal); var belong = await Belong(devices, stop).ConfigureAwait(false);
            // After an old backup came back, this device's own list can say so too.
            behind |= (await Said(_me, Items_, stop).ConfigureAwait(false)).Behind;
            foreach (string device in devices.Where(d => d != _me && belong[d] != false))
            {
                string id = Mark.IdOf(device); mark.Counts.TryGetValue(id, out long known); next.Counts[id] = known;
                if (!(await _files.List(device, stop).ConfigureAwait(false)).Any(f => f.Name == Items_)) continue;
                present.Add(id); if (belong[device] == null) continue;
                var (read, isBehind, isApart, page) = await Said(device, Items_, stop).ConfigureAwait(false); if (!read) continue;
                behind |= isBehind; if (isApart) apart.Add(IdIn(device));
                // One that's older than what was here already is a copy that somebody or some program put back.
                if (page == null || page.Count < known) { late++; continue; }
                next.Counts[id] = page.Count; says[device] = page;
            }
            // A device that was removed isn't missed.
            var off = new HashSet<string>(devices.Where(d => belong[d] == false).Select(Mark.IdOf), StringComparer.Ordinal);
            next.Known.UnionWith(mark.Known.Where(k => !off.Contains(k)).Concat(present));
            next.Reported.UnionWith(next.Known.Where(k => !present.Contains(k)));
            return (behind, late);
        }

        /// <summary>
        /// The items are there now, but only the next <see cref="Fetch"/> gives a mark that knows of it, after it has read them back.
        /// So they're <see cref="SyncBook.Delivered(SyncWay, SyncEntry)"/> once that Fetch came back without Lost, in the transaction
        /// that keeps its mark. Until then they may be stored twice, which does no harm.
        /// </summary>
        public Task<IReadOnlyList<bool>> Store(IReadOnlyList<SealedItem> items, byte[]? since, CancellationToken stop) => Alone<IReadOnlyList<bool>>(async () =>
        {
            if (items.Count == 0) return Array.Empty<bool>();
            var own = await Begin(stop).ConfigureAwait(false);
            for (int at = 0; at < items.Count;)
            {
                var some = new List<SealedItem>(); long size = 0;
                do { some.Add(items[at]); size += items[at++].Bytes.Length; } while (at < items.Count && size + items[at].Bytes.Length <= MostInOne);
                await Put(own, some, ++own.Count, stop).ConfigureAwait(false);
            }
            await Say(own, stop).ConfigureAwait(false);
            // The items are there now. What follows only keeps the folder small.
            await IfPossible(() => PutTogether(own, stop)).ConfigureAwait(false);
            await IfPossible(() => LetGo(Array.Empty<string>(), stop)).ConfigureAwait(false);
            return items.Select(_ => true).ToArray();
        }, stop);

        public Task Drop(IReadOnlyList<byte[]> items, CancellationToken stop) => Alone(async () =>
        {
            await Connected(false, stop).ConfigureAwait(false);
            var without = new HashSet<string>(items.Select(SyncBytes.ToHex), StringComparer.Ordinal); if (without.Count == 0) return true;
            var own = await Mine(Items_, stop).ConfigureAwait(false); var old = new List<string>();
            foreach (string file in own.Here.Where(IsItems).ToArray())
            {
                var (read, inside) = await Items(_me + "/" + file, stop).ConfigureAwait(false);
                if (!read) throw new SyncPlaceException(SyncProblem.Unreachable);
                if (inside == null || !inside.Any(i => without.Contains(SyncBytes.ToHex(i.Number)))) continue;
                var rest = inside.Where(i => !without.Contains(SyncBytes.ToHex(i.Number))).ToArray();
                if (rest.Length > 0) await Put(own, rest, WhenOf(file), stop).ConfigureAwait(false);
                old.Add(file);
            }
            if (old.Count > 0) await Replace(own, old, stop).ConfigureAwait(false);
            return true;
        }, stop);

        // ---- whether it's the right folder ----

        /// <summary>It's known that the marker was there, so it's missed when it isn't.</summary>
        private bool _marked;
        private const string Marker = "m";
        /// <summary>
        /// A NAS or a stick that isn't mounted can look like an empty folder. Everything would go there again then, onto the
        /// computer's own disk, and nobody would see that the devices aren't in sync anymore. So once this device has seen the
        /// marker, it writes nothing without it, and only a person says that the folder is to be filled again.
        /// </summary>
        private async Task Connected(bool writes, CancellationToken stop)
        {
            if (_record() == null) return;
            var (read, marker) = await ReadNow(_copy + "/" + Marker, stop).ConfigureAwait(false); if (!read || marker != null && _marked) return;
            _marked = await In(p => p.Get(Way, Marker) != null, stop).ConfigureAwait(false);
            if (marker == null)
            {
                // The marker alone can get lost too, and then the rest is still there.
                if (_marked && !(await _files.List(_me, stop).ConfigureAwait(false)).Any(f => f.Name == Items_)) throw new SyncPlaceException(SyncProblem.Emptied);
                if (!_marked && !writes) return;
                await _files.Write(_copy + "/" + Marker, Frame.Around(Frame.Marker, SyncBytes.Utf8.GetBytes(_copy)), stop).ConfigureAwait(false);
            }
            if (!_marked) _marked = await In(p => { p.Put(Way, Marker, new byte[] { 1 }); return true; }, stop).ConfigureAwait(false);
        }
        /// <summary>Somebody has said that this folder is the right one, and that it's to have everything again.</summary>
        internal Task FillAgain(CancellationToken stop) => Alone(async () =>
        {
            await _files.Write(_copy + "/" + Marker, Frame.Around(Frame.Marker, SyncBytes.Utf8.GetBytes(_copy)), stop).ConfigureAwait(false); return true;
        }, stop);

        // ---- this device's own files ----

        /// <summary>
        /// What this device has written down. If the signed list in the folder counts higher, the app's store is older than that, for
        /// example a backup that came back, and nobody else can have signed it.
        /// </summary>
        private async Task<Page> Mine(string page, CancellationToken stop)
        {
            var (read, file) = await ReadNow(_me + "/" + page, stop).ConfigureAwait(false);
            return await In(p =>
            {
                var own = Page.From(p.Get(Way, page), true) ?? new Page(); own.Name = page;
                SyncPages.Claim? list = null; Page? there = Frame.Inside(Frame.List, file) is { } inside && Open(p, _me, page, inside, out list, out byte[] bytes) ? Page.From(bytes, false) : null;
                if (there != null && there.Count > own.Count)
                {
                    foreach (var f in own.All.Where(f => f.Value.State == State.Planned)) there.All[f.Key] = f.Value;
                    own = there; own.Name = page; own.Changed = true;
                }
                own.Behind = list != null && (list.IsNewer || list.IsAnother);
                own.Said = !read || own.Count == 0 && own.All.Count == 0 && own.Needs.Count == 0 || there?.Count == own.Count && own.List == p.Number && SyncBytes.Compare(own.Hash, p.Hash) == 0;
                return own;
            }, stop).ConfigureAwait(false);
        }

        /// <summary>Before it writes anything with items or steps.</summary>
        private async Task<Page> Begin(CancellationToken stop)
        {
            await Connected(true, stop).ConfigureAwait(false);
            var own = await Mine(Items_, stop).ConfigureAwait(false);
            // From its first file on, the others can see what this device needs.
            var big = await Mine(Big, stop).ConfigureAwait(false); if (big.Count == 0) await Say(big, stop).ConfigureAwait(false);
            await IfPossible(() => Tidy(stop)).ConfigureAwait(false);
            return own;
        }

        private Task<bool> Keep(Page own, CancellationToken stop) { own.Changed = false; return In(p => { p.Put(Way, own.Name, own.ToBytes(true)); return true; }, stop); }

        /// <summary>Tells the others, with a count that's higher every time.</summary>
        private async Task Say(Page own, CancellationToken stop)
        {
            // Its own list there was made with a key that isn't here. What it says would be lost, and it can be read once the step is here.
            if (own.Behind) throw new SyncPlaceException(SyncProblem.Behind);
            own.Count++; own.Changed = false;
            byte[] page = await In(p => { own.List = p.Number; own.Hash = p.Hash; p.Put(Way, own.Name, own.ToBytes(true)); return p.Seal(own.Name, IdIn(_me), own.ToBytes(false)); }, stop).ConfigureAwait(false);
            await _files.Write(_me + "/" + own.Name, Frame.Around(Frame.List, page), stop).ConfigureAwait(false);
            own.Said = true;
        }

        /// <summary>First the new ones are there, then the list names them, and then the old ones go. It may end anywhere in between.</summary>
        private async Task Replace(Page own, IReadOnlyList<string> old, CancellationToken stop)
        {
            foreach (string file in old) own.All[file].State = State.Leaving;
            await Say(own, stop).ConfigureAwait(false);
            foreach (string file in old) { await _files.Delete(_me + "/" + file, stop).ConfigureAwait(false); own.All.Remove(file); }
            await Keep(own, stop).ConfigureAwait(false);
        }
        private async Task<bool> Off(string file, CancellationToken stop)
        {
            try { await _files.Delete(_me + "/" + file, stop).ConfigureAwait(false); return true; }
            catch (SyncPlaceException) { return false; }
        }

        private Task<string> Put(Page own, IReadOnlyList<SealedItem> items, long when, CancellationToken stop)
        {
            var to = new MemoryStream(); to.Number(items.Count);
            foreach (var i in items) { to.Bytes(i.Number); to.Bytes(i.Bytes); }
            return PutNew(own, "i/", when, Frame.Around(Frame.Items, to.ToArray()), stop);
        }
        private Task<string> PutNew(Page own, string folder, long when, byte[] bytes, CancellationToken stop) =>
            Put(own, folder + when.ToString("x16", CultureInfo.InvariantCulture) + SyncBytes.ToHex(SyncCrypto.Random(Named / 2)) + Hex(bytes.Length), bytes, stop);
        /// <summary>It's written down before it's there, so there's never a file of its own that this device doesn't know.</summary>
        private async Task<string> Put(Page own, string file, byte[] bytes, CancellationToken stop)
        {
            if (own.Behind) throw new SyncPlaceException(SyncProblem.Behind);
            var filed = own.All[file] = new Filed(SyncCrypto.Sha256(bytes), State.Planned);
            await Keep(own, stop).ConfigureAwait(false);
            await _files.Write(_me + "/" + file, bytes, stop).ConfigureAwait(false);
            filed.State = State.There; own.Changed = true;
            _written.Add(_me + "/" + file);
            return file;
        }

        /// <summary>
        /// Many small files become few, so a new device reads little twice. It always takes the newest ones in a row, because of
        /// two states of an item the newer one stays. When there are far more than after the last time, it takes all of them.
        /// </summary>
        private async Task PutTogether(Page own, CancellationToken stop)
        {
            foreach (int most in Levels)
            {
                var newest = own.Here.Where(IsItems).OrderByDescending(f => f, StringComparer.Ordinal).TakeWhile(f => LengthOf(f) <= most).ToArray();
                if (newest.Length >= Together && !await Merge(own, newest, false, stop).ConfigureAwait(false)) return;
            }
            var all = own.Here.Where(IsItems).OrderByDescending(f => f, StringComparer.Ordinal).ToArray();
            if (all.Length > 2 * own.AsOne + Together * Levels.Length) await Merge(own, all, true, stop).ConfigureAwait(false);
        }

        private async Task<bool> Merge(Page own, IReadOnlyList<string> newestFirst, bool whole, CancellationToken stop)
        {
            long when = WhenOf(newestFirst[0]), size = 0; int files = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal); var some = new List<SealedItem>();
            async Task Flush() { await Put(own, some, when, stop).ConfigureAwait(false); files++; some.Clear(); size = 0; }
            // All of them are looked at before anything is written, or a damaged one would leave a file for nothing every time.
            foreach (string file in newestFirst)
            {
                var (read, bytes) = await ReadNow(_me + "/" + file, stop).ConfigureAwait(false);
                if (!read) return false;
                if (bytes != null && SyncBytes.Compare(SyncCrypto.Sha256(bytes), own.All[file].Hash) == 0) continue;
                // The next Fetch sees that too, and its items are sent again.
                own.All[file].State = State.There; await Keep(own, stop).ConfigureAwait(false); return false;
            }
            foreach (string file in newestFirst)
            {
                var (read, items) = await Items(_me + "/" + file, stop).ConfigureAwait(false);
                if (!read || items == null) return false;
                foreach (var i in items.Where(i => seen.Add(SyncBytes.ToHex(i.Number))))
                {
                    if (some.Count > 0 && size + i.Bytes.Length > MostInOne) await Flush().ConfigureAwait(false);
                    some.Add(i); size += i.Bytes.Length;
                }
            }
            if (some.Count > 0) await Flush().ConfigureAwait(false);
            if (whole) own.AsOne = files;
            await Replace(own, newestFirst, stop).ConfigureAwait(false);
            return true;
        }

        /// <summary>What lies in this device's folder under a name of ours, with its length.</summary>
        private async Task<Dictionary<string, long>> Listed(string page, CancellationToken stop)
        {
            var all = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (string folder in page == Big ? new[] { "p" } : new[] { "i", "s" })
                foreach (var f in await _files.List(_me + "/" + folder, stop).ConfigureAwait(false)) if (!f.IsFolder) all[folder + "/" + f.Name] = f.Length;
            return all;
        }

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
            await Connected(false, stop).ConfigureAwait(false);
            var parts = await Parts(stop).ConfigureAwait(false);
            var there = files.Select(f => There(parts, Short(f))).ToArray();
            // Another device's file is as good as one of its own, but that device has to know that somebody counts on it.
            _need.UnionWith(files.Where((_, i) => there[i].Parts > 0).Select(Short));
            await SayNeeds(stop).ConfigureAwait(false);
            return there;
        }, stop);

        public Task<byte[]?> LoadPart(byte[] file, int part, CancellationToken stop, Func<byte[], bool>? opens = null) => Alone<byte[]?>(async () =>
        {
            foreach (var p in (await Parts(stop).ConfigureAwait(false))[Short(file)].Where(p => p.Number == part))
            {
                byte[]? all = (await ReadNow(p.Path, stop).ConfigureAwait(false)).Bytes;
                if (all != null && SyncBytes.Compare(SyncCrypto.Sha256(all), p.Hash) == 0 && Frame.Inside(Frame.Part, all) is { } inside && opens?.Invoke(inside) != false) return inside;
            }
            return null;
        }, stop);

        // ---- what a removed device has left ----

        /// <summary>
        /// The same as <see cref="FilesThere"/>, for what lies with a removed device. It can be the only one that has a file, when an old
        /// computer goes before the others have loaded all of it. It counts for nobody but who needs it: whoever has the file still sends it.
        /// </summary>
        internal Task<IReadOnlyList<SyncFileThere>> FilesLeft(IReadOnlyList<byte[]> files, CancellationToken stop) => Alone<IReadOnlyList<SyncFileThere>>(async () =>
        {
            var parts = await PartsLeft(stop).ConfigureAwait(false); return files.Select(f => There(parts, Short(f))).ToArray();
        }, stop);
        /// <param name="opens">Nobody signs for these anymore, so all that counts is what's in them.</param>
        internal Task<byte[]?> LoadLeft(byte[] file, int part, Func<byte[], bool> opens, CancellationToken stop) => Alone<byte[]?>(async () =>
        {
            foreach (var p in (await PartsLeft(stop).ConfigureAwait(false))[Short(file)].Where(p => p.Number == part))
                if (Frame.Inside(Frame.Part, (await ReadNow(p.Path, stop).ConfigureAwait(false)).Bytes) is { } inside && opens(inside)) return inside;
            return null;
        }, stop);
        private async Task<ILookup<string, Part>> PartsLeft(CancellationToken stop)
        {
            var all = new List<Part>(); foreach (string device in await Gone(stop).ConfigureAwait(false)) all.AddRange((await _files.List(device + "/p", stop).ConfigureAwait(false)).Select(f => PartOf(device, f, null)).Where(p => p != null).Select(p => p!));
            return all.ToLookup(p => p.File, StringComparer.Ordinal);
        }
        private async Task<string[]> Gone(CancellationToken stop)
        {
            if (_record() == null) return Array.Empty<string>();
            var devices = await Everybody(stop).ConfigureAwait(false); var belong = await Belong(devices, stop).ConfigureAwait(false); return devices.Where(d => belong[d] == false).ToArray();
        }

        /// <summary>
        /// Clears the folders of removed devices, or everything they ever had would lie there forever. Whoever calls this has seen to it
        /// that what's here lies with a device that stays. The empty folders stay, and so does whatever isn't one of ours.
        /// </summary>
        /// <param name="wanted">Big files that aren't here yet. One of them keeps its folder.</param>
        /// <param name="isOver">Whether that's long enough, since this device has seen for the first time that it was removed.</param>
        internal Task ClearGone(IReadOnlyList<byte[]> wanted, Func<DateTime, bool> isOver, CancellationToken stop) => Alone(async () =>
        {
            await Connected(false, stop).ConfigureAwait(false);
            const string since = "gone:"; var need = new HashSet<string>(wanted.Select(Short), StringComparer.Ordinal); var gone = await Gone(stop).ConfigureAwait(false); Dictionary<string, (byte[] Step, bool Mine)>? steps = null;
            // Somebody can say that the other device list is right, and then one of them belongs again.
            var back = (await Everybody(stop).ConfigureAwait(false)).Except(gone).ToArray(); await In(p => { foreach (string d in back) if (p.Get(Way, since + IdIn(d)) != null) p.Put(Way, since + IdIn(d), null); return 0; }, stop).ConfigureAwait(false);
            foreach (string device in gone)
            {
                bool over = await In(p =>
                {
                    long now = Now().Ticks; if (p.Get(Way, since + IdIn(device)) is { Length: 8 } at && BitConverter.ToInt64(at, 0) is var first && first > 0 && first <= now) return isOver(new DateTime(first, DateTimeKind.Utc));
                    p.Put(Way, since + IdIn(device), BitConverter.GetBytes(now)); return false;
                }, stop).ConfigureAwait(false);
                if (!over) continue;
                var parts = await _files.List(device + "/p", stop).ConfigureAwait(false); if (parts.Any(f => PartOf(device, f, null) is { } p && need.Contains(p.File))) continue;
                // Each step is needed to read the next one, so this device has to have all of them in its own folder.
                var its = (await _files.List(device + "/s", stop).ConfigureAwait(false)).Where(f => Whole(f, Counted + Named)).Select(f => device + "/s/" + f.Name).ToArray();
                if (its.Length > 0)
                {
                    steps ??= await AllSteps(stop).ConfigureAwait(false);
                    if (its.Any(f => _steps.TryGetValue(f, out var step) && steps.TryGetValue(SyncBytes.ToHex(SyncCrypto.Sha256(step)), out var known) && !known.Mine)) continue;
                }
                // Its lists last. If it ends in between, the next time goes on.
                foreach (string folder in new[] { "/i", "/p", "/s", "" }) foreach (var f in await _files.List(device + folder, stop).ConfigureAwait(false))
                    if (!f.IsFolder && (IsUnfinished(f.Name) || (folder.Length == 0 ? f.Name is Items_ or Big : IsHex(f.Name, Named + Counted + Sized)))) await _files.Delete(device + folder + "/" + f.Name, stop).ConfigureAwait(false);
            }
            return true;
        }, stop);

        public Task SavePart(byte[] file, int part, int parts, byte[] bytes, CancellationToken stop) => Alone(async () =>
        {
            if (part < 0 || part >= parts) throw new ArgumentOutOfRangeException(nameof(part));
            await Connected(true, stop).ConfigureAwait(false);
            var own = await Mine(Big, stop).ConfigureAwait(false); byte[] all = Frame.Around(Frame.Part, bytes);
            if (!own.Needs.TryGetValue(Short(file), out long since) || since > Page.Whole) own.Needs[Short(file)] = Page.Needed;
            await Put(own, "p/" + Short(file) + Hex(part) + Hex(parts) + Hex(all.Length), all, stop).ConfigureAwait(false);
            await Say(own, stop).ConfigureAwait(false);
            _need.Remove(Short(file));
            return true;
        }, stop);

        public Task Forget(IReadOnlyList<byte[]> files, CancellationToken stop) => Alone(async () => { await Connected(false, stop).ConfigureAwait(false); await LetGo(files.Select(Short).ToArray(), stop).ConfigureAwait(false); return true; }, stop);

        private async Task LetGo(IReadOnlyList<string> files, CancellationToken stop)
        {
            _need.ExceptWith(files);
            var own = await Mine(Big, stop).ConfigureAwait(false); long now = Now().Ticks; bool changed = false; var off = new List<string>();
            foreach (string f in files)
                if (!own.Needs.TryGetValue(f, out long since) || since <= Page.Whole) { own.Needs[f] = now; changed = true; }
            var old = own.Needs.Where(u => u.Value > Page.Whole && now - u.Value >= Stays.Ticks).Select(u => u.Key).ToArray();
            if (old.Length > 0)
            {
                var mine = own.All.Keys.ToLookup(f => f.Substring(2, Named));
                var needed = new HashSet<string>(StringComparer.Ordinal); var devices = await Everybody(stop).ConfigureAwait(false); var belong = await Belong(devices, stop).ConfigureAwait(false);
                foreach (string device in devices.Where(d => d != _me && belong[d] != false))
                {
                    // One that isn't there yet, can't be read or is older than the last one may name any of them.
                    var (_, _, _, theirs) = await Said(device, Big, stop).ConfigureAwait(false); _newest.TryGetValue(device, out long last);
                    if (theirs == null || theirs.Count < last) { needed.UnionWith(old); break; }
                    _newest[device] = theirs.Count; needed.UnionWith(theirs.Needs.Where(u => u.Value <= Page.Whole).Select(u => u.Key));
                }
                foreach (string f in old.Where(f => !mine[f].Any() || !needed.Contains(f))) { off.AddRange(mine[f]); own.Needs.Remove(f); changed = true; }
            }
            if (off.Count > 0) await Replace(own, off, stop).ConfigureAwait(false); else if (changed) await Say(own, stop).ConfigureAwait(false);
        }

        /// <summary>Tries again later if it can't be written now. Whoever reads must not wait for that.</summary>
        private Task SayNeeds(CancellationToken stop) => _need.Count == 0 || _record() == null ? Task.CompletedTask : IfPossible(async () =>
        {
            var own = await Mine(Big, stop).ConfigureAwait(false); bool changed = false;
            foreach (string f in _need) if (!own.Needs.TryGetValue(f, out long since) || since > Page.Whole) { own.Needs[f] = Page.Needed; changed = true; }
            if (changed) await Say(own, stop).ConfigureAwait(false);
            _need.Clear();
        });

        /// <summary>Only those that a device on the list names with their hash. Anybody can put a file there that has the right name and length.</summary>
        private async Task<ILookup<string, Part>> Parts(CancellationToken stop, Page? mine = null)
        {
            var all = new List<Part>(); if (_record() == null) return all.ToLookup(p => p.File, StringComparer.Ordinal);
            var devices = await Everybody(stop).ConfigureAwait(false); var belong = await Belong(devices, stop).ConfigureAwait(false);
            foreach (string device in devices)
            {
                var page = device == _me ? mine ?? await Mine(Big, stop).ConfigureAwait(false) : belong[device] == true ? (await Said(device, Big, stop).ConfigureAwait(false)).Page : null;
                if (page == null || page.All.Count == 0) continue;
                foreach (var f in (await _files.List(device + "/p", stop).ConfigureAwait(false)).Where(f => page.Has("p/" + f.Name))) if (PartOf(device, f, page.All["p/" + f.Name].Hash) is { } part) all.Add(part);
            }
            return all.ToLookup(p => p.File, StringComparer.Ordinal);
        }
        private static Part? PartOf(string device, SyncListed f, byte[]? hash)
        {
            if (!Whole(f, Named + 2 * Sized)) return null;
            var part = new Part(device + "/p/" + f.Name, hash ?? Array.Empty<byte>(), f.Name.Substring(0, Named), (int)FromHex(f.Name.Substring(Named, Sized)), (int)FromHex(f.Name.Substring(Named + Sized, Sized)));
            return part.Number >= 0 && part.Number < part.Parts ? part : null;
        }

        private static SyncFileThere There(ILookup<string, Part> all, string file)
        {
            var best = all[file].GroupBy(p => p.Parts).Select(p => new SyncFileThere(p.Key, p.Select(x => x.Number).Distinct().OrderBy(x => x).ToArray())).OrderByDescending(p => p.There.Count).ThenBy(p => p.Parts).ToArray();
            return best.Length == 0 ? new SyncFileThere(0, Array.Empty<int>()) : best[0];
        }

        private sealed class Part
        {
            internal Part(string path, byte[] hash, string file, int number, int parts) { Path = path; Hash = hash; File = file; Number = number; Parts = parts; }
            internal readonly string Path, File;
            internal readonly byte[] Hash;
            internal readonly int Number, Parts;
        }

        // ---- the device list ----

        public Task<IReadOnlyList<SyncListStep>> Steps(byte[]? since, CancellationToken stop) => Alone<IReadOnlyList<SyncListStep>>(async () =>
        {
            await Connected(false, stop).ConfigureAwait(false);
            var steps = await AllSteps(stop).ConfigureAwait(false);
            // Each step is needed to read the next one. So every device keeps them all, and one folder that somebody deletes
            // does no harm. A device that has nothing of its own there yet doesn't start with this.
            var others = steps.Values.Where(s => !s.Mine).Select(s => s.Step).ToArray();
            if (others.Length > 0 && _record() != null && (await Mine(Items_, stop).ConfigureAwait(false)).Count > 0) await IfPossible(() => PutSteps(others, stop)).ConfigureAwait(false);
            return steps.Values.Select(s => new SyncListStep(s.Step, Now(), null)).ToArray();
        }, stop);

        public Task AddStep(byte[] step, CancellationToken stop) => Alone(async () =>
        {
            if (!(await AllSteps(stop).ConfigureAwait(false)).TryGetValue(SyncBytes.ToHex(SyncCrypto.Sha256(step)), out var there) || !there.Mine) await PutSteps(new[] { step }, stop).ConfigureAwait(false);
            return true;
        }, stop);

        private async Task<Dictionary<string, (byte[] Step, bool Mine)>> AllSteps(CancellationToken stop)
        {
            var steps = new Dictionary<string, (byte[] Step, bool Mine)>(StringComparer.Ordinal); var own = _record() == null ? null : await Mine(Items_, stop).ConfigureAwait(false);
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
                    steps[id] = (step, device == _me && own?.Has("s/" + f.Name) == true || steps.TryGetValue(id, out var other) && other.Mine);
                }
            return steps;
        }

        private async Task PutSteps(IReadOnlyList<byte[]> steps, CancellationToken stop)
        {
            var own = await Begin(stop).ConfigureAwait(false);
            foreach (var step in steps) await PutNew(own, "s/", ++own.Count, Frame.Around(Frame.Step, step), stop).ConfigureAwait(false);
            await Say(own, stop).ConfigureAwait(false);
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

        /// <summary>Whoever tidies up can take a recovery code's file away, and then the code opens nothing. Another file under the same number doesn't count.</summary>
        internal Task KeepPaper(byte[] device, byte[] box, byte[] entry, CancellationToken stop) => Alone(async () =>
        {
            string name = "r" + Short(box) + Short(device); byte[] right = Box(0, entry); var (read, there) = await ReadNow(name, stop).ConfigureAwait(false);
            if (!read) throw new SyncPlaceException(SyncProblem.Unreachable);
            if (there == null || SyncBytes.Compare(there, right) != 0) await _files.Write(name, right, stop).ConfigureAwait(false);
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

        internal static string Short(byte[] number) => number?.Length == 32 ? SyncBytes.ToHex(number).Substring(0, Named) : throw new ArgumentException("A number has 32 bytes.");
        /// <summary>A device's folder without the copy's.</summary>
        private static string IdIn(string device) => device.Substring(device.LastIndexOf('/') + 1);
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
        private Task<Dictionary<string, bool?>> Belong(IReadOnlyList<string> devices, CancellationToken stop) => In(p => devices.ToDictionary(d => d, d => p.Belongs(IdIn(d)), StringComparer.Ordinal), stop);

        /// <summary>What another device says about its files. No page if it isn't there, isn't whole or isn't signed by that device.</summary>
        /// <returns>Behind: that device has signed that it knows a device list that isn't here. Anything without its signature says nothing.</returns>
        /// <returns>Apart: it goes by a list that somebody here has decided against.</returns>
        private async Task<(bool Read, bool Behind, bool Apart, Page? Page)> Said(string device, string page, CancellationToken stop)
        {
            var (read, file) = await ReadNow(device + "/" + page, stop).ConfigureAwait(false);
            if (Frame.Inside(Frame.List, file) is not { } inside) return (read, false, false, null);
            return await In<(bool, bool, bool, Page?)>(p =>
            {
                bool opens = Open(p, device, page, inside, out var list, out byte[] bytes);
                return (true, list != null && (list.IsNewer || list.IsAnother), list?.IsRefused == true, opens ? Page.From(bytes, false) : null);
            }, stop).ConfigureAwait(false);
        }
        private readonly Dictionary<string, SyncPages.Opened> _opened = new Dictionary<string, SyncPages.Opened>(StringComparer.Ordinal);
        private bool Open(SyncPages p, string device, string page, byte[] inside, out SyncPages.Claim? list, out byte[] bytes)
        {
            string path = device + "/" + page; _opened.TryGetValue(path, out var last); bool opens = p.Open(page, IdIn(device), inside, ref last, out list, out bytes);
            _opened[path] = last!; return opens;
        }
        private Task<T> In<T>(Func<SyncPages, T> work, CancellationToken stop) => (_record() ?? throw new InvalidOperationException("This folder was opened only for reading.")).In(work, stop);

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
            // Whatever lies there, it's this way's trouble and doesn't end the others.
            catch (Exception ex) when (ex is SyncFormatException || ex is OverflowException) { throw new SyncPlaceException(SyncProblem.Damaged, ex); }
            finally { _one.Release(); }
        }

        // ---- what's in the files ----

        /// <summary>Each file ends with its SHA-256, so one that a program is still filling, or has mixed up, is seen too. What's inside is encrypted already.</summary>
        private static class Frame
        {
            internal const byte Items = 1, Part = 2, Step = 3, Box = 4, List = 5, Marker = 6;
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

        /// <summary>Planned: written down, and maybe not there yet. There: written. Read: read back, and the same. Leaving: not needed anymore, and maybe still there.</summary>
        private enum State : byte { Planned, There, Read, Leaving }
        private sealed class Filed
        {
            internal Filed(byte[] hash, State state) { Hash = hash; State = state; }
            internal readonly byte[] Hash;
            internal State State;
        }

        /// <summary>A device's files, h or u. This device keeps it in the app's store too, with the state of each file.</summary>
        private sealed class Page
        {
            internal const long Needed = 0, Whole = 1;
            internal string Name = "";
            internal long Count;
            /// <summary>How many files with items there were after all of them were put together the last time.</summary>
            internal long AsOne;
            /// <summary>The newest device list that the device knew.</summary>
            internal long List; internal byte[] Hash = new byte[32];
            internal readonly SortedDictionary<string, Filed> All = new SortedDictionary<string, Filed>(StringComparer.Ordinal);
            /// <summary>Only in u: the big files this device counts on, and those it has let go of, with the time by its own clock.</summary>
            internal readonly SortedDictionary<string, long> Needs = new SortedDictionary<string, long>(StringComparer.Ordinal);

            /// <summary>It has to be kept, and it lies in the folder like this. Behind: the one in the folder was made with a device list that isn't here.</summary>
            internal bool Changed, Said, Behind;
            internal bool Has(string file) => All.TryGetValue(file, out var f) && f.State is State.There or State.Read;
            internal IEnumerable<string> Here => All.Keys.Where(Has);

            internal byte[] ToBytes(bool mine)
            {
                var to = new MemoryStream(); var files = mine ? All.ToArray() : All.Where(f => Has(f.Key)).ToArray();
                to.Number(Count); to.Number(AsOne); to.Number(List); to.Raw(Hash); to.Number(files.Length);
                foreach (var f in files) { to.Text(f.Key); to.Raw(f.Value.Hash); if (mine) to.WriteByte((byte)f.Value.State); }
                to.Number(Needs.Count);
                foreach (var u in Needs) { to.Text(u.Key); to.Number(u.Value); }
                return to.ToArray();
            }
            internal static Page? From(byte[]? bytes, bool mine)
            {
                if (bytes == null) return null;
                try
                {
                    var from = new SyncReader(bytes); var page = new Page { Count = from.Number(), AsOne = from.Number(), List = from.Number(), Hash = from.Raw(32) };
                    if (page.Count > MostCount) return null;
                    for (int left = from.Many(33); left > 0; left--)
                    {
                        // A name that no device makes would lead somewhere else, and that's never read or deleted.
                        string f = from.Text(); var filed = new Filed(from.Raw(32), mine ? (State)Math.Min(from.One(), (byte)State.Leaving) : State.There); if (IsOwn(f)) page.All[f] = filed;
                    }
                    for (int left = from.Many(2); left > 0; left--) { string f = from.Text(); long since = from.Number(); if (IsHex(f, Named)) page.Needs[f] = since; }
                    return page;
                }
                catch (SyncFormatException) { return null; }
            }
            private static bool IsOwn(string f) => f.Length > 2 && f[1] == '/' && IsHex(f.Substring(2), Counted + Named + Sized) && (f[0] == 'p' || (f[0] == 'i' || f[0] == 's') && WhenOf(f) is >= 0 and <= MostCount);
        }

        /// <summary>What the app keeps for this device between two times. The sets hold the first 12 bytes of a SHA-256, in hex.</summary>
        private sealed class Mark
        {
            /// <summary>The files that were read and are still there, what's gone and has been reported, and the devices that were there.</summary>
            internal readonly HashSet<string> Read = Set(), Reported = Set(), Known = Set();
            /// <summary>The highest count that each other device's list had.</summary>
            internal readonly Dictionary<string, long> Counts = new Dictionary<string, long>(StringComparer.Ordinal);
            private static HashSet<string> Set() => new HashSet<string>(StringComparer.Ordinal);
            internal static string IdOf(string what) => SyncBytes.ToHex(SyncCrypto.Sha256(SyncBytes.Utf8.GetBytes(what))).Substring(0, 24);

            internal byte[] ToBytes()
            {
                var to = new MemoryStream(); to.WriteByte(2);
                foreach (var set in new[] { Read, Reported, Known })
                {
                    to.Number(set.Count);
                    foreach (string id in set.OrderBy(i => i, StringComparer.Ordinal)) to.Raw(IdBytes(id));
                }
                to.Number(Counts.Count); foreach (var c in Counts.OrderBy(c => c.Key, StringComparer.Ordinal)) { to.Raw(IdBytes(c.Key)); to.Number(c.Value); }
                return to.ToArray();
            }
            private static byte[] IdBytes(string id) => SyncBytes.FromHex(id) ?? throw SyncReader.Damaged();
            /// <summary>One that can't be read means from the start.</summary>
            internal static Mark From(byte[]? bytes)
            {
                if (bytes == null) return new Mark();
                try
                {
                    var from = new SyncReader(bytes); var mark = new Mark();
                    if (from.One() != 2) return mark;
                    foreach (var set in new[] { mark.Read, mark.Reported, mark.Known }) for (int left = from.Many(12); left > 0; left--) set.Add(SyncBytes.ToHex(from.Raw(12)));
                    for (int left = from.Many(13); left > 0; left--) { string id = SyncBytes.ToHex(from.Raw(12)); mark.Counts[id] = from.Number(); }
                    return mark;
                }
                catch (SyncFormatException) { return new Mark(); }
            }
        }
    }
}
