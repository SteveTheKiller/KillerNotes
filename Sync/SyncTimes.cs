using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// For an app that reminds of things while its file is locked, such as a calendar on a phone. An <see cref="ISyncApp"/> can
    /// have this too. Then every item goes to the server together with when it is, under a key of its own, and a locked phone
    /// gets that key and nothing else. Without it, random bytes go there, and no phone can read anything while it's locked.
    /// </summary>
    public interface ISyncTimes
    {
        /// <summary>Which parts of this kind say when something is, or null if none does. The rest of an item never gets to a locked phone, whatever this says.</summary>
        Func<string, bool>? TimesOf(string kind);
        /// <summary>
        /// What a locked phone has to know, as the rows say it. Only called inside of <see cref="ISyncApp.Together"/>, and nothing is
        /// reported or written because of it.
        /// </summary>
        /// <param name="also">These too, if there's anything to say about them, because they're on their way.</param>
        IReadOnlyList<SyncTime> ForLocked(IReadOnlyList<ItemName> also);
    }

    /// <summary>One thing that a locked phone has to know.</summary>
    public sealed class SyncTime
    {
        /// <param name="changed">What the row says that the state doesn't yet. The next pass reports it.</param>
        /// <param name="own">A few bytes that the app gets back with it, such as the row's number. They lie outside of the file, so nothing in them may say what it's about.</param>
        /// <param name="step">Which of all the steps that <see cref="ISyncApp.Changes"/> still has to give out the change is in, from 1. Steps without a
        /// time count too. Every step gets a later mark than the one before it, and that decides which device's time counts.</param>
        public SyncTime(ItemName name, IReadOnlyList<PartChange> changed, byte[]? own = null, int step = 1) { Name = name; Changed = changed; Own = own ?? Array.Empty<byte>(); Step = Math.Max(1, step); }
        private SyncTime(ItemName name, int step) : this(name, Array.Empty<PartChange>(), null, step) => IsGone = true;
        /// <summary>Somebody has just deleted it, and the state doesn't say so yet.</summary>
        public static SyncTime Gone(ItemName name, int step = 1) => new SyncTime(name, step);
        public ItemName Name { get; }
        public IReadOnlyList<PartChange> Changed { get; }
        public byte[] Own { get; }
        internal int Step { get; }
        internal bool IsGone { get; }
    }

    /// <summary>The keys for the times, and only those. Nobody gets from them to a sync key or to an item.</summary>
    internal sealed class SyncTimesKeys
    {
        internal readonly SyncId Copy; internal readonly IReadOnlyDictionary<int, byte[]> Keys; internal readonly byte[][] Signs;
        private readonly Dictionary<SyncId, byte[]> _signs;
        /// <param name="signs">What each device on the list signs with.</param>
        internal SyncTimesKeys(SyncId copy, IReadOnlyDictionary<int, byte[]> keys, IEnumerable<byte[]> signs) { Copy = copy; Keys = keys; Signs = signs.ToArray(); _signs = Signs.ToDictionary(s => new DevicePublic(s, s).Id, s => s); }

        internal SyncRefusal Open(byte[] number, byte[] sealedItem, out SyncItem? times)
        {
            times = null; SyncItem? read = null; var refusal = SyncKeys.Take(sealedItem, true, out byte[] bytes);
            if (refusal == SyncRefusal.None) refusal = SyncKeys.OpenSigned(Copy.ToBytes(), k => Keys.TryGetValue(k, out var key) ? key : null, SyncKeys.Times, number, bytes, d => _signs.TryGetValue(d, out var sign) ? sign : null, b => { read = SyncItem.Read(b); return true; }, out _);
            if (refusal == SyncRefusal.None) times = read;
            return refusal;
        }
    }

    /// <summary>
    /// What this phone knows of a locked calendar: when things are, how to ask the server, and how far it was read. It's one of
    /// the secrets that the system keeps, written while the calendar is open. With it the app can hear of new times without the
    /// password, and nobody can get a title, a place or a name out of it.
    /// </summary>
    public sealed class SyncTimes
    {
        /// <summary>One thing with when it is.</summary>
        public sealed class One
        {
            internal One(SyncItem? here, SyncItem? came, byte[] own, bool news) { Here = here; Came = came; Own = own; News = news; Times = here == null ? came! : came == null ? here : SyncItem.Merge(here, came); }
            /// <summary>As the calendar says it. Null for something that it has never had.</summary>
            internal readonly SyncItem? Here;
            /// <summary>What has arrived and the calendar doesn't show yet. It's kept apart from the other one, which somebody can still change here in any way.</summary>
            internal readonly SyncItem? Came;
            /// <summary>Both together. Every other part of the item is still there, under a name that says nothing, and with no value.</summary>
            public SyncItem Times { get; }
            /// <summary>What the app has given with it. Empty for something that arrived.</summary>
            public byte[] Own { get; }
            /// <summary>What the app has planned for it isn't up to date. As long as the calendar is open, that's everything it doesn't show yet.</summary>
            public bool News { get; }
            /// <summary>With one more that has arrived. Null if that says nothing new.</summary>
            internal One? With(SyncItem more) { var both = new One(Here, Came == null ? more : SyncItem.Merge(Came, more), Own, true); return Same(both.Times, Times) ? null : both; }
        }

        private readonly byte[] _copy, _device; private byte[]? _token, _mark, _was; private readonly SyncTimesKeys _keys; private readonly SyncId _me;
        private readonly Dictionary<ItemName, One> _all;
        private readonly SyncWay _way; private string? _folder;
        /// <summary>
        /// Only in a folder: everything else that ever had a time, such as what was deleted or has no reminder anymore. The server has
        /// one state of each item, the newest. In a folder an old one can come at any time, when a device puts its files together or a
        /// sync program is late, and without this the phone would remind of something that's long gone.
        /// </summary>
        private readonly Dictionary<ItemName, SyncItem> _known;
        private SyncTimes(byte[] copy, byte[] device, SyncId me, byte[]? token, byte[]? mark, SyncTimesKeys keys, Dictionary<ItemName, One> all, SyncWay way, Dictionary<ItemName, SyncItem> known) { _copy = copy; _device = device; _me = me; _token = token; _mark = mark; _keys = keys; _all = all; _way = way; _known = known; }

        /// <summary>The one way that a locked phone hears from. The server, if there is one.</summary>
        internal static SyncWay WayOf(SyncWay ways) => (ways & SyncWay.Server) != 0 ? SyncWay.Server : ways & SyncWay.Folder;

        public IReadOnlyCollection<One> All => _all.Values;
        /// <summary>The app sees to it that this is planned before <see cref="Finish"/> has ended, and then it isn't new anymore.</summary>
        public IReadOnlyList<One> News => _all.Values.Where(o => o.News).ToArray();

        // ---- while it's open ----

        /// <summary>What's on its way without a reminder is only kept so that an older state of it can't come back, and nobody has more than a few of those for long.</summary>
        private const int MostOnTheirWay = 1000;

        /// <summary>Inside of <see cref="ISyncApp.Together"/>, on what the file says at this moment.</summary>
        /// <param name="had">What was <see cref="Kept"/> while it was locked, until <see cref="SyncLoop.HasShown"/>. After that the calendar knows better.</param>
        /// <returns>Null if this syncs with no server and in no folder, or if somebody still has to say which state counts.</returns>
        public static SyncTimes? Of<T>(T app, SyncTimes? had = null) where T : ISyncApp, ISyncTimes
        {
            var store = app.Store; var way = WayOf(SyncBook.WaysOf(store));
            if (way == 0 || SyncLoop.Holds(store) || SyncLoop.DeviceOf(store) is not { } me || SyncLoop.KeysOf(store) is not { } keys || ListOf(store) is not { } list || list.HasRemoved(me)) return null;
            var all = new Dictionary<ItemName, One>(); long count = store.Count; var came = had != null && had._keys.Copy.Equals(keys.Copy) ? had._all.Values.Where(o => o.Came != null).ToDictionary(o => o.Times.Name, o => o.Came!) : new Dictionary<ItemName, SyncItem>();
            foreach (var t in app.ForLocked(store.Lacking(way).Take(MostOnTheirWay).Concat(store.Waiting()).Concat(came.Keys).Where(n => app.TimesOf(n.Kind) != null).Distinct().ToArray()))
            {
                if (app.TimesOf(t.Name.Kind) is not { } isTime) continue;
                var entry = store.Get(t.Name); var state = entry?.State ?? SyncItem.New(t.Name.Kind, t.Name.Id);
                // With the mark that the next pass would give it. Nobody else ever sees this one. If this phone has never had a state for it
                // and one arrives, somebody else has made the same thing, and that one counts (SyncBook.Joins).
                long next = entry?.State == null ? SyncBook.Joined : Math.Max(count, state.HighestCount) + t.Step;
                if (t.IsGone) state = state.Delete(me, next); else if (t.Changed.Count > 0 && !state.InConflict) state = state.Write(me, next, t.Changed);
                var here = state.Deleted && state.Gone.Count == 0 ? null : keys.TimesOf(state, isTime);
                if (entry?.Held is { } held) { var its = keys.TimesOf(held, isTime); came[t.Name] = came.TryGetValue(t.Name, out var other) ? SyncItem.Merge(its, other) : its; }
                if (!came.TryGetValue(t.Name, out var arrived) && here == null) continue;
                var one = new One(here, arrived, t.Own, arrived != null);
                all[t.Name] = here != null && arrived != null && Same(one.Times, here) ? new One(here, null, t.Own, false) : one;
            }
            var known = new Dictionary<ItemName, SyncItem>();
            if (way == SyncWay.Folder)
            {
                foreach (var e in store.All()) if (!all.ContainsKey(e.Name) && app.TimesOf(e.Name.Kind) is { } isTime) known[e.Name] = keys.TimesOf(e.Full, isTime);
                if (had != null && had._keys.Copy.Equals(keys.Copy)) foreach (var k in had._known)
                {
                    if (!all.TryGetValue(k.Key, out var one)) known[k.Key] = known.TryGetValue(k.Key, out var now) ? SyncItem.Merge(now, k.Value) : k.Value;
                    else if (one.With(k.Value) is { } both) all[k.Key] = both;
                }
            }
            return new SyncTimes(keys.NumberOfCopy, keys.NumberOfDevice(me), me, null, SyncBook.MarkIn(store, way), new SyncTimesKeys(keys.Copy, keys.TimesKeys, list.Members.Select(m => m.Keys.Sign)), all, way, known);
        }

        /// <summary>Reading a list checks every device's keys, which takes far longer than all the rest here, and it hardly ever changes.</summary>
        private static SyncList? ListOf(ISyncStore store)
        {
            if (SyncLoop.ListBytesOf(store) is not { } bytes) return null;
            if (_list is { } last && SyncBytes.Compare(last.Bytes, bytes) == 0) return last.List;
            var list = SyncList.Read(bytes); _list = new Known(bytes, list); return list;
        }
        private sealed class Known { internal Known(byte[] bytes, SyncList list) { Bytes = bytes; List = list; } internal readonly byte[] Bytes; internal readonly SyncList List; }
        private static volatile Known? _list;

        /// <summary>Two threads must not do this at once, because one would write over what the other one has just heard.</summary>
        private static readonly object Gate = new object();

        /// <summary>Keeps it for the time in which the calendar is locked. Outside of any transaction, because the system can take a while to protect it.</summary>
        public void Save(SyncMeans means, string file)
        {
            lock (Gate)
            {
                if (_token == null)
                {
                    if (SyncSelf.Load(means.Secrets, _me) is not { } me || SyncLoop.IsCopy(me, file, File.Exists)) { Forget(means, file); return; }
                    // What this device was told to use counts, and not what the record says. Whoever has chosen a folder never asks the server.
                    if (me.Folder != null && _way != SyncWay.Folder) { Forget(means, file); return; }
                    _token = me.Token; _folder = me.Folder;
                }
                Write(means.Secrets, file, ToBytes());
            }
        }
        // It's asked after every change of the calendar, and most of them have nothing to do with a reminder.
        private void Write(ISyncSecrets secrets, string file, byte[] bytes) { string name = NameOf(file); if (secrets.Load(name) is not { } had || SyncBytes.Compare(had, bytes) != 0) secrets.Save(name, bytes); }

        /// <summary>For a calendar that has no password anymore, doesn't sync, or isn't there.</summary>
        public static void Forget(SyncMeans means, string file) => Forget(means.Secrets, file);
        internal static void Forget(ISyncSecrets secrets, string file) { lock (Gate) secrets.Save(NameOf(file), null); }
        private static string NameOf(string file) { var to = new MemoryStream(); to.Text("killer-sync 1 times"); to.Text(file); return SyncBytes.ToHex(SyncBytes.Cut(SyncCrypto.Sha256(to.ToArray()), 0, 16)); }

        // ---- while it's locked ----

        /// <summary>As it was saved the last time. Null if nothing is known about this calendar, so nobody can ask about it while it's locked.</summary>
        public static SyncTimes? Kept(SyncMeans means, string file) { lock (Gate) return Read(means.Secrets, file); }

        /// <summary>
        /// Asks the server or looks into the folder, for what has changed since the last time. It never sends or writes anything there. If there's trouble, or the time is up in the
        /// middle, that's all right, and the next time goes on from there.
        /// </summary>
        /// <param name="counts">Whether something that this phone has never heard of matters to it.</param>
        /// <returns>Null if nothing is known about this calendar.</returns>
        public static async Task<SyncTimes?> Look(SyncMeans means, string file, Func<SyncItem, bool> counts, CancellationToken stop)
        {
            SyncTimes? page; lock (Gate) page = Read(means.Secrets, file);
            if (page == null) return null;
            var places = Array.Empty<ISyncPlace>();
            try
            {
                places = means.WaysIn(page._folder)(new SyncDoor(page._copy, page._device, page._token!)).ToArray();
                if (places.FirstOrDefault(p => p.Way == page._way) is not { } place) return page;
                for (bool more = true; more;)
                {
                    var found = await place.Fetch(page._mark, stop).ConfigureAwait(false);
                    foreach (var (number, bytes) in found.Items) page.Take(number, bytes, counts);
                    page._mark = found.Next; more = found.More;
                }
            }
            catch (SyncPlaceException) { }   // also if this device was removed: only the list can say that, and it takes the password to read that
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            finally { foreach (var p in places) (p as IDisposable)?.Dispose(); }
            return page;
        }

        // Merged, and never replaced: this phone's own older change can come back while the newer one still waits here.
        private void Take(byte[] number, byte[] bytes, Func<SyncItem, bool> counts)
        {
            if (_keys.Open(number, bytes, out var times) != SyncRefusal.None) return;
            if (!_all.TryGetValue(times!.Name, out var had))
            {
                if (_way == SyncWay.Folder && _known.TryGetValue(times.Name, out var known)) { var now = SyncItem.Merge(known, times); if (Same(now, known)) return; times = now; }
                if (!times.Deleted && counts(times)) { _known.Remove(times.Name); _all[times.Name] = new One(null, times, Array.Empty<byte>(), true); } else if (_way == SyncWay.Folder) _known[times.Name] = times;
                return;
            }
            if (had.With(times) is { } both) _all[times.Name] = both;
        }
        private static bool Same(SyncItem a, SyncItem b) => SyncBytes.Compare(a.ToBytes(), b.ToBytes()) == 0;

        /// <summary>What was new is planned now, and it's kept that this was read. If the app ends before that, the same comes once more and changes nothing.</summary>
        /// <param name="plan">Does it. Not called if the calendar was opened since, because then that one knows better.</param>
        public bool Finish(SyncMeans means, string file, Action plan)
        {
            lock (Gate)
            {
                if (means.Secrets.Load(NameOf(file)) is not { } now || _was == null || SyncBytes.Compare(now, _was) != 0) return false;
                plan(); foreach (var o in News) _all[o.Times.Name] = new One(o.Here, o.Came, o.Own, false);
                byte[] bytes = ToBytes(); if (SyncBytes.Compare(bytes, _was) != 0) means.Secrets.Save(NameOf(file), _was = bytes);
                return true;
            }
        }

        // ---- as bytes ----

        private byte[] ToBytes()
        {
            var to = new MemoryStream(); to.WriteByte(_way == SyncWay.Folder ? InFolder : (byte)1); to.Raw(_copy); to.Raw(_device); to.Raw(_me.ToBytes()); to.Raw(_token!); to.Raw(_keys.Copy.ToBytes()); to.Bytes(_mark ?? Array.Empty<byte>());
            to.Number(_keys.Keys.Count); foreach (var k in _keys.Keys.OrderBy(k => k.Key)) { to.Four(k.Key); to.Raw(k.Value); }
            to.Number(_keys.Signs.Length); foreach (var s in _keys.Signs) to.Raw(s);
            to.Number(_all.Count); foreach (var o in _all.OrderBy(o => o.Key).Select(o => o.Value)) { to.WriteByte(o.News ? (byte)1 : (byte)0); to.Bytes(o.Own); to.Bytes(o.Here?.ToBytes() ?? Array.Empty<byte>()); to.Bytes(o.Came?.ToBytes() ?? Array.Empty<byte>()); }
            if (_way == SyncWay.Folder) { to.Text(_folder ?? ""); to.Number(_known.Count); foreach (var k in _known.OrderBy(k => k.Key)) to.Bytes(k.Value.ToBytes()); }
            return to.ToArray();
        }
        /// <summary>The format of a page for a folder. An app from before that can't read it, so it asks nobody.</summary>
        private const byte InFolder = 2;

        private static SyncTimes? Read(ISyncSecrets secrets, string file)
        {
            if (secrets.Load(NameOf(file)) is not { } bytes) return null;
            try
            {
                var from = new SyncReader(bytes); byte format = from.One(); if (format != 1 && format != InFolder) return null;
                byte[] copy = from.Raw(32), device = from.Raw(32); var me = from.Id(); byte[] token = from.Raw(32); var id = from.Id(); byte[] mark = from.Bytes();
                var keys = new Dictionary<int, byte[]>(); for (int n = from.Many(68); n > 0; n--) { int k = from.Four(); keys[k] = from.Raw(64); }
                var signs = new byte[from.Many(64)][]; for (int i = 0; i < signs.Length; i++) signs[i] = from.Raw(64);
                var all = new Dictionary<ItemName, One>(); SyncItem? Item() => from.Bytes() is { Length: > 0 } item ? SyncItem.Read(item) : null;
                for (int n = from.Many(4); n > 0; n--) { bool news = from.One() == 1; byte[] own = from.Bytes(); SyncItem? here = Item(), came = Item(); if (here == null && came == null) return null; var one = new One(here, came, own, news); all[one.Times.Name] = one; }
                string folder = ""; var known = new Dictionary<ItemName, SyncItem>(); if (format == InFolder) { folder = from.Text(); for (int n = from.Many(2); n > 0; n--) { var item = SyncItem.Read(from.Bytes()); known[item.Name] = item; } }
                return new SyncTimes(copy, device, me, token, mark.Length > 0 ? mark : null, new SyncTimesKeys(id, keys, signs), all, format == InFolder ? SyncWay.Folder : SyncWay.Server, known) { _was = bytes, _folder = folder.Length > 0 ? folder : null };
            }
            catch (SyncFormatException) { return null; }
        }
    }
}
