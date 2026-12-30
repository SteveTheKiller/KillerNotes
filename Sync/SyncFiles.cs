using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    // What comes after the texts: pictures, recordings and very long texts, one part at a time, and what this device's trash has
    // let go of. All of that can wait. As soon as there's a new text, it stops after the part that's on its way, and goes on
    // with the next one later. What a way has of a file stays there, and what has arrived here is kept until the file is whole.
    public sealed partial class SyncLoop
    {
        /// <summary>Before a way and a file's SHA-256: the way has it. When no item here names it anymore, the way is told once.</summary>
        private const string ThereNote = "loop:there:";
        /// <summary>
        /// Before a way and an item's number: the way was told that this device's trash has let go of it, or since when it's to be
        /// told, see <see cref="LetGo(Road, CancellationToken)"/>.
        /// </summary>
        private const string DropNote = "loop:drop:";
        /// <summary>So long after a device's last visit nobody waits for it anymore. The server goes by the same.</summary>
        private static readonly TimeSpan InUse = TimeSpan.FromDays(90);
        /// <summary>When the server got to know this device. It allows ten times as much on the first day.</summary>
        private const string NewNote = "loop:new";
        /// <summary>So much at most is taken in one transaction, unless a single file is bigger.</summary>
        private const int Bunch = SyncKeys.FilePart, Files = 50;
        /// <summary>The server takes 60 calls a minute from each device, and 600 on its first day. The texts need some of those.</summary>
        private static readonly TimeSpan Slowly = TimeSpan.FromSeconds(1.5), Quickly = TimeSpan.FromSeconds(0.15), FirstDay = TimeSpan.FromHours(20);
        /// <summary>How soon a way is asked again about files that it didn't have, if it says nothing, and how soon a full one is tried again.</summary>
        private static readonly TimeSpan AskAgain = TimeSpan.FromMinutes(10), TryAgain = TimeSpan.FromHours(1);

        /// <summary>False on a phone that isn't on Wi-Fi, unless somebody allows it. Then nothing big goes either way. Texts always do.</summary>
        public bool BigFiles { get => _bigFiles; set { _bigFiles = value; if (value) Hurry(); } }
        private volatile bool _bigFiles = true;
        /// <summary>
        /// The most that this app wants to have on the server, because the server can't tell a calendar from a notepad and has one
        /// limit for both. As with that one, big files wait then, and texts go on.
        /// </summary>
        public long Allowed { get; set; } = long.MaxValue;
        /// <summary>Somebody wants something that shouldn't wait for a long file.</summary>
        private volatile bool _called;
        /// <summary>One part goes in every pass, or files would wait for as long as somebody types.</summary>
        private bool _moved;
        private bool Enough => _called && _moved || !_bigFiles;
        /// <summary>The parts of a file that have arrived. After a restart they're loaded again.</summary>
        private readonly Dictionary<SyncFile, byte[]?[]> _parts = new Dictionary<SyncFile, byte[]?[]>();

        private async Task Rest(List<Road> open, CancellationToken stop)
        {
            foreach (var road in open.ToArray()) await On(road, open, async () => { await LetGo(road, stop).ConfigureAwait(false); await Forget(road, stop).ConfigureAwait(false); }).ConfigureAwait(false);
            // What one way brings may be missing on the others, and some of those had their turn already.
            for (int i = 0; i <= _roads.Length && !Enough; i++)
            {
                bool took = false; foreach (var road in open.ToArray()) if (!Enough) await On(road, open, async () => took |= await Exchange(road, stop).ConfigureAwait(false)).ConfigureAwait(false);
                if (!took) return;
            }
        }

        // ---- the trash ----

        /// <summary>
        /// This device doesn't need these anymore, but the others may. The server deletes one after everybody has said so. If
        /// somebody writes it again, or the way lost everything, it has to be said again.
        /// In a folder it would be out of this device's files at once, and they can be the only place that says it's in the trash,
        /// or that it exists. So there it waits until every other device was here at least two days later, by the day in its own
        /// item. One day isn't enough, because clocks differ, and the folder's program takes its time. That's however long it takes, or
        /// one that comes back after a year would show for good what everybody else has thrown away, and nothing in the folder could
        /// tell it. Its pictures don't wait for that, and a device that was removed isn't waited for.
        /// </summary>
        private async Task LetGo(Road road, CancellationToken stop)
        {
            if (road.Way == SyncWay.Local) return;
            string start = DropNote + (int)road.Way + ":";
            var tell = await In(b =>
            {
                var dropped = Dropped().ToDictionary(n => SyncBytes.ToHex(b.Keys.NumberOf(n)), StringComparer.Ordinal);
                foreach (string n in _app.Store.Notes(start).Where(n => !dropped.ContainsKey(n.Substring(start.Length))).ToArray()) { _app.Store.PutNote(n, null); _wrote = true; }
                var there = dropped.Where(d => _app.Store.Get(d.Value) is { } e && (e.Missing & road.Way) == 0).Select(d => d.Key).ToArray();
                if (road.Place.Ordered) return there.Where(n => _app.Store.GetNote(start + n) == null).ToArray();
                foreach (string n in there) if (_app.Store.GetNote(start + n) == null) { _app.Store.PutNote(start + n, BitConverter.GetBytes(Now().Date.Ticks)); _wrote = true; }
                var days = b.List.Members.Where(m => !m.Id.Equals(_me.Keys.Id)).Select(m => DayOf(m.Id)).ToArray();
                return there.Where(n => At(_app.Store.GetNote(start + n)) is { } since && days.All(d => d >= since + TimeSpan.FromDays(2))).ToArray();
            }, stop).ConfigureAwait(false);
            if (tell.Length == 0) return;
            await road.Place.Drop(tell.Select(n => SyncBytes.FromHex(n)!).ToArray(), stop).ConfigureAwait(false);
            await In(b => { foreach (string n in tell) _app.Store.PutNote(start + n, new byte[] { 1 }); _wrote = true; return 0; }, stop).ConfigureAwait(false);
        }

        /// <summary>Without what somebody else has taken out of the trash again, also if that isn't shown here yet. This device wants it back.</summary>
        private ItemName[] Dropped() => _app.Dropped().Where(n => _app.Store.Get(n) is not { } e || !Counts(e.Full)).ToArray();

        /// <summary>
        /// Once after a start and then once a day: files that no item names anymore. They stay a while longer on the way, because
        /// somebody could still bring one back. A folder cleans up when it's told this, so it's also told that there are none.
        /// </summary>
        private async Task Forget(Road road, CancellationToken stop)
        {
            if (road.Way == SyncWay.Local || road.Cleaned is { } last && (Now() - last).Duration() < Day) return;
            string start = ThereNote + (int)road.Way + ":"; SyncKeys? keys = null;
            var gone = await In(b =>
            {
                keys = b.Keys; var had = _app.Store.Notes(start).Select(n => n.Substring(start.Length)).ToArray(); if (had.Length == 0) return had;
                var dropped = new HashSet<ItemName>(Dropped()); var named = new HashSet<string>(_app.Store.All().Where(e => !dropped.Contains(e.Name)).SelectMany(e => e.Full.Files).Select(f => SyncBytes.ToHex(f.Sha256)), StringComparer.Ordinal);
                return had.Where(f => !named.Contains(f) && !b.Keeps(new SyncFile(SyncBytes.FromHex(f)!))).ToArray();
            }, stop).ConfigureAwait(false);
            if (gone.Length > 0 || road.Place is not ISyncServer) await road.Place.Forget(gone.Select(f => keys!.NumberOfFile(SyncBytes.FromHex(f)!)).ToArray(), stop).ConfigureAwait(false);
            if (gone.Length > 0) await In(b => { foreach (string f in gone) _app.Store.PutNote(start + f, null); _wrote = true; return 0; }, stop).ConfigureAwait(false);
            if (road.Place is SyncFolder folder) await ClearGone(road, folder, stop).ConfigureAwait(false);
            road.Cleaned = Now(); road.BadLeft.Clear();
        }

        /// <summary>
        /// A removed device's folder goes a month later, once all of the others have been here since then, because one that was away
        /// can still find something there. As everywhere, nobody waits for a device that hasn't been here for 90 days.
        /// </summary>
        private async Task ClearGone(Road road, SyncFolder folder, CancellationToken stop)
        {
            // While two device lists don't match, maybe it still belongs. And first everything that's here has to be there under a name that counts.
            if (Holds(road) || !road.Read || road.Unread || road.Late) return;
            var (ready, wanted, days) = await In(b =>
            {
                var load = new HashSet<SyncFile>(_app.FilesToLoad()); bool all = Hold == 0 && !_app.Store.Lacking(road.Way).Any() && b.Files(road.Way).All(load.Contains);
                return (all, load.Select(f => b.Keys.NumberOfFile(f.Sha256)).ToArray(), b.List.Members.Where(m => !m.Id.Equals(_me.Keys.Id)).Select(m => DayOf(m.Id)).ToArray());
            }, stop).ConfigureAwait(false);
            if (ready) await folder.ClearGone(wanted, since => Now() - since is var time && (time > InUse || time > Month && days.All(d => d >= since + TimeSpan.FromDays(2))), stop).ConfigureAwait(false);
        }
        private static readonly TimeSpan Month = TimeSpan.FromDays(30);

        // ---- big files ----

        /// <returns>Whether something has arrived.</returns>
        private async Task<bool> Exchange(Road road, CancellationToken stop)
        {
            var (owed, wanted, keys) = await In(b => (b.Files(road.Way).ToArray(), _app.FilesToLoad().Distinct().ToArray(), b.Keys), stop).ConfigureAwait(false);
            foreach (var f in _parts.Keys.Where(f => !wanted.Contains(f)).ToArray()) _parts.Remove(f);
            var ask = owed.Union(wanted).ToArray(); if (ask.Length == 0) return false;
            if (road.Asked is { } last && (Now() - last).Duration() < AskAgain && ask.All(road.AskedFor.Contains)) return false;
            road.Asked = null;
            var there = new Dictionary<SyncFile, SyncFileThere>(); var answers = await road.Place.FilesThere(ask.Select(f => keys.NumberOfFile(f.Sha256)).ToArray(), stop).ConfigureAwait(false); for (int i = 0; i < ask.Length; i++) there[ask[i]] = answers[i];
            var load = wanted.Where(f => there[f].Whole).Select(f => (f, there[f].Parts, false)).ToList();
            if (road.Place is SyncFolder folder && wanted.Where(f => !there[f].Whole && !road.BadLeft.Contains(f)).ToArray() is { Length: > 0 } rest)
            {
                // Taken from a removed device, it's sent again right after, as nothing of that one counts anymore.
                var left = await folder.FilesLeft(rest.Select(f => keys.NumberOfFile(f.Sha256)).ToArray(), stop).ConfigureAwait(false); for (int i = 0; i < rest.Length; i++) if (left[i].Whole) load.Add((rest[i], left[i].Parts, true));
            }
            bool took = await Load(road, keys, load, stop).ConfigureAwait(false);
            await Send(road, keys, owed, there, stop).ConfigureAwait(false);
            if (Enough) return took;   // maybe there's more, and it's asked again right after the texts
            road.Asked = Now(); road.AskedFor.Clear(); road.AskedFor.UnionWith(ask);
            return took;
        }

        /// <summary>Those of <see cref="_parts"/> that come from a removed device. They're never put together with anybody else's.</summary>
        private readonly HashSet<SyncFile> _fromLeft = new HashSet<SyncFile>();
        private async Task<bool> Load(Road road, SyncKeys keys, IReadOnlyList<(SyncFile File, int Parts, bool Left)> files, CancellationToken stop)
        {
            var whole = new List<KeyValuePair<SyncFile, byte[]>>(); long size = 0; bool took = false;
            try
            {
                foreach (var (file, parts, left) in files)
                {
                    var bad = left ? road.BadLeft : road.Bad; if (bad.Contains(file)) continue;
                    if (_fromLeft.Contains(file) != left) _parts.Remove(file); if (left) _fromLeft.Add(file); else _fromLeft.Remove(file);
                    if (!_parts.TryGetValue(file, out var have) || have.Length != parts) _parts[file] = have = new byte[parts][];
                    byte[] number = keys.NumberOfFile(file.Sha256);
                    for (int p = 0; p < parts; p++)
                    {
                        if (have[p] != null) continue;
                        if (Enough) { await Take().ConfigureAwait(false); return took; }
                        await Pace(road, stop).ConfigureAwait(false); _moved = true;
                        if (left)
                        {
                            bool Opens(byte[] b) => keys.OpenFile(file.Sha256, p, parts, b) != null;
                            if (await ((SyncFolder)road.Place).LoadLeft(number, p, Opens, stop).ConfigureAwait(false) is not { } its) { bad.Add(file); break; }
                            have[p] = keys.OpenFile(file.Sha256, p, parts, its); continue;
                        }
                        if (await road.Place.LoadPart(number, p, stop, road.Place.Ordered ? null : b => keys.OpenFile(file.Sha256, p, parts, b) != null).ConfigureAwait(false) is not { } part) break;   // somebody took it away just now, or no copy of it is right
                        if ((have[p] = keys.OpenFile(file.Sha256, p, parts, part)) == null) { road.Bad.Add(file); break; }
                    }
                    if (have.Any(p => p == null)) continue;
                    byte[] bytes = have.Length == 1 ? have[0]! : have.SelectMany(p => p!).ToArray();
                    if (SyncBytes.Compare(SyncCrypto.Sha256(bytes), file.Sha256) != 0) { bad.Add(file); _parts.Remove(file); continue; }
                    whole.Add(new KeyValuePair<SyncFile, byte[]>(file, bytes)); if ((size += bytes.Length) >= Bunch || whole.Count >= Files) await Take().ConfigureAwait(false);
                }
            }
            catch (SyncPlaceException) { await Take().ConfigureAwait(false); throw; }
            await Take().ConfigureAwait(false);
            return took;

            async Task Take()
            {
                if (whole.Count == 0) return;
                await In(b => { _app.TakeFiles(whole); _wrote = true; return 0; }, stop).ConfigureAwait(false);
                foreach (var file in whole) _parts.Remove(file.Key);   // not before, or a full disk would have them loaded again and again
                whole.Clear(); size = 0; took = true;
                foreach (var other in _roads) if (other != road) other.Asked = null;   // they may be waiting for these
                await Look(stop).ConfigureAwait(false);   // and so may a long text
                await Tell(stop).ConfigureAwait(false);
            }
        }

        private async Task Send(Road road, SyncKeys keys, IReadOnlyList<SyncFile> owed, Dictionary<SyncFile, SyncFileThere> there, CancellationToken stop)
        {
            await Has(owed.Where(f => there[f].Whole).ToArray()).ConfigureAwait(false);
            if (Holds(road) || await StillFull(road, stop).ConfigureAwait(false)) return;
            var nowhere = new List<SyncFile>(); bool full = false;
            long room = Allowed < long.MaxValue && road.Place is ISyncServer server && owed.Any(f => !there[f].Whole) ? Allowed - (await server.Info(stop).ConfigureAwait(false)).Used : long.MaxValue;
            foreach (var file in owed.Where(f => !there[f].Whole))
            {
                if (full || Enough) break;
                byte[]? bytes = await In(b => _app.OpenFile(file), stop).ConfigureAwait(false);
                if (bytes == null) { nowhere.Add(file); continue; }
                int parts = SyncKeys.PartsOf(bytes.Length); bool others = there[file].Parts != 0 && there[file].Parts != parts;
                // In a folder each device has its own copy, so a wrong one of somebody else's doesn't keep this one out.
                if (road.Place.Ordered && (road.Bad.Contains(file) || others)) continue;
                byte[] number = keys.NumberOfFile(file.Sha256);
                for (int p = 0; p < parts && !full; p++)
                {
                    if (!others && !road.Bad.Contains(file) && there[file].There.Contains(p)) continue;
                    if (Enough) return;
                    var part = SyncBytes.Cut(bytes, p * SyncKeys.FilePart, Math.Min(SyncKeys.FilePart, bytes.Length - p * SyncKeys.FilePart));
                    if ((room -= part.Length) < 0) { road.Full = Now(); road.FullFor = part.Length; full = true; break; }
                    await Pace(road, stop).ConfigureAwait(false); _moved = true;
                    // Texts are small and still find room, so this isn't the way's trouble.
                    try { await road.Place.SavePart(number, p, parts, keys.SealFile(file.Sha256, p, parts, part), stop).ConfigureAwait(false); }
                    catch (SyncPlaceException ex) when (ex.Problem == SyncProblem.Full) { road.Full = Now(); road.FullFor = part.Length; full = true; }
                }
                if (!full) { await Has(new[] { file }).ConfigureAwait(false); await Tell(stop).ConfigureAwait(false); }
            }
            if (nowhere.Count > 0) await In(b => { b.NotHere(nowhere); return 0; }, stop).ConfigureAwait(false);

            Task<int> Has(IReadOnlyList<SyncFile> files) => files.Count == 0 ? Task.FromResult(0)
                : In(b => { foreach (var f in files) { b.Delivered(road.Way, f); _app.Store.PutNote(ThereNote + (int)road.Way + ":" + SyncBytes.ToHex(f.Sha256), new byte[] { 1 }); } _wrote = true; return 0; }, stop);
        }

        /// <summary>A file that doesn't fit isn't sent again every few minutes to find that out. The server says how much room there is.</summary>
        private async Task<bool> StillFull(Road road, CancellationToken stop)
        {
            if (road.Full is not { } since) return false;
            if ((Now() - since).Duration() < TryAgain) return true;
            if (road.Place is ISyncServer server && await server.Info(stop).ConfigureAwait(false) is var info && Math.Min(info.Limit, Allowed) - info.Used < road.FullFor) { road.Full = Now(); return true; }
            road.Full = null; return false;
        }

        private async Task Pace(Road road, CancellationToken stop)
        {
            if (road.Place is not ISyncServer) return;
            road.Quick ??= await In(b => At(_app.Store.GetNote(NewNote)), stop).ConfigureAwait(false) ?? DateTime.MinValue;
            if (road.Part is { } last && (IsSlow(road) ? Slowly : Quickly) - (Clock() - last) is var left && left > TimeSpan.Zero) await Pause(left, stop).ConfigureAwait(false);
            road.Part = Clock();
        }
        /// <summary>Its first day at the server is over.</summary>
        private bool IsSlow(Road road) => road.Quick is { } since && (Now() - since).Duration() >= FirstDay;
    }
}
