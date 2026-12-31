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
        /// <summary>
        /// Transactions run on the window's thread, and nobody can type meanwhile. So one that has taken this long ends after
        /// what it's at, and the rest comes in the next one.
        /// </summary>
        private static readonly TimeSpan Blink = TimeSpan.FromMilliseconds(50);
        /// <summary>At most so many are received in one transaction or sent in one call, and so many shown or reported in one transaction.</summary>
        private const int Some = 100, Most = 200;
        /// <summary>
        /// About so many are shown in the next transaction. How long the app takes to write them is only known afterwards, so
        /// this follows from the one before, and it grows slowly, because the next ones can be bigger.
        /// </summary>
        internal int Portion = Least; private const int Least = 10;
        /// <summary>How long something takes. A test has its own idea of that.</summary>
        internal Func<TimeSpan> Spent = Watch;
        /// <summary>The newest format that this app reads. A test can be ahead of its time.</summary>
        internal byte Reads = SyncBook.Reads;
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
            /// <summary>There are files that can't be read, so nobody can say that it's all here.</summary>
            internal bool Unread;
            /// <summary>And some that another device has put there, and that are still on the way.</summary>
            internal bool Late;
            /// <summary>
            /// Another device's signed list says that this one's device list is old. Whatever this one sent now could be read by a
            /// device that was removed. An item under an unknown key doesn't count for this, because anybody can make one.
            /// </summary>
            internal bool Behind;
            /// <summary>Only a folder: when the recovery code's file was there the last time, exactly as it should be, and whether it couldn't be put back since.</summary>
            internal DateTime? CodesAt; internal bool NoCode;
            /// <summary><see cref="SyncFound.Apart"/></summary>
            internal IReadOnlyCollection<string> Apart = Array.Empty<string>();
            /// <summary><see cref="SyncFound.Damaged"/>, and since when.</summary>
            internal readonly Dictionary<string, DateTime> Damaged = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            internal void Broken(IReadOnlyCollection<string> devices, DateTime now)
            {
                foreach (string d in Damaged.Keys.Where(d => !devices.Contains(d)).ToArray()) Damaged.Remove(d);
                foreach (string d in devices) if (!Damaged.ContainsKey(d)) Damaged[d] = now;
            }
            /// <summary>Something went there or was refused, so it has to be read again.</summary>
            internal bool Again;
            /// <summary>In how many steps this device has looked for older ones that it doesn't keep.</summary>
            internal int Looked;
            /// <summary>When everything was there the last time, or null before the file was asked.</summary>
            internal DateTime? Last;
            /// <summary>Stored, and not read again since. After a restart they still count as missing.</summary>
            internal readonly List<(string Number, SyncEntry Entry)> Stored = new List<(string, SyncEntry)>();
            /// <summary>What came from there since then. <see cref="SyncBook.Receive(SyncWay, byte[], byte[])"/> has judged those itself.</summary>
            internal readonly HashSet<string> Back = new HashSet<string>(StringComparer.Ordinal);
            /// <summary>
            /// How far it was read when it was read to its end the last time. And what went to the server since, also if nobody
            /// knows whether it arrived. In a folder nobody reads what they wrote themselves.
            /// </summary>
            internal byte[]? Mark; internal readonly HashSet<string> Sent = new HashSet<string>(StringComparer.Ordinal);
            /// <summary>This run's number lies there, so any other one that comes after it is somebody else's.</summary>
            internal bool Named;
            /// <summary>It belongs to what <see cref="WhileLocked"/> has made.</summary>
            internal bool Given;

            /// <summary>When it was asked for files the last time and for which, or null if it has to be asked now.</summary>
            internal DateTime? Asked; internal readonly HashSet<SyncFile> AskedFor = new HashSet<SyncFile>();
            /// <summary>Files that can't be read as they lie there.</summary>
            internal readonly HashSet<SyncFile> Bad = new HashSet<SyncFile>();
            /// <summary>The same for those that only a removed device has there. Another one can still bring the right one.</summary>
            internal readonly HashSet<SyncFile> BadLeft = new HashSet<SyncFile>();
            /// <summary>When it had no room left for a file, and how much that one would have needed.</summary>
            internal DateTime? Full; internal long FullFor;
            /// <summary>When it was told the last time what nobody needs.</summary>
            internal DateTime? Cleaned;
            /// <summary>When the server got to know this device, and when the last part went, for not asking too often.</summary>
            internal DateTime? Quick; internal TimeSpan? Part;

            /// <summary>It's in trouble and left alone until then, and how often in a row that has happened.</summary>
            internal TimeSpan? Until; internal int Fails;
            /// <summary>Somebody listens there, and whether they have heard something since the last pass.</summary>
            internal volatile bool Listens, News;
            /// <summary>This pass is for another way, so this one is only asked if something has to go there. And when it had one of its own.</summary>
            internal bool Rests; internal TimeSpan Passed;
        }

        private sealed class ClosedException : Exception { }

        private readonly ISyncApp _app;
        private readonly SyncSelf _me;
        private readonly Road[] _roads;
        /// <summary>What the ways were made with.</summary>
        private readonly SyncDoor _lets;
        /// <summary>The book has the list and the keys in memory too, so it's only used again if the transaction before was its own and ended well.</summary>
        private SyncBook? _book;
        private int _transaction, _good = -1;
        /// <summary>Something was written since the last look at the status, so one more line costs nothing.</summary>
        private bool _wrote;
        /// <summary>What came in from the others since the app was started.</summary>
        private readonly Dictionary<SyncId, DateTime> _heard = new Dictionary<SyncId, DateTime>();
        /// <summary>The computer's clock (UTC). Nothing that decides what's newer depends on it.</summary>
        internal Func<DateTime> Now = () => DateTime.UtcNow;

        /// <summary>Also for a recovery code, which comes in through another door for a moment.</summary>
        private readonly Func<SyncDoor, IEnumerable<ISyncPlace>> _ways;
        /// <summary>Those of an app without a folder, for another calendar or notepad that's on the server.</summary>
        private Func<SyncDoor, IEnumerable<ISyncPlace>> _server = _ => Array.Empty<ISyncPlace>();
        /// <summary>The folder that somebody has chosen, as this device knows it. Null with the server.</summary>
        public string? Folder => _me.Folder;
        /// <summary>It's somewhere else now. Only for one that syncs through a folder, and it counts once the loop is opened again.</summary>
        internal async Task Move(string folder, CancellationToken stop)
        {
            if (_me.Folder == null) throw new InvalidOperationException("It syncs through the server.");
            await _one.WaitAsync(stop).ConfigureAwait(false); try { _me.In(folder); } finally { _one.Release(); }
        }
        /// <summary>A pass and what somebody does with a recovery code both read the list and change it.</summary>
        private readonly SemaphoreSlim _one = new SemaphoreSlim(1, 1);

        private SyncLoop(ISyncApp app, SyncSelf me, SyncKeys keys, Func<SyncDoor, IEnumerable<ISyncPlace>> ways) { _app = app; _me = me; _ways = ways; _roads = ways(_lets = new SyncDoor(keys, me) { Record = new Pages(this) }).Select(w => new Road(w)).ToArray(); }

        /// <summary>What a folder remembers is in the file too, and it's written in the same kind of transaction as everything else.</summary>
        private sealed class Pages : ISyncRecord
        {
            private readonly SyncLoop _loop; internal Pages(SyncLoop loop) => _loop = loop;
            public Task<T> In<T>(Func<SyncPages, T> work, CancellationToken stop) => _loop.In(b => work(new SyncPages(_loop._app.Store, b.List, b.Keys, _loop._me.Keys)), stop);
        }

        // ---- what lies in the file ----

        internal static SyncId? DeviceOf(ISyncStore store) => store.GetNote(MeNote) is { Length: SyncId.Size } me ? SyncId.From(me) : null;
        internal static SyncList? ListOf(ISyncStore store) => store.GetNote(ListNote) is { } list ? SyncList.Read(list) : null;
        internal static byte[]? ListBytesOf(ISyncStore store) => store.GetNote(ListNote);
        internal static SyncKeys? KeysOf(ISyncStore store)
        {
            if (store.GetNote(KeysNote) is not { } bytes) return null;
            var from = new SyncReader(bytes); var copy = from.Id(); var keys = new Dictionary<int, byte[]>();
            while (from.Left > 0) { int number = from.Four(); keys[number] = from.Raw(SyncCrypto.KeySize); }
            return new SyncKeys(copy, keys);
        }
        private static string StepOf(int list) => StepNote + list.ToString("D10", System.Globalization.CultureInfo.InvariantCulture);
        /// <summary>The steps of the list that counted, as they came. A way that has lost everything gets them again.</summary>
        internal static IReadOnlyList<byte[]> KeptSteps(ISyncStore store) => store.Notes(StepNote).OrderBy(n => n, StringComparer.Ordinal).Select(n => store.GetNote(n)!).ToArray();

        private static void Keep(ISyncStore store, SyncList list, SyncKeys keys)
        {
            var to = new MemoryStream(); to.Raw(keys.Copy.ToBytes()); foreach (var k in keys.All.OrderBy(k => k.Key)) { to.Four(k.Key); to.Raw(k.Value); }
            store.PutNote(ListNote, list.ToBytes()); store.PutNote(KeysNote, to.ToArray());
        }

        /// <summary>This device belongs from now on.</summary>
        /// <param name="still">For one whose keys are saved already: whether somebody still wants it, asked in the same transaction.</param>
        /// <returns>False if the calendar or notepad is closed or locked, or if nobody wants it anymore. Nothing was changed then.</returns>
        internal static async Task<bool> Begin(ISyncApp app, SyncSelf me, SyncList list, SyncKeys keys, SyncWay ways, CancellationToken stop, Action<SyncBook>? more = null, bool ask = false, Func<string, bool>? isThere = null, Func<bool>? still = null)
        {
            if (still == null) me.Save();   // first, because a file that names a device whose keys are nowhere is worth nothing
            byte[]? was = null; bool wanted = true; bool done = await app.Together(() =>
            {
                if (still != null && !(wanted = still())) return;
                was = app.Store.GetNote(MeNote);
                // A file that was copied from one of the others knows what its things were when it was copied. That's true for
                // this device too, so what was changed here since is found, and the rest isn't taken for something of its own.
                // One that has stopped knows nothing that counts: its marks may be somebody else's too, or too high for the others.
                if (KeysOf(app.Store)?.Copy.Equals(keys.Copy) == true && StoppedIn(app.Store) == SyncStop.None && app.Store.Count <= SyncBook.Ahead) foreach (string n in app.Store.Notes("").ToArray()) app.Store.PutNote(n, null); else app.Clear();
                app.Store.PutNote(MeNote, me.Keys.Id.ToBytes()); Keep(app.Store, list, keys);
                if (list.Number > 1) app.Store.PutNote(OlderNote, SyncCrypto.Sha256(list.ToBytes()));
                if (ask) app.Store.PutNote(HoldNote, new[] { Joining });
                if ((ways & SyncWay.Server) != 0) app.Store.PutNote(NewNote, BitConverter.GetBytes(DateTime.UtcNow.Ticks));
                var book = new SyncBook(app.Store, me.Keys, list, keys); book.Use(ways); more?.Invoke(book);
            }, stop).ConfigureAwait(false);
            if (done && was != null && SyncId.From(was) is var old && !old.Equals(me.Keys.Id)) me.Follows(old, isThere ?? File.Exists);
            return done && wanted;
        }

        /// <param name="ways">
        /// Makes the ways that are turned on, also one that can't be reached now. A way that wasn't there the last time gets
        /// everything, and one that's missing here is off from now on.
        /// </param>
        /// <param name="file">Where the calendar or notepad is.</param>
        /// <returns>Null if sync is off, or if the file is closed or locked. <see cref="WhyOff(ISyncApp, ISyncSecrets, string, CancellationToken)"/> knows more.</returns>
        public static Task<SyncLoop?> Open(ISyncApp app, ISyncSecrets secrets, string file, Func<SyncDoor, IEnumerable<ISyncPlace>> ways, CancellationToken stop) => Open(app, secrets, file, ways, File.Exists, stop);
        internal static async Task<SyncLoop?> Open(ISyncApp app, ISyncSecrets secrets, string file, Func<SyncDoor, IEnumerable<ISyncPlace>> ways, Func<string, bool> isThere, CancellationToken stop, Func<string, Func<SyncDoor, IEnumerable<ISyncPlace>>>? folders = null)
        {
            byte[]? device = null; SyncKeys? keys = null; SyncWay had = 0; long count = 0;
            if (!await app.Together(() => { device = app.Store.GetNote(MeNote); keys = KeysOf(app.Store); had = SyncBook.WaysOf(app.Store); count = app.Store.Count; }, stop).ConfigureAwait(false)) return null;
            if (device == null || keys == null || SyncSelf.Load(secrets, SyncId.From(device)) is not { } me || IsCopy(me, file, isThere)) return null;
            if (me.File != file) me.Moved(file);
            // Whoever has chosen a folder never gets the server, also in an app that can't use one.
            var chosen = me.Folder == null ? ways : folders?.Invoke(me.Folder) ?? throw new SyncPlaceException(SyncProblem.Unreachable);
            var loop = new SyncLoop(app, me, keys, chosen) { _secrets = secrets, _isThere = isThere, _copy = keys.Copy, _server = ways }; var on = loop._roads.Aggregate((SyncWay)0, (all, r) => all | r.Way);
            loop.Say(SyncPeople.Load(secrets));
            // A file that knows less than what this device has sent is a backup that was put back.
            bool older = count < me.Sent;
            try { if (on != had || older) await loop.In(b => { if (on != had) loop.Use(b, on, on & ~had); if (older && loop.Hold == 0) app.Store.PutNote(HoldNote, new[] { Restored }); return 0; }, stop).ConfigureAwait(false); return loop; }
            catch (ClosedException) { return null; }
        }

        private void Use(SyncBook book, SyncWay on, SyncWay more)
        {
            book.Use(on);
            foreach (var road in _roads) if ((more & road.Way) != 0) { Need(road.Way, road.Place is ISyncServer ? TheCopy : Everything); if (road.Place is ISyncServer) _app.Store.PutNote(NewNote, BitConverter.GetBytes(Now().Ticks)); }
        }

        // ---- what the app can ask, from any thread ----

        /// <summary>A signed step took this device off the list. It sends nothing anymore.</summary>
        public bool Removed { get; private set; }
        /// <summary>It was removed, or it has stopped by itself. Either way it reads and sends nothing.</summary>
        private bool Halted { get; set; }
        /// <summary>This device's own number in here, for an app that has to take its keys away without this file (<see cref="SyncMeans.Forget"/>). It never leaves the device, and no log may have it.</summary>
        public string Device => _me.Keys.Id.ToString();
        /// <summary>Without a server, there are two device lists, and only a person can say which one is right (<see cref="Choose"/>).</summary>
        public bool Forked => _branches.Count > 0;
        private volatile IReadOnlyList<SyncBranch> _branches = Array.Empty<SyncBranch>();
        /// <summary>Nothing goes there, and nobody changes the list there, until it's clear which list is the right one.</summary>
        private bool Holds(Road road) => road.Behind || !road.Place.Ordered && (Forked || _heldUntil != null);
        /// <summary><see cref="SyncStatus.HeldUntil"/></summary>
        private DateTime? _heldUntil;
        /// <summary>The answer to <see cref="SyncState.Forked"/>: that list is right. The next pass goes on with it.</summary>
        /// <param name="branch"><see cref="SyncBranch.Number"/></param>
        /// <returns>False if the calendar or notepad is closed or locked, or if it isn't asked anymore.</returns>
        public async Task<bool> Choose(byte[] branch, CancellationToken stop)
        {
            await _one.WaitAsync(stop).ConfigureAwait(false);
            try { if (!await In(b => b.Choose(branch, _branches), stop).ConfigureAwait(false)) return false; _branches = Array.Empty<SyncBranch>(); }
            catch (ClosedException) { return false; }
            finally { _one.Release(); }
            Hurry(); return true;
        }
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
        /// <summary>The answer to <see cref="SyncState.Emptied"/>: it's the right folder, and it's to have everything again. The next pass does that.</summary>
        public async Task FillAgain(CancellationToken stop) { foreach (var road in _roads) if (road.Trouble == SyncProblem.Emptied && road.Place is SyncFolder folder) await folder.FillAgain(stop).ConfigureAwait(false); Hurry(); }
        /// <summary>Somebody has read <see cref="SyncStatus.LeftOut"/> and <see cref="SyncStatus.Wrong"/>. A device that does it again is named again.</summary>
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
            await _one.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                if (await In(b => { if (_app.Store.GetNote(ToldNote) == null) Told(); return Stopped; }, stop).ConfigureAwait(false) != SyncStop.None) { await OnlyHear(stop).ConfigureAwait(false); await Tell(stop).ConfigureAwait(false); return true; }
                var open = _roads.Where(r => r.Until == null).ToList(); _older = _called = _moved = false; bool both = await In(b => Hold, stop).ConfigureAwait(false) == 0 || await OnlyRead(open, stop).ConfigureAwait(false);
                if (both) await Both(open, stop).ConfigureAwait(false);
                if (_older && !Halted) await OnlyRead(open, stop).ConfigureAwait(false);
                if (Halted)await EndOffers(stop).ConfigureAwait(false);
                await Tell(stop).ConfigureAwait(false);
                if (both && !_older && !Halted) { await Rest(open, stop).ConfigureAwait(false); if (_wrote || _moved || open.Count < _roads.Length) await Tell(stop).ConfigureAwait(false); }
                return true;
            }
            catch (SyncStopException ex)
            {
                try { await In(b => { Stop(ex.Why); return 0; }, stop).ConfigureAwait(false); await Tell(stop).ConfigureAwait(false); return true; }
                catch (ClosedException) { return false; }
            }
            catch (ClosedException) { return false; }
            finally { _one.Release(); }
        }

        /// <summary>
        /// This device has stopped. All that's left for it is to hear that somebody removed it, because a phone erases itself then.
        /// It reads none of the items for that and changes none, as maybe that isn't possible.
        /// </summary>
        private async Task OnlyHear(CancellationToken stop)
        {
            var open = _roads.Where(r => r.Until == null && r.Way != SyncWay.Local).ToList();
            foreach (var road in open.ToArray())
            {
                if (Removed) return;
                await On(road, open, async () =>
                {
                    var steps = await road.Place.Steps(await In(b => b.Mark(road.Way, steps: true), stop).ConfigureAwait(false), stop).ConfigureAwait(false);
                    if (steps.Count > 0) await In(b => { if (b.HearsItsRemoval(road.Way, steps, road.Place.Ordered)) Keep(_app.Store, b.List, b.Keys); return 0; }, stop).ConfigureAwait(false);
                    road.Trouble = null;
                }).ConfigureAwait(false);
            }
        }

        /// <summary>Reads and writes.</summary>
        private async Task Both(List<Road> open, CancellationToken stop)
        {
            bool looked = false; var lockedOut = new HashSet<SyncId>();
            for (int i = 0; i < Tries; i++)
            {
                for (int round = 0; round < Rounds && open.Count > 0 && !Halted && !_older; round++)
                {
                    bool busy = false;
                    foreach (var road in open.ToArray())
                    {
                        if (_older || (round > 0 || road.Rests) && !road.Again && !await In(b => b.Missing(road.Way).Any(), stop).ConfigureAwait(false)) continue;
                        busy = true;
                        await On(road, open, async () =>
                        {
                            if (round == 0) { await Make(road, stop).ConfigureAwait(false); await Learn(road, stop).ConfigureAwait(false); }
                            if (Halted)return;
                            if (round == 0 && await LockOut(road, stop).ConfigureAwait(false) is var gone && road == Decides) lockedOut.UnionWith(gone);
                            bool news = await Fetch(road, stop).ConfigureAwait(false); if (_older) return;
                            if (news || !looked) { await Look(stop).ConfigureAwait(false); looked = true; }
                            await Store(road, stop).ConfigureAwait(false);
                            road.Trouble = null;
                        }).ConfigureAwait(false);
                    }
                    if (!busy) break;
                }
                if (Halted || _older || !await Settle(open, lockedOut, stop).ConfigureAwait(false)) break;
            }
            // What was changed here gets its count also without a connection, so that it comes before whatever arrives later.
            if (!looked && !Halted && !_older && _roads.Any(r => r.Read)) await Look(stop).ConfigureAwait(false);
        }

        private async Task<T> In<T>(Func<SyncBook, T> work, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested(); T answer = default!; int mine = 0; bool off = false;
            bool open = await _app.Together(() =>
            {
                // Somebody turned sync off, or put another file in this place.
                if (off = _app.Store.GetNote(MeNote) is not { Length: SyncId.Size } me || !SyncId.From(me).Equals(_me.Keys.Id)) return;
                mine = ++_transaction; if (_good != mine - 1) _book = null;
                var book = _book ??= new SyncBook(_app.Store, _me.Keys, ListOf(_app.Store)!, KeysOf(_app.Store)!);
                // Before anything else, because a released app may have written something that can't even be read again.
                if (Stopped == SyncStop.None && SyncBook.IsUsedUp(_app.Store.Count)) Stop(SyncStop.UsedUp);
                Ask(); answer = work(book); Ask();
                void Ask() { Removed = book.Removed; Halted = Removed || Stopped != SyncStop.None; }
            }, stop).ConfigureAwait(false);
            if (!open || off) throw new ClosedException();
            _good = mine; return answer;
        }

        /// <summary>Why this device has stopped by itself. It's in the file, so it stays like that after a restart, until the device joins again.</summary>
        private const string StoppedNote = "loop:stopped";
        private SyncStop Stopped => StoppedIn(_app.Store);
        private static SyncStop StoppedIn(ISyncStore store) => store.GetNote(StoppedNote) is { Length: 1 } why ? (SyncStop)why[0] : SyncStop.None;
        private void Stop(SyncStop why) => _app.Store.PutNote(StoppedNote, new[] { (byte)why });

        private async Task Learn(Road road, CancellationToken stop)
        {
            byte[]? mark = await In(b => b.Mark(road.Way, steps: true), stop).ConfigureAwait(false);
            var steps = await road.Place.Steps(mark, stop).ConfigureAwait(false);
            if (steps.Count == 0 && road.Place.Ordered) return;
            await KeepOlder(road, steps, stop).ConfigureAwait(false);   // first, because after this the way doesn't give them again
            var last = await In(b =>
            {
                int gone = b.List.Removed.Count; var worst = SyncRefusal.None;
                if (!road.Place.Ordered)
                {
                    // All of them at once, because two that don't match have to be seen before one is taken.
                    var list = b.List; worst = b.Learn(road.Way, steps, false, (before, step) => { _wrote = true; Followed(road, b, step); Went(before, b.List); }, Now());
                    if (b.List != list) Keep(_app.Store, b.List, b.Keys);
                    _branches = b.Branches; _heldUntil = b.HeldUntil;
                }
                else foreach (var s in steps)
                {
                    var before = b.List; var refusal = b.Learn(road.Way, new[] { s }, true);
                    if (refusal != SyncRefusal.None && worst != SyncRefusal.Newer) worst = refusal;
                    if (b.List.Number > before.Number) { _wrote = true; Followed(road, b, s.Bytes); Went(before, b.List); }
                    if (worst == SyncRefusal.Newer) return worst;
                }
                // Everything counts as missing again then, whatever was stored before.
                if (b.List.Removed.Count > gone) foreach (var r in _roads) r.Stored.Clear();
                return worst;
            }, stop).ConfigureAwait(false);
            if (last == SyncRefusal.Newer) throw new SyncPlaceException(SyncProblem.Newer);
        }

        /// <summary>A step counts now. It's kept as it came, and the other ways are to get it.</summary>
        private void Followed(Road road, SyncBook book, byte[] step)
        {
            _app.Store.PutNote(StepOf(book.List.Number), step); Keep(_app.Store, book.List, book.Keys);
            foreach (var other in _roads) { if (other != road) Need(other.Way, Steps); other.Bad.Clear(); }   // a new key may open what couldn't be read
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
                // This device's own item says whether somebody else writes under its name, so it comes before anything that it could be about.
                byte[]? mine = null; var items = found.Items; if (items.Count > 0) { mine = await In(b => b.Keys.NumberOf(Mine), stop).ConfigureAwait(false); items = items.OrderBy(i => SyncBytes.Compare(i.Number, mine) == 0 ? 0 : 1).ToArray(); }
                int at = 0, told = 0;
                do
                {
                    int from = at;
                    news |= await In(b =>
                    {
                        var since = Spent(); int to = from; string dropped = DropNote + (int)road.Way + ":";
                        if (found.Lost && from == 0) { b.Lost(road.Way); Need(road.Way, Everything); foreach (string n in _app.Store.Notes(dropped).ToArray()) _app.Store.PutNote(n, null); road.Asked = null; }
                        for (; to < items.Count && to < from + Some && (to == from || Spent() - since < Blink); to++)
                        {
                            var (number, bytes) = items[to]; bool unknown = false; string hex = SyncBytes.ToHex(number); road.Back.Add(hex); _wrote = true; long count = _app.Store.Count;
                            // It was written again, so nobody has let go of it there. In a folder that's only so if this device did it, see Store.
                            if (road.Place.Ordered && _app.Store.GetNote(dropped + hex) != null) _app.Store.PutNote(dropped + hex, null);
                            ItemName? shown = null; var said = b.Receive(road.Way, number, bytes, out var author, (item, had) => { unknown = IsFromAnother(road, item, had); if (!road.Place.Ordered && had != null && Counts(had.Full)) shown = item.Name; });
                            // It's in the trash now. This device's own file still has it from before, and whoever comes in after the others have let go of it would find only that.
                            if (shown is { } name && _app.Store.Get(name) is { } e && !e.Full.Deleted && !Counts(e.Full) && (e.Missing & road.Way) == 0) _app.Store.Put(new SyncEntry(e.State, e.Held, e.Missing | road.Way));
                            if (said == SyncRefusal.None && live) _heard[author] = now;
                            if (said == SyncRefusal.TooFar) road.Back.Remove(hex);   // whoever sent that would do it again, so this device's own went there once and that's enough
                            // This device wrote that, and doesn't know it. So the file is older than that.
                            if ((unknown || _app.Store.Count > count) && Hold == 0) { _app.Store.PutNote(HoldNote, new[] { Restored }); _older = true; }
                        }
                        if (to == items.Count) { b.SetMark(road.Way, found.Next); if (!found.More) Delivered(b, since); }
                        at = to; return to > from && _app.Store.Waiting().Any();
                    }, stop).ConfigureAwait(false);
                }
                while (at < items.Count);
                // If it ends in between, the rest still counts as missing, and goes there once more.
                while (!found.More && told < road.Stored.Count) await In(b => { Delivered(b, Spent()); return 0; }, stop).ConfigureAwait(false);
                mark = found.Next; more = found.More; road.Unread = found.Unread > 0; road.Late = found.Late > 0; road.Behind = found.Behind; road.Apart = found.Apart; road.Broken(found.Damaged, now);

                void Delivered(SyncBook b, TimeSpan since)
                {
                    int first = told; for (; told < road.Stored.Count && (told == first || Spent() - since < Blink); told++) if (!road.Back.Contains(road.Stored[told].Number)) b.Delivered(road.Way, road.Stored[told].Entry);
                }
            }
            road.Stored.Clear(); road.Back.Clear(); road.Sent.Clear(); road.Mark = mark; road.Read = true; road.At = now; road.Again = false;
            return news;
        }

        /// <summary>A number for this run of the app. It's in this device's own item as soon as this run has sent something, see <see cref="Sign"/>.</summary>
        private readonly byte[] _run = SyncCrypto.Random(16);
        private ItemName Mine => new ItemName(OnePass, _me.Keys.Id);
        /// <summary>
        /// A computer that was copied as a whole is the same device twice, with the same keys and the same counts. Whatever one of
        /// them changes counts as known to the other one, so of two texts one would go without a word. That's certain when one count
        /// of this device's stands for two different things, or when this run's number stood there and then one that this file doesn't
        /// know, with a count that isn't older. The one that notices stops, and the other one goes on.
        ///
        /// Both go on counting while they have no connection, so how far they are says nothing. But the file has every item with the
        /// last count that this device gave it. If one comes in with a higher one, it was changed with another file: that of the other
        /// computer, or this one before a backup was put back. A text of this device can't be replaced by one of the other computer's
        /// without that.
        /// </summary>
        /// <returns>This item knows more of this device than its file does. That's a backup, or the first that's heard of the other one.</returns>
        private bool IsFromAnother(Road road, SyncItem item, SyncEntry? had)
        {
            var me = _me.Keys.Id;
            if (had != null) foreach (var known in new[] { had.State, had.Held }) if (known != null) foreach (string part in item.Parts)
                foreach (var v in item.Values(part)) if (v.Mark.Device.Equals(me) && known.Values(part).Any(k => k.Mark.Equals(v.Mark) && !k.SameAs(v))) throw new SyncStopException(SyncStop.Twin);
            bool mine = item.Name.Equals(Mine); long theirs = CountOf(item), ours = had == null ? 0 : CountOf(had.Full);
            if (Hold == 0 && theirs > ours && theirs > Before)
                return road.Named && !(mine && item.Shown("run")?.SameAs(PartValue.Of(_run)) == true) ? throw new SyncStopException(SyncStop.Twin) : true;
            if (!mine) return false;
            // What the file has counts, and not this run's own number, because the app can be open twice with one file.
            if (road.Named && theirs >= ours && had?.Full.Shown("run") is { } run && item.Shown("run")?.SameAs(run) != true) throw new SyncStopException(SyncStop.Twin);
            return theirs > ours;

            long CountOf(SyncItem i) => Math.Max(i.Seen.TryGetValue(me, out long seen) ? seen : 0, i.Gone.TryGetValue(me, out long gone) ? gone : 0);
        }

        /// <summary>
        /// Up to this count nothing is said about it: what this device did before somebody answered that question, and before the app
        /// had this note. Some of it can still arrive from a device that was away. Only this file has the note.
        /// </summary>
        private const string ToldNote = "loop:told";
        private long Before => _app.Store.GetNote(ToldNote) is { Length: 8 } told ? BitConverter.ToInt64(told, 0) : long.MaxValue;
        private void Told() => _app.Store.PutNote(ToldNote, BitConverter.GetBytes(Math.Max(_app.Store.Count, _me.Sent)));

        private async Task Store(Road road, CancellationToken stop)
        {
            if (road.Way == SyncWay.Local || Holds(road)) return;
            Queue<ItemName>? left = null;
            do
            {
                // Signing takes a while, but one call for each transaction would be too many for the server.
                long count = 0; byte[]? mark = null; var some = new List<(SyncEntry Entry, SealedItem Sealed)>();
                do await In(b =>
                {
                    left ??= new Queue<ItemName>(_app.Store.Lacking(road.Way).OrderBy(n => n.Equals(Mine) ? 0 : 1)); var since = Spent(); int before = some.Count;
                    while (left.Count > 0 && some.Count < Some && (some.Count == before || Spent() - since < Blink))
                    {
                        if (b.Missing(road.Way, left.Dequeue()) is not { } entry) continue;
                        var bytes = b.SealWithTimes(entry, _app as ISyncTimes); some.Add((entry, bytes)); string dropped = DropNote + (int)road.Way + ":" + SyncBytes.ToHex(bytes.Number); if (_app.Store.GetNote(dropped) != null) _app.Store.PutNote(dropped, null);
                    }
                    count = _app.Store.Count; mark = b.Mark(road.Way); return 0;
                }, stop).ConfigureAwait(false);
                while (left!.Count > 0 && some.Count < Some);
                if (some.Count == 0) return;
                _me.Sending(count); road.Again = true; if (road.Way == SyncWay.Server) foreach (var s in some) road.Sent.Add(SyncBytes.ToHex(s.Sealed.Number));
                var stored = await road.Place.Store(some.Select(s => s.Sealed).ToArray(), mark, stop).ConfigureAwait(false);
                for (int i = 0; i < some.Count; i++) if (stored[i])
                {
                    road.Stored.Add((SyncBytes.ToHex(some[i].Sealed.Number), some[i].Entry));
                    if (some[i].Entry.Name.Equals(Mine) && some[i].Entry.Full.Shown("run")?.Here is { } run && SyncBytes.Compare(run, _run) == 0) road.Named = true;
                }
            }
            while (left.Count > 0);
        }

        // ---- the app's rows ----

        private async Task Look(CancellationToken stop)
        {
            var times = new Dictionary<ItemName, int>(); var showing = new SyncBook.Showing(); (HashSet<ItemName> Asked, HashSet<ItemName> Few)? going = null;
            while (await In(b => Look(b, times, showing, ref going), stop).ConfigureAwait(false)) { }
            var heard = SyncTimes.WayOf(_roads.Aggregate((SyncWay)0, (all, r) => all | r.Way)); if (_roads.All(r => r.Read || r.Way != heard)) HasShown = true;
        }
        /// <summary>
        /// Everything the server or the folder had was read and shown since this was opened. Until then the app may know something from
        /// <see cref="SyncTimes"/> that its own rows don't say yet.
        /// </summary>
        public bool HasShown { get => _hasShown; private set => _hasShown = value; }
        private volatile bool _hasShown;

        /// <summary>
        /// Everything that was changed here is reported before anything is shown, and in the same transaction, or a text that
        /// somebody saved just now would be written over and nobody would know.
        /// </summary>
        /// <param name="going">What waits for <see cref="Answer"/>, and what goes without asking, found once for all transactions of one look.</param>
        /// <returns>Whether there's more.</returns>
        private bool Look(SyncBook book, Dictionary<ItemName, int> times, SyncBook.Showing showing, ref (HashSet<ItemName> Asked, HashSet<ItemName> Few)? going)
        {
            if (!Report(book, times)) return true;
            Sign(book); BringBack(book);
            if (going == null)
            {
                var (items, _, asks) = Vanishing(); var names = new HashSet<ItemName>(items.Select(e => e.Name)); var none = new HashSet<ItemName>(); going = asks ? (names, none) : (none, names);
            }
            var (asked, few) = going.Value; var since = Spent(); var show = Take(book, i => IsOwn(i) || !asked.Contains(i.Name) && _app.Ready(i), showing, since);
            if (show.Count > 0) _wrote = true;
            if (show.Count(i => few.Contains(i.Name) && !Counts(i)) is var went && went > 0) _app.Store.PutNote(WentNote, BitConverter.GetBytes(Now().Ticks).Concat(BitConverter.GetBytes(Went() + went)).ToArray());
            show = show.Where(i => !IsOwn(i)).ToArray(); if (show.Count == 0) return !showing.Done;
            _app.Write(show); Took(show.Count, since);
            return !Report(book, times) || !showing.Done;
        }
        /// <summary>As many as fit into one transaction, see <see cref="Portion"/>. At least one step is looked at.</summary>
        private IReadOnlyList<SyncItem> Take(SyncBook book, Func<SyncItem, bool>? ready, SyncBook.Showing showing, TimeSpan since)
        {
            bool looked = false; return book.Show(ready, showing, n => { bool enough = n >= Portion || looked && Spent() - since >= Blink; looked = true; return enough; });
        }
        /// <summary>A few that took no time say nothing about how many would fit.</summary>
        private void Took(int items, TimeSpan since)
        {
            double took = (Spent() - since).TotalMilliseconds, most = Blink.TotalMilliseconds;
            if (items >= Portion || took > most) Portion = Math.Max(Least, Math.Min(Math.Min(Most, Portion * 2), (int)(items * most / Math.Max(took, 1))));
        }
        private static bool IsOwn(SyncItem item) => item.Kind.StartsWith(Own, StringComparison.Ordinal);

        /// <summary>
        /// Every device has an item of its own. It says which day it was here the last time, so one that's quiet for weeks is
        /// noticed, over any way. It says how the server knows it, so that any other device can have it let in again if the server
        /// loses everything. And it says which ways are on there, see <see cref="Elsewhere"/>.
        ///
        /// An app that knows a newer format than 1 says which one, so the others can name the device that they're too old for. This
        /// item itself stays in format 1 forever, and goes out before anything that's newer, or they couldn't read that either.
        ///
        /// The number of this run goes along with whatever else this device sends, and not by itself, because a phone starts many
        /// times a day only to look. An app that doesn't know it passes over it. See <see cref="IsFromAnother"/>.
        /// </summary>
        private void Sign(SyncBook book)
        {
            var name = Mine; var state = _app.Store.Get(name)?.State; PartChange Says(string part, byte[] value) => new PartChange(part, PartType.Last, PartValue.Of(value));
            var says = new[] { Says("day", BitConverter.GetBytes(DayFrom(Now()).Ticks)), Says("pass", SyncCode.PassOf(_me.Token)), Says("ways", new[] { (byte)book.Ways }), Says("reads", new[] { Reads }) }.Where(p => state?.Shown(p.Name)?.SameAs(p.Value) != true && (p.Name != "reads" || Reads > 1)).ToArray();
            var run = Says("run", _run); if (state?.Shown("run")?.SameAs(run.Value) != true && (says.Length > 0 || _roads.Any(r => r.Way != SyncWay.Local && _app.Store.Lacking(r.Way).Any()))) says = says.Concat(new[] { run }).ToArray();
            if (says.Length > 0) { book.Change(new[] { ItemChange.Write(name, says) }); _wrote = true; }
        }

        /// <returns>False if it stopped because that's enough for one transaction. Then it starts with this again.</returns>
        private bool Report(SyncBook book, Dictionary<ItemName, int> times)
        {
            HashSet<SyncFile>? away = null; bool Here(SyncFile file) => !(away ??= new HashSet<SyncFile>(_app.FilesToLoad())).Contains(file);
            TimeSpan? since = null;
            for (int done = 0; _app.Changes() is { Count: > 0 } steps;)
            {
                since ??= Spent();   // comparing takes as long every time, so it doesn't count
                foreach (var step in steps)
                {
                    _wrote = true;
                    foreach (var c in step)
                    {
                        times.TryGetValue(c.Name, out int n); times[c.Name] = n + 1;
                        if (n == Repeats) throw new InvalidOperationException("Sync: the app reports the same change again and again.");
                    }
                    _app.Write(book.Change(step, Here));
                }
                if ((done += steps.Count) >= Most || Spent() - since >= Blink) return false;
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

        /// <summary>Long enough that such a file was read twice, see <see cref="SyncFolder.TryAgain"/>.</summary>
        private static readonly TimeSpan StaysDamaged = TimeSpan.FromMinutes(10);
        private async Task Tell(CancellationToken stop) { Status = await In(Tell, stop).ConfigureAwait(false); StatusChanged?.Invoke(); }

        private SyncStatus Tell(SyncBook b)
        {
            // Nothing of the items is read, because maybe that isn't possible.
            if (Stopped is var why && why != SyncStop.None)
                return new SyncStatus(_roads.Select(r => new SyncWayStatus(r.Way, SyncState.Removed, r.Last ??= At(_app.Store.GetNote(LastNote + (int)r.Way)), 0)).ToArray(), 0, 0, Array.Empty<SyncDevice>(), null, Array.Empty<SyncLeftOut>())
                    { Stopped = Removed ? SyncStop.None : why, RemovedBy = b.RemovedBy?.By, RemovedOn = b.RemovedBy?.On, NeverJoined = Hold == Joining };
            var now = Now(); var store = _app.Store; bool holds = Hold != 0; var (going, of, asks) = Removed || holds ? (Array.Empty<SyncEntry>(), 0, false) : Vanishing(); if (!asks) going = Array.Empty<SyncEntry>(); var asked = new HashSet<ItemName>(going.Select(e => e.Name));
            var load = new HashSet<SyncFile>(Removed ? Array.Empty<SyncFile>() : _app.FilesToLoad()); int here = _app.NotReported(); var send = new HashSet<ItemName>(); var ways = new List<SyncWayStatus>();
            foreach (var road in _roads)
            {
                string note = LastNote + (int)road.Way; var missing = store.Lacking(road.Way).ToArray(); int files = road.Way == SyncWay.Local ? 0 : b.Files(road.Way).Count(f => !load.Contains(f));   // what isn't here can't go either
                var state = Removed ? SyncState.Removed : road.Trouble is { } problem ? Of(problem) : !road.Place.Ordered && Forked ? SyncState.Forked : b.NeedsUpdate(road.Way) || road.Unread && WhoReadsMore() != null ? SyncState.Newer
                    : Holds(road) ? SyncState.Behind : holds || !road.Read || here > 0 || missing.Length > 0 || road.Unread || road.Late || b.CantRead(road.Way) ? SyncState.Working : SyncState.UpToDate;
                var kept = At(store.GetNote(note)); road.Last ??= kept;
                if (state == SyncState.UpToDate)
                {
                    if (files > 0) state = road.Full != null ? SyncState.Full : SyncState.Working;   // the texts are all there, so it has synced just now
                    road.Last = road.At;   // when the way was asked, and not when somebody looks at the status
                    if (kept != road.At && (_wrote || kept == null || (road.At - kept.Value).Duration() > Old)) store.PutNote(note, BitConverter.GetBytes(road.At.Ticks));
                }
                foreach (var n in missing) if (!n.Kind.StartsWith(Own, StringComparison.Ordinal)) send.Add(n);
                ways.Add(new SyncWayStatus(road.Way, state, road.Last, files));
            }
            _wrote = false; _own = OwnOnes(b);
            var leaving = Leaving(); var devices = b.List.Members.Select(m => Device(m.Id, m.Name)).ToArray();
            var by = going.Select(e => News(e).Device).Distinct().Select(d => b.List.NameOf(d) ?? "").Where(n => n.Length > 0).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var server = _roads.Where(r => r.Place is ISyncServer).Select(LastLook).Cast<(DateTime? At, long Used, long Limit, DateTime? Ends, HashSet<string> Unknown)?>().FirstOrDefault();
            var newer = ways.All(w => w.State != SyncState.Newer) ? null : WhoReadsMore();
            var vanished = asks ? new SyncVanished(going.Length, of, by, going.SelectMany(e => SyncBytes.FromHex(What(e))!).ToArray()) : null;
            return new SyncStatus(ways, send.Count + here, store.Waiting().Count(n => !asked.Contains(n) && !n.Kind.StartsWith(Own, StringComparison.Ordinal)), devices, vanished, b.LeftOut)
            {
                Code = b.List.RecoveryWaits ? SyncCodeState.NewOneWaits : store.GetNote(CodeNote) != null || FreshCounts(b) ? SyncCodeState.NotSaved : CodeOf(b, b.List.Recovery.Id) == null && _roads.All(r => r.Read) ? SyncCodeState.Missing : _roads.Any(r => r.NoCode) ? SyncCodeState.NotThere : SyncCodeState.Fine, HeldUntil = Removed ? null : _heldUntil,
                NewCode = FreshCounts(b) ? CodeOf(b, b.List.Recovery.Id)?.Place ?? Array.Empty<byte>() : null, NeverJoined = Removed && Hold == Joining, CodeChanges = b.List.RecoveryChanges, ListIsAt = Elsewhere(b), Space = server?.At == null ? null : (server.Value.Used, Math.Min(server.Value.Limit, Allowed)), SpaceGrows = server?.At != null && Math.Min(SyncServerInfo.Most, Allowed) is var most && most > server.Value.Limit ? most : null, CopyEnds = server?.Ends, FilesToLoad = load.Count, Question = holds && !Halted ? _question : null,
                RemovedBy = b.RemovedBy?.By, RemovedOn = b.RemovedBy?.On, NewerOn = newer?.Name, Offers = _offers, Wrong = b.Wrong, Branches = _branches, RenewsCode = b.RenewsCode && _roads.All(r => !r.Place.Ordered),
            };

            SyncMember? WhoReadsMore() => b.List.Members.FirstOrDefault(m => !m.Id.Equals(_me.Keys.Id) && store.Get(new ItemName(OnePass, m.Id))?.Full.Shown("reads")?.Here is { Length: 1 } reads && reads[0] > Reads);
            SyncDevice Device(SyncId device, string name)
            {
                var day = DayOf(device); bool isHeard = _heard.TryGetValue(device, out var heard) && !(day > heard);
                var one = new SyncDevice(device, name, device.Equals(_me.Keys.Id), leaving.Contains(device), isHeard ? heard : day, isHeard ? DayFrom(heard) : day);
                if (_asked.TryGetValue(device, out var asked) && !IsHere(device)) (one.Asked, one.AskedIn) = asked; if (_also.TryGetValue(device, out var also)) one.Also = also;
                one.Apart = !one.IsMe && _roads.Any(r => r.Apart.Count > 0 && r.Apart.Contains(SyncFolder.Short(b.Keys.NumberOfDevice(device))));
                // From a newer app it can't be read either, and sending it again wouldn't help.
                one.Damaged = !one.IsMe && _roads.Any(r => r.Damaged.Count > 0 && r.Damaged.TryGetValue(SyncFolder.Short(b.Keys.NumberOfDevice(device)), out var since) && now - since >= StaysDamaged) && WhoReadsMore()?.Id.Equals(device) != true;
                return one;
            }
        }
        /// <summary>As people have it here. It's shown as it is, because nobody knows where the other device was.</summary>
        private static DateTime DayFrom(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().Date;
        /// <summary>The day on which a device was here the last time, as far as it's known here, from its own item.</summary>
        private DateTime? DayOf(SyncId device) => At(_app.Store.Get(new ItemName(OnePass, device))?.Full.Shown("day")?.Here);
        /// <summary>Another device may have written anything, and that must not stop this one.</summary>
        private static DateTime? At(byte[]? ticks) => ticks is { Length: 8 } && BitConverter.ToInt64(ticks, 0) is var t && t >= 0 && t <= DateTime.MaxValue.Ticks ? new DateTime(t, DateTimeKind.Utc) : null;
        private static SyncState Of(SyncProblem problem) => problem switch
        {
            SyncProblem.Unreachable => SyncState.Unreachable, SyncProblem.TooMany => SyncState.TooMany, SyncProblem.LockedOut => SyncState.LockedOut, SyncProblem.Full => SyncState.Full,
            SyncProblem.Gone => SyncState.Gone, SyncProblem.Emptied => SyncState.Emptied, SyncProblem.Behind => SyncState.Behind, SyncProblem.Newer => SyncState.Newer, _ => SyncState.Damaged,
        };
    }
}
