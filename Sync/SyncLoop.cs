using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// Brings one calendar or notepad and its ways together, the same for both apps: what's new arrives, what was changed here
    /// goes out, and the device list is followed. Everything it has to know after a restart lies in the app's own file, so it can
    /// end anywhere and go on.
    ///
    /// Two rules hold for every way. Something counts as delivered only once the way was read again after it and didn't say that
    /// it lost anything. And after the app was started, a way is read once before anything goes there, because the file could
    /// come from a backup, and only the others would know.
    /// </summary>
    public sealed partial class SyncLoop
    {
        /// <summary>At most so many are received or sent in one transaction, and so many shown or reported. Transactions run on the window's thread.</summary>
        private const int Some = 100, Most = 200;
        /// <summary>How often a way is read and written in one pass, and how often an app may report the same item in one.</summary>
        private const int Rounds = 20, Repeats = 10;
        /// <summary>If more than this many disappear at once, and more than a quarter of everything, somebody has to say yes.</summary>
        private const int Few = 20;
        /// <summary>What goes within this time counts as at once, because another device sends many in pieces.</summary>
        private static readonly TimeSpan AtOnce = TimeSpan.FromHours(1);
        private const string ListNote = "loop:list", KeysNote = "loop:keys", MeNote = "loop:me", StepNote = "loop:step:", LastNote = "loop:last:", AskNote = "loop:ask", YesNote = "loop:yes", NoNote = "loop:no", WentNote = "loop:went";
        /// <summary>The loop's own items. No app ever sees one.</summary>
        private const string Own = "killer-sync", OnePass = Own + " pass";
        /// <summary>How old the time of the last sync in the file may get while nothing else is written there.</summary>
        private static readonly TimeSpan Old = TimeSpan.FromHours(6);
        /// <summary>A bit more than the longest pause between two passes.</summary>
        private static readonly TimeSpan Soon = TimeSpan.FromMinutes(20);

        private sealed class Road
        {
            internal Road(ISyncPlace place) => Place = place;
            internal readonly ISyncPlace Place;
            internal SyncWay Way => Place.Way;
            internal SyncProblem? Trouble;
            /// <summary>It was read to the end since the app was started, and when that was the last time.</summary>
            internal bool Read; internal DateTime At;
            /// <summary>Something went there or was refused, so it has to be read again.</summary>
            internal bool Again;
            /// <summary>When everything was there the last time, or null before the file was asked.</summary>
            internal DateTime? Last;
            /// <summary>Stored, and not read again since. After a restart they still count as missing.</summary>
            internal readonly List<(string Number, SyncEntry Entry)> Stored = new List<(string, SyncEntry)>();
            /// <summary>What came from there since then. <see cref="SyncBook.Receive"/> has judged those itself.</summary>
            internal readonly HashSet<string> Back = new HashSet<string>(StringComparer.Ordinal);
        }

        private sealed class ClosedException : Exception { }

        private readonly ISyncApp _app;
        private readonly SyncSelf _me;
        private readonly Road[] _roads;
        /// <summary>The book has the list and the keys in memory too, so it's only used again if the transaction before was its own and ended well.</summary>
        private SyncBook? _book;
        private int _transaction, _good = -1;
        /// <summary>Something was written since the last look at the status, so one more line costs nothing.</summary>
        private bool _wrote;
        /// <summary>What came in from the others since the app was started.</summary>
        private readonly Dictionary<SyncId, DateTime> _heard = new Dictionary<SyncId, DateTime>();
        /// <summary>The computer's clock (UTC). Nothing that decides what's newer depends on it.</summary>
        internal Func<DateTime> Now = () => DateTime.UtcNow;

        private SyncLoop(ISyncApp app, SyncSelf me, IEnumerable<ISyncPlace> ways) { _app = app; _me = me; _roads = ways.Select(w => new Road(w)).ToArray(); }

        // ---- what lies in the file ----

        internal static SyncList? ListOf(ISyncStore store) => store.GetNote(ListNote) is { } list ? SyncList.Read(list) : null;
        internal static SyncKeys? KeysOf(ISyncStore store)
        {
            if (store.GetNote(KeysNote) is not { } bytes) return null;
            var from = new SyncReader(bytes); var copy = from.Id(); var keys = new Dictionary<int, byte[]>();
            while (from.Left > 0) { int number = from.Four(); keys[number] = from.Raw(SyncCrypto.KeySize); }
            return new SyncKeys(copy, keys);
        }
        /// <summary>The steps of the list that counted, as they came. A way that has lost everything gets them again.</summary>
        internal static IReadOnlyList<byte[]> KeptSteps(ISyncStore store) => store.Notes(StepNote).OrderBy(n => n, StringComparer.Ordinal).Select(n => store.GetNote(n)!).ToArray();

        private static void Keep(ISyncStore store, SyncList list, SyncKeys keys)
        {
            var to = new MemoryStream(); to.Raw(keys.Copy.ToBytes()); foreach (var k in keys.All.OrderBy(k => k.Key)) { to.Four(k.Key); to.Raw(k.Value); }
            store.PutNote(ListNote, list.ToBytes()); store.PutNote(KeysNote, to.ToArray());
        }

        /// <summary>This device belongs from now on.</summary>
        internal static async Task<bool> Begin(ISyncApp app, SyncSelf me, SyncList list, SyncKeys keys, SyncWay ways, CancellationToken stop)
        {
            me.Save();   // first, because a file that names a device whose keys are nowhere is worth nothing
            return await app.Together(() =>
            {
                // A file that was copied from one of the others knows what its things were when it was copied. That's true for
                // this device too, so what was changed here since is found, and the rest isn't taken for something of its own.
                if (KeysOf(app.Store)?.Copy.Equals(keys.Copy) == true) foreach (string n in app.Store.Notes("").ToArray()) app.Store.PutNote(n, null); else app.Clear();
                app.Store.PutNote(MeNote, me.Keys.Id.ToBytes()); Keep(app.Store, list, keys);
                new SyncBook(app.Store, me.Keys, list, keys).Use(ways);
            }, stop).ConfigureAwait(false);
        }

        /// <param name="ways">
        /// Makes the ways that are turned on, also one that can't be reached now. A way that wasn't there the last time gets
        /// everything, and one that's missing here is off from now on.
        /// </param>
        /// <returns>Null if sync is off, or if the file is closed or locked.</returns>
        public static async Task<SyncLoop?> Open(ISyncApp app, ISyncSecrets secrets, string file, Func<SyncDoor, IEnumerable<ISyncPlace>> ways, CancellationToken stop)
        {
            byte[]? device = null; SyncKeys? keys = null; SyncWay had = 0;
            if (!await app.Together(() => { device = app.Store.GetNote(MeNote); keys = KeysOf(app.Store); had = SyncBook.WaysOf(app.Store); }, stop).ConfigureAwait(false)) return null;
            if (device == null || keys == null || SyncSelf.Load(secrets, SyncId.From(device)) is not { } me) return null;
            var loop = new SyncLoop(app, me, ways(new SyncDoor(keys, me))); var on = loop._roads.Aggregate((SyncWay)0, (all, r) => all | r.Way);
            try { if (on != had) await loop.In(b => { loop.Use(b, on, on & ~had); return 0; }, stop).ConfigureAwait(false); return loop; }
            catch (ClosedException) { return null; }
        }

        private void Use(SyncBook book, SyncWay on, SyncWay more)
        {
            book.Use(on);
            foreach (var road in _roads) if (road != Decides && road.Way != SyncWay.Local && (more & road.Way) != 0) _app.Store.PutNote(BackNote + (int)road.Way, new byte[] { 0 });
        }

        // ---- what the app can ask, from any thread ----

        /// <summary>A signed step took this device off the list. It sends nothing anymore.</summary>
        public bool Removed { get; private set; }
        /// <summary>Without a server, two devices changed the list at the same moment. One of them has to be paired again.</summary>
        public bool Forked { get; private set; }
        /// <summary>Why a way didn't work the last time, or null.</summary>
        public SyncProblem? Trouble(SyncWay way) => _roads.Where(r => r.Way == way).Select(r => r.Trouble).FirstOrDefault();
        /// <summary>Null before the first <see cref="Refresh"/> or <see cref="Pass"/>.</summary>
        public SyncStatus? Status { get; private set; }
        /// <summary>On the loop's own thread.</summary>
        public event Action? StatusChanged;
        /// <summary>Works out the status without asking any way, for the moment after the app was started or something was saved.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> Refresh(CancellationToken stop)
        {
            try { await Tell(stop).ConfigureAwait(false); return true; }
            catch (ClosedException) { return false; }
        }

        /// <summary>
        /// The answer to <see cref="SyncStatus.Vanished"/>, which counts in the next pass. With yes, they're deleted here too. With
        /// no, they come back everywhere.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        /// <param name="asked">The question that somebody has read. More may have arrived since, and the answer isn't for that.</param>
        public async Task<bool> Answer(SyncVanished asked, bool yes, CancellationToken stop)
        {
            try
            {
                return await In(b =>
                {
                    string note = yes ? YesNote : NoNote; _app.Store.PutNote(note, (_app.Store.GetNote(note) ?? Array.Empty<byte>()).Concat(asked.What).ToArray());
                    // After a no it still asks about the few that came since. Whoever wants the first ones back won't want those gone.
                    if (yes && _app.Store.GetNote(AskNote) != null) _app.Store.PutNote(AskNote, null);
                    if (_app.Store.GetNote(WentNote) != null) _app.Store.PutNote(WentNote, null);
                    return true;
                }, stop).ConfigureAwait(false);
            }
            catch (ClosedException) { return false; }
        }
        /// <summary>Somebody has read <see cref="SyncStatus.LeftOut"/>.</summary>
        public async Task<bool> ForgetLeftOut(CancellationToken stop)
        {
            try { return await In(b => { b.ForgetLeftOut(); return true; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
        }

        // ---- one pass ----

        /// <summary>Reads and writes every way until nothing is left to do. A way that doesn't work now is left for the next time, see <see cref="Trouble"/>.</summary>
        /// <returns>False if the calendar or notepad was closed or locked. Then nothing goes on before it's open again.</returns>
        public async Task<bool> Pass(CancellationToken stop)
        {
            try
            {
                var open = _roads.ToList(); bool looked = false; var lockedOut = new HashSet<SyncId>();
                for (int i = 0; i < Tries; i++)
                {
                    for (int round = 0; round < Rounds && open.Count > 0 && !Removed; round++)
                    {
                        bool busy = false;
                        foreach (var road in open.ToArray())
                        {
                            if (round > 0 && !road.Again && !await In(b => b.Missing(road.Way).Any(), stop).ConfigureAwait(false)) continue;
                            busy = true;
                            await On(road, open, async () =>
                            {
                                if (round == 0) await Learn(road, stop).ConfigureAwait(false);
                                if (Removed) return;
                                if (round == 0 && await LockOut(road, stop).ConfigureAwait(false) is var gone && road == Decides) lockedOut.UnionWith(gone);
                                bool news = await Fetch(road, stop).ConfigureAwait(false);
                                if (news || !looked) { await Look(stop).ConfigureAwait(false); looked = true; }
                                await Store(road, stop).ConfigureAwait(false);
                                road.Trouble = null;
                            }).ConfigureAwait(false);
                        }
                        if (!busy) break;
                    }
                    if (Removed || !await Settle(open, lockedOut, stop).ConfigureAwait(false)) break;
                }
                // What was changed here gets its count also without a connection, so that it comes before whatever arrives later.
                if (!looked && !Removed && _roads.Any(r => r.Read)) await Look(stop).ConfigureAwait(false);
                await Tell(stop).ConfigureAwait(false);
                return true;
            }
            catch (ClosedException) { return false; }
        }

        private async Task<T> In<T>(Func<SyncBook, T> work, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested(); T answer = default!; int mine = 0;
            bool open = await _app.Together(() =>
            {
                mine = ++_transaction; if (_good != mine - 1) _book = null;
                var book = _book ??= new SyncBook(_app.Store, _me.Keys, ListOf(_app.Store)!, KeysOf(_app.Store)!);
                answer = work(book); Removed = book.Removed;
            }, stop).ConfigureAwait(false);
            if (!open) throw new ClosedException();
            _good = mine; return answer;
        }

        private async Task Learn(Road road, CancellationToken stop)
        {
            byte[]? mark = await In(b => b.Mark(road.Way, steps: true), stop).ConfigureAwait(false);
            var steps = await road.Place.Steps(mark, stop).ConfigureAwait(false);
            if (steps.Count == 0) return;
            var last = await In(b =>
            {
                int gone = b.List.Removed.Count; var worst = SyncRefusal.None; bool rose;
                do
                {
                    rose = false; worst = SyncRefusal.None;
                    foreach (var s in steps)
                    {
                        int number = b.List.Number; var refusal = b.Learn(road.Way, new[] { s }, road.Place.Ordered);
                        if (refusal != SyncRefusal.None && worst != SyncRefusal.Newer) worst = refusal;
                        if (b.List.Number > number) { rose = _wrote = true; Followed(road, b, s.Bytes); }
                        if (road.Place.Ordered && worst == SyncRefusal.Newer) return worst;
                    }
                }
                while (rose && !road.Place.Ordered);   // without an order, a step may fit only after a later one
                // Everything counts as missing again then, whatever was stored before.
                if (b.List.Removed.Count > gone) foreach (var r in _roads) r.Stored.Clear();
                return worst;
            }, stop).ConfigureAwait(false);
            if (!road.Place.Ordered) Forked = last == SyncRefusal.Fork;
            if (last == SyncRefusal.Newer) throw new SyncPlaceException(SyncProblem.Newer);
        }

        /// <summary>A step counts now. It's kept as it came, and the other ways are to get it.</summary>
        private void Followed(Road road, SyncBook book, byte[] step)
        {
            _app.Store.PutNote(StepNote + book.List.Number.ToString("D10"), step); Keep(_app.Store, book.List, book.Keys);
            foreach (var other in _roads) if (other != road && other != Decides && other.Way != SyncWay.Local && _app.Store.GetNote(BackNote + (int)other.Way) == null) _app.Store.PutNote(BackNote + (int)other.Way, new byte[] { 0 });
        }

        /// <returns>Whether something waits to be shown.</returns>
        private async Task<bool> Fetch(Road road, CancellationToken stop)
        {
            // What comes in after a long pause may be from any time in it. The item that says the day is right then.
            var now = Now(); bool live = road.Read && (now - road.At).Duration() < Soon;
            byte[]? mark = await In(b => b.Mark(road.Way), stop).ConfigureAwait(false); bool news = false;
            for (bool more = true; more;)
            {
                var found = await road.Place.Fetch(mark, stop).ConfigureAwait(false);
                if (found.Lost) road.Stored.Clear();
                for (int at = 0; at == 0 || at < found.Items.Count; at += Some)
                {
                    int from = at, to = Math.Min(at + Some, found.Items.Count);
                    news |= await In(b =>
                    {
                        if (found.Lost && from == 0) b.Lost(road.Way);
                        for (int i = from; i < to; i++)
                        {
                            var (number, bytes) = found.Items[i]; road.Back.Add(SyncBytes.ToHex(number)); _wrote = true;
                            if (b.Receive(road.Way, number, bytes, out var author) == SyncRefusal.None && live) _heard[author] = now;
                        }
                        if (to == found.Items.Count)
                        {
                            b.SetMark(road.Way, found.Next);
                            if (!found.More) foreach (var (number, entry) in road.Stored) if (!road.Back.Contains(number)) b.Delivered(road.Way, entry);
                        }
                        return to > from && _app.Store.Waiting().Any();
                    }, stop).ConfigureAwait(false);
                }
                mark = found.Next; more = found.More;
            }
            road.Stored.Clear(); road.Back.Clear(); road.Read = true; road.At = now; road.Again = false;
            return news;
        }

        private async Task Store(Road road, CancellationToken stop)
        {
            var tried = new HashSet<ItemName>();
            while (road.Way != SyncWay.Local)
            {
                long count = 0; byte[]? mark = null;
                var some = await In(b =>
                {
                    var missing = b.Missing(road.Way).Where(e => !tried.Contains(e.Name)).Take(Some).Select(e => (Entry: e, Sealed: b.Seal(e))).ToArray();
                    count = _app.Store.Count; mark = b.Mark(road.Way); return missing;
                }, stop).ConfigureAwait(false);
                if (some.Length == 0) return;
                _me.Sending(count); road.Again = true;
                var stored = await road.Place.Store(some.Select(s => s.Sealed).ToArray(), mark, stop).ConfigureAwait(false);
                for (int i = 0; i < some.Length; i++) { tried.Add(some[i].Entry.Name); if (stored[i]) road.Stored.Add((SyncBytes.ToHex(some[i].Sealed.Number), some[i].Entry)); }
            }
        }

        // ---- the app's rows ----

        private async Task Look(CancellationToken stop)
        {
            var times = new Dictionary<ItemName, int>(); (HashSet<ItemName> Asked, HashSet<ItemName> Few)? going = null;
            while (await In(b => Look(b, times, ref going), stop).ConfigureAwait(false)) { }
        }

        /// <summary>
        /// Everything that was changed here is reported before anything is shown, and in the same transaction, or a text that
        /// somebody saved just now would be written over and nobody would know.
        /// </summary>
        /// <param name="going">What waits for <see cref="Answer"/>, and what goes without asking, found once for all transactions of one look.</param>
        /// <returns>Whether there's more.</returns>
        private bool Look(SyncBook book, Dictionary<ItemName, int> times, ref (HashSet<ItemName> Asked, HashSet<ItemName> Few)? going)
        {
            if (!Report(book, times, Most)) return true;
            Sign(book); BringBack(book);
            if (going == null)
            {
                var (items, _, asks) = Vanishing(); var names = new HashSet<ItemName>(items.Select(e => e.Name)); var none = new HashSet<ItemName>(); going = asks ? (names, none) : (none, names);
            }
            var (asked, few) = going.Value; int taken = 0; bool cut = false;
            var show = book.Show(i =>
            {
                if (!Ready(i)) return false;
                if (taken < Most) { taken++; return true; }
                cut = true; return false;
            });
            if (cut && show.Count == 0) { cut = false; show = book.Show(Ready); }   // one step has more items than that
            if (show.Count > 0) _wrote = true;
            if (show.Count(i => few.Contains(i.Name) && !Counts(i)) is var went && went > 0) _app.Store.PutNote(WentNote, BitConverter.GetBytes(Now().Ticks).Concat(BitConverter.GetBytes(Went() + went)).ToArray());
            show = show.Where(i => !IsOwn(i)).ToArray();
            if (show.Count > 0) { _app.Write(show); Report(book, times, int.MaxValue); }
            return cut;

            bool Ready(SyncItem i) => IsOwn(i) || !asked.Contains(i.Name) && _app.Ready(i);
        }
        private static bool IsOwn(SyncItem item) => item.Kind.StartsWith(Own, StringComparison.Ordinal);

        /// <summary>Every device has an item of its own that says which day it was here the last time. So one that's quiet for weeks is noticed, over any way.</summary>
        private void Sign(SyncBook book)
        {
            var name = new ItemName(OnePass, _me.Keys.Id); byte[] today = BitConverter.GetBytes(Now().Date.Ticks);
            if (_app.Store.Get(name)?.State?.Shown("day")?.Here is { } day && SyncBytes.Compare(day, today) == 0) return;
            book.Change(new[] { ItemChange.Write(name, new PartChange("day", PartType.Last, PartValue.Of(today))) }); _wrote = true;
        }

        /// <returns>False if it stopped because that's enough for one transaction.</returns>
        private bool Report(SyncBook book, Dictionary<ItemName, int> times, int most)
        {
            for (int done = 0; _app.Changes() is { Count: > 0 } steps;)
            {
                foreach (var step in steps)
                {
                    _wrote = true;
                    foreach (var c in step)
                    {
                        times.TryGetValue(c.Name, out int n); times[c.Name] = n + 1;
                        if (n == Repeats) throw new InvalidOperationException("Sync: the app reports the same change again and again.");
                    }
                    _app.Write(book.Change(step));
                }
                if ((done += steps.Count) >= most) return false;
            }
            return true;
        }

        // ---- many things disappear at once ----

        private bool Counts(SyncItem item) => !item.Deleted && !IsOwn(item) && _app.Counts(item);

        private SyncEntry[] Going() => _app.Store.Waiting().ToArray().Select(n => _app.Store.Get(n)!).Where(e => e.State != null && Counts(e.State) && !Counts(e.Full)).ToArray();
        /// <summary>
        /// What's here and would be gone, without what somebody has already answered, and whether that's enough to ask about. What
        /// went a moment ago counts too. Once it asks, it goes on asking, whatever is added or deleted here meanwhile.
        /// </summary>
        private (SyncEntry[] Items, int Of, bool Asks) Vanishing()
        {
            var going = Going(); var store = _app.Store;
            if (going.Length > 0) { var said = Said(YesNote); said.UnionWith(Said(NoNote)); going = going.Where(e => !said.Contains(What(e))).ToArray(); }
            else foreach (string note in new[] { YesNote, NoNote }) if (store.GetNote(note) != null) store.PutNote(note, null);
            bool asks = store.GetNote(AskNote) != null;
            if (going.Length == 0) { if (asks) store.PutNote(AskNote, null); return (going, 0, false); }
            int went = asks ? 0 : Went(); if (!asks && going.Length + went <= Few) return (going, 0, false);
            int of = store.All().Count(e => e.State != null && Counts(e.State));
            if (!asks && (going.Length + went) * 4 > of + went) { store.PutNote(AskNote, new byte[] { 1 }); asks = true; }
            return (going, of, asks);
        }
        /// <summary>How many went without asking just before.</summary>
        private int Went() => _app.Store.GetNote(WentNote) is { Length: 12 } went && At(went.Take(8).ToArray()) is { } last && (Now() - last).Duration() < AtOnce ? BitConverter.ToInt32(went, 8) : 0;

        /// <summary>One item as it came from the others. If anything new comes for it, that's another question.</summary>
        private static string What(SyncEntry e) => SyncBytes.ToHex(SyncBytes.Cut(SyncCrypto.Sha256(e.Held!.ToBytes()), 0, SyncId.Size));
        private HashSet<string> Said(string note)
        {
            var said = new HashSet<string>(StringComparer.Ordinal);
            if (_app.Store.GetNote(note) is { } bytes) for (int at = 0; at + SyncId.Size <= bytes.Length; at += SyncId.Size) said.Add(SyncBytes.ToHex(SyncBytes.Cut(bytes, at, SyncId.Size)));
            return said;
        }
        /// <summary>After a no, and all at once.</summary>
        private void BringBack(SyncBook book)
        {
            if (_app.Store.GetNote(NoNote) == null) return;
            book.Show(_ => false);   // what has arrived counts as seen from here on, or the no could be older than what it's about
            var no = Said(NoNote); no.ExceptWith(Said(YesNote));
            foreach (var step in Going().Where(e => no.Contains(What(e))).GroupBy(News).OrderBy(s => s.Key))
                _app.Write(book.Change(step.Select(e => ItemChange.Write(e.Name, Back(e.State!, e.Full))).ToArray()));
        }
        /// <summary>The newest change that isn't shown yet, which is the one that took it away. Items with the same one were changed together.</summary>
        private static SyncMark News(SyncEntry e) => e.Full.Gone.Concat(e.Full.Seen).Select(m => new SyncMark(m.Key, m.Value)).Where(m => !e.State!.Contains(m)).Max();
        /// <summary>Everything again if it was deleted. If it was only put away, just what says so.</summary>
        private static PartChange[] Back(SyncItem state, SyncItem full)
        {
            // Maybe it never had the part that says so, because it was never in the trash before.
            var away = full.Parts.Where(p => full.TypeOf(p) == PartType.Last && !(state.Shown(p)?.SameAs(full.Shown(p)!) ?? false)).Select(p => new PartChange(p, PartType.Last, state.Shown(p) ?? PartValue.None)).ToArray();
            return away.Length > 0 ? away : state.Parts.Select(p => new PartChange(p, state.TypeOf(p)!.Value, state.Shown(p)!)).ToArray();   // never none, because that would delete it
        }

        // ---- the status ----

        private async Task Tell(CancellationToken stop) { Status = await In(Tell, stop).ConfigureAwait(false); StatusChanged?.Invoke(); }

        private SyncStatus Tell(SyncBook b)
        {
            var now = Now(); var store = _app.Store; var (going, of, asks) = Removed ? (Array.Empty<SyncEntry>(), 0, false) : Vanishing(); if (!asks) going = Array.Empty<SyncEntry>(); var asked = new HashSet<ItemName>(going.Select(e => e.Name));
            int here = _app.NotReported(); var send = new HashSet<ItemName>(); var ways = new List<SyncWayStatus>();
            foreach (var road in _roads)
            {
                string note = LastNote + (int)road.Way; var missing = store.Lacking(road.Way).ToArray();
                var state = Removed ? SyncState.Removed : road.Trouble is { } problem ? Of(problem) : !road.Place.Ordered && Forked ? SyncState.Forked : b.NeedsUpdate(road.Way) ? SyncState.Newer
                    : !road.Read || here > 0 || missing.Length > 0 || b.CantRead(road.Way) ? SyncState.Working : SyncState.UpToDate;
                var kept = At(store.GetNote(note)); road.Last ??= kept;
                if (state == SyncState.UpToDate)
                {
                    road.Last = now;
                    if (_wrote || kept == null || (now - kept.Value).Duration() > Old) store.PutNote(note, BitConverter.GetBytes(now.Ticks));
                }
                foreach (var n in missing) if (!n.Kind.StartsWith(Own, StringComparison.Ordinal)) send.Add(n);
                ways.Add(new SyncWayStatus(road.Way, state, road.Last));
            }
            _wrote = false;
            var leaving = Leaving(); var devices = b.List.Members.Select(m => new SyncDevice(m.Id, m.Name, m.Id.Equals(_me.Keys.Id), leaving.Contains(m.Id), SeenOf(m.Id))).ToArray();
            var by = going.Select(e => News(e).Device).Distinct().Select(d => b.List.NameOf(d) ?? "").Where(n => n.Length > 0).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var vanished = asks ? new SyncVanished(going.Length, of, by, going.SelectMany(e => SyncBytes.FromHex(What(e))!).ToArray()) : null;
            return new SyncStatus(ways, send.Count + here, store.Waiting().Count(n => !asked.Contains(n) && !n.Kind.StartsWith(Own, StringComparison.Ordinal)), devices, vanished, b.LeftOut);

            DateTime? SeenOf(SyncId device)
            {
                var day = At(store.Get(new ItemName(OnePass, device))?.Full.Shown("day")?.Here);
                return _heard.TryGetValue(device, out var heard) && !(day > heard) ? heard : day;
            }
        }
        /// <summary>Another device may have written anything, and that must not stop this one.</summary>
        private static DateTime? At(byte[]? ticks) => ticks is { Length: 8 } && BitConverter.ToInt64(ticks, 0) is var t && t >= 0 && t <= DateTime.MaxValue.Ticks ? new DateTime(t, DateTimeKind.Utc) : null;
        private static SyncState Of(SyncProblem problem) => problem switch
        {
            SyncProblem.Unreachable => SyncState.Unreachable, SyncProblem.LockedOut => SyncState.LockedOut, SyncProblem.Full => SyncState.Full,
            SyncProblem.Gone => SyncState.Gone, SyncProblem.Newer => SyncState.Newer, _ => SyncState.Damaged,
        };
    }
}
