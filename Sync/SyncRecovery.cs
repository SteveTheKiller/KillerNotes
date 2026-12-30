using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>What a new recovery code is worth now.</summary>
    public enum SyncNewCode
    {
        /// <summary>It counts, and the one before is worth nothing.</summary>
        Counts,
        /// <summary>It counts in 7 days if nobody stops it. Until then the one before does.</summary>
        Waits,
        /// <summary>The old code that was typed isn't the one that counts. Nothing was changed.</summary>
        WrongOld,
    }

    public enum SyncRecovered
    {
        /// <summary>This device belongs now. <c>SyncLoop.Open</c> starts it.</summary>
        Yes,
        /// <summary>Nothing lies there under this code.</summary>
        NotThere,
        /// <summary>Another code has taken its place.</summary>
        Replaced,
        /// <summary>It's a new one that doesn't count yet.</summary>
        Waits,
        /// <summary>The calendar or notepad here is closed or locked.</summary>
        Closed,
        /// <summary>There are two device lists in the folder. A device that still belongs has to say which one is right.</summary>
        Unclear,
        /// <summary>Somebody has looked at the names of the devices, and they aren't theirs.</summary>
        NotTheirs,
    }

    // The recovery code. Nobody keeps it, not even the device that made it, so whatever needs it has to be done while somebody
    // has it at hand. If that breaks off in the middle, it's done again with the same code and goes on where it was.
    public sealed partial class SyncLoop
    {
        /// <summary>The code from the setup was shown, and nobody has said that it's saved.</summary>
        private const string CodeNote = "loop:code";
        /// <summary>The number of a new code that was on its way, and nobody has heard that it counts. If the list names it one day, somebody has to know that the old one is worth nothing.</summary>
        private const string FreshNote = "loop:fresh";
        /// <summary>Whether that code counts now.</summary>
        private bool FreshCounts(SyncBook b) => _app.Store.GetNote(FreshNote) is { Length: SyncId.Size } fresh && SyncId.From(fresh).Equals(b.List.Recovery.Id);
        /// <summary>Before a waiting code's number: somebody wants to stop it.</summary>
        private const string StopNote = "loop:stop:";
        /// <summary>When this device tried the last time to end the 7 days.</summary>
        private const string WaitNote = "loop:wait";
        /// <summary>Before a way and a code's number: that code isn't on the list anymore, and the way may still have it.</summary>
        private const string GoneNote = "loop:gone:";
        /// <summary>The device that a recovery has made already.</summary>
        private const string SelfNote = "loop:self";
        /// <summary>Before a waiting code's number: when somebody came here with it for the first time. A folder doesn't know when the code was made, and the 7 days shall not begin again with every try.</summary>
        private const string SinceNote = "loop:since:";
        private static readonly TimeSpan Day = TimeSpan.FromDays(1);

        /// <summary>Somebody has saved the code that <see cref="TurnOn"/> has given, or a new one that counts although <see cref="UseCode"/> has never said so.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> SavedCode(CancellationToken stop)
        {
            try { return await In(b => { _app.Store.PutNote(CodeNote, null); if (FreshCounts(b)) _app.Store.PutNote(FreshNote, null); return true; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
        }

        /// <summary>
        /// Makes a new recovery code count. First show it, made with <see cref="SyncCode.Make"/>, and come here once somebody has
        /// saved it. It needs a connection. If it breaks off, the same call again goes on.
        /// </summary>
        /// <param name="old">The one that counts now, or null if nobody has it. Then the new one waits.</param>
        /// <returns>Null if the calendar or notepad is closed or locked.</returns>
        /// <exception cref="SyncPlaceException">The way that decides doesn't work right now.</exception>
        public async Task<SyncNewCode?> UseCode(SyncCode code, SyncCode? old, CancellationToken stop)
        {
            if (code.Kind != SyncCodeKind.Recovery || old != null && old.Kind != SyncCodeKind.Recovery) throw new ArgumentException("That's a pairing code.");
            await _one.WaitAsync(stop).ConfigureAwait(false);
            ISyncPlace? asOld = null;
            try
            {
                await In(b => { Here(b); Decided(); return 0; }, stop).ConfigureAwait(false);
                var by = Decides ?? throw new SyncPlaceException(SyncProblem.Unreachable); await Learn(by, stop).ConfigureAwait(false); if (Halted) throw new SyncPlaceException(SyncProblem.LockedOut);
                // Something is written here, so as in a pass, every way is read first. The file could be older than anybody knows.
                if (!by.Read) await Fetch(by, stop).ConfigureAwait(false);
                foreach (var road in _roads) if (!road.Read) await On(road, new List<Road>(), () => Fetch(road, stop)).ConfigureAwait(false);
                await In(b => { Decided(); return 0; }, stop).ConfigureAwait(false);
                if (Holds(by)) throw new SyncPlaceException(SyncProblem.Behind);
                // If this was begun before, the code has its own keys already.
                var (paper, entry) = await EntryOf(code).ConfigureAwait(false); paper ??= DeviceKeys.Make(); var before = old == null ? null : (await EntryOf(old).ConfigureAwait(false)).Paper;
                // The server takes its word at once from the old code, and from a device only after 7 days.
                if (before != null && by.Place is ISyncServer) asOld = await In(b => _ways(new SyncDoor(b.Keys, before.Id, old!.Token)).First(w => w.Way == by.Way), stop).ConfigureAwait(false);
                for (int i = 0; i < Tries; i++)
                {
                    byte[] number = Array.Empty<byte>(), step = number;
                    var said = await In<SyncNewCode?>(b =>
                    {
                        number = b.Keys.NumberOfDevice(paper!.Id);
                        if (b.List.Recovery.Id.Equals(paper.Id) || b.List.Pending?.Id.Equals(paper.Id) == true)
                        {
                            if (entry != null && CodeOf(b, paper.Id) == null) b.Change(new[] { Tell(paper, code, entry) });
                            _app.Store.PutNote(CodeNote, null); _app.Store.PutNote(FreshNote, null); foreach (var road in _roads) if (road != by) Need(road.Way, Everything);
                            return b.List.Pending == null ? SyncNewCode.Counts : SyncNewCode.Waits;
                        }
                        if (old != null && before?.Id.Equals(b.List.Recovery.Id) != true) return SyncNewCode.WrongOld;
                        entry = code.SealRecovery(paper, b.List, b.Keys); step = before != null ? b.ReplaceRecovery(paper.Public, before) : b.AskRecovery(paper.Public);
                        b.Change(new[] { Tell(paper, code, entry) }); _app.Store.PutNote(FreshNote, paper.Id.ToBytes()); return null;
                    }, stop).ConfigureAwait(false);
                    if (said == SyncNewCode.Counts && asOld != null) await Off(asOld).ConfigureAwait(false);
                    if (said != null) return said;
                    // The way in first, or a code could count that finds nothing.
                    await (asOld ?? by.Place).Paper(number, SyncCode.PassOf(code.Token), code.Place, entry!, stop).ConfigureAwait(false);
                    await by.Place.AddStep(step, stop).ConfigureAwait(false); await Learn(by, stop).ConfigureAwait(false); if (Halted) throw new SyncPlaceException(SyncProblem.LockedOut);
                }
                throw new SyncPlaceException(SyncProblem.Damaged);

                async Task<(DeviceKeys? Paper, byte[]? Entry)> EntryOf(SyncCode c)
                {
                    // This device may know it although it never got there.
                    byte[]? known = await In(b => _app.Store.All().Where(e => e.Name.Kind == OneCode).Select(e => CodeOf(b, e.Name.Id)).FirstOrDefault(k => k != null && SyncBytes.Compare(k.Place, c.Place) == 0)?.Entry, stop).ConfigureAwait(false);
                    foreach (byte[]? e in new[] { known, known == null ? await by.Place.ReadBox(c.Place, stop, b => c.OpenRecovery(b, out _, out _, out _)).ConfigureAwait(false) : null }) if (e != null && c.OpenRecovery(e, out var keys, out _, out _)) return (keys, e);
                    return (null, null);
                }
                // Otherwise it would go only after 7 days. If this was done before, it isn't let in anymore.
                async Task Off(ISyncPlace place)
                {
                    byte[] number = await In(b => b.Keys.NumberOfDevice(before!.Id), stop).ConfigureAwait(false);
                    try { await place.LockOut(number, stop).ConfigureAwait(false); } catch (SyncPlaceException ex) when (ex.Problem == SyncProblem.LockedOut) { }
                }
            }
            catch (ClosedException) { return null; }
            finally { (asOld as IDisposable)?.Dispose(); _one.Release(); }
        }

        /// <summary>The new code that waits shall not count. The next <see cref="Pass"/> that has a connection stops it.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> StopCode(CancellationToken stop)
        {
            try { return await In(b => { Here(b); if (b.List.Pending is { } waits) _app.Store.PutNote(StopNote + waits.Id, new byte[] { 1 }); return true; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
        }

        /// <summary>Whatever a pass has to do for the recovery codes.</summary>
        /// <returns>Whether the list changed.</returns>
        private async Task<bool> Codes(Road by, CancellationToken stop)
        {
            bool changed = await Step(by, b => b.List.Pending is { } waits && _app.Store.GetNote(StopNote + waits.Id) != null ? b.StopRecovery() : null, stop).ConfigureAwait(false);
            await In(b => { foreach (string n in _app.Store.Notes(StopNote).ToArray()) if (b.List.Pending is not { } waits || n != StopNote + waits.Id) { _app.Store.PutNote(n, null); _wrote = true; } return 0; }, stop).ConfigureAwait(false);
            // Any device does this. The server's clock decides, so with a wrong one here it's tried once a day and refused.
            bool due = await In(b =>
            {
                if (!(b.List.RecoveryChanges <= Now()) || At(_app.Store.GetNote(WaitNote)) is { } last && (Now() - last).Duration() < Day) return false;
                _app.Store.PutNote(WaitNote, BitConverter.GetBytes(Now().Ticks)); return true;
            }, stop).ConfigureAwait(false);
            return due && await Step(by, b => b.List.RecoveryWaits ? b.EndRecoveryWait() : null, stop).ConfigureAwait(false) || changed;
        }

        /// <summary>The list has changed. A code that isn't on it anymore shall not open anything, on any way.</summary>
        private void Went(SyncList before, SyncList now)
        {
            foreach (var paper in new[] { before.Recovery, before.Pending })
                if (paper != null && !paper.Id.Equals(now.Recovery.Id) && now.Pending?.Id.Equals(paper.Id) != true) foreach (var road in _roads) if (road.Way != SyncWay.Local) _app.Store.PutNote(GoneNote + (int)road.Way + ":" + paper.Id, new byte[] { 1 });
        }
        private async Task TakeCodesOff(Road road, CancellationToken stop)
        {
            string start = GoneNote + (int)road.Way + ":"; var gone = await In(b => _app.Store.Notes(start).Select(n => SyncId.Parse(n.Substring(start.Length))).Select(p => (Paper: p, Number: b.Keys.NumberOfDevice(p))).ToArray(), stop).ConfigureAwait(false);
            foreach (var (paper, number) in gone)
            {
                await road.Place.LockOut(number, stop).ConfigureAwait(false);
                await In(b => { var item = new ItemName(OneCode, paper); if (_app.Store.Get(item)?.State is { Deleted: false }) b.Change(new[] { ItemChange.Delete(item) }); _app.Store.PutNote(start + paper, null); _wrote = true; return 0; }, stop).ConfigureAwait(false);
            }
        }

        // ---- every device is gone, and somebody has the code ----

        /// <summary>
        /// Brings everything back with nothing but the recovery code. It goes in as one more device, adds this one, and is done.
        /// If it breaks off, the same call again goes on with the device that it has made already.
        /// </summary>
        /// <param name="file">Where the calendar or notepad is.</param>
        /// <param name="name">What the others will call this device.</param>
        /// <param name="boxes"><see cref="SyncServer.ForBoxes(Uri?)"/> or <see cref="SyncFolder.ForBoxes"/>.</param>
        /// <param name="way">Makes the same way with what lets somebody in.</param>
        /// <param name="isRight">Asked with the names of the devices before this one joins them, where nobody but the folder says which list is the newest. Without it, nobody is asked.</param>
        /// <returns>What came out, and for a code that waits, from when on it counts.</returns>
        public static Task<(SyncRecovered Said, DateTime? From)> Recover(ISyncApp app, ISyncSecrets secrets, string file, string name, SyncCode code, ISyncPlace boxes, Func<SyncDoor, ISyncPlace> way, CancellationToken stop, Func<IReadOnlyList<string>, Task<bool>>? isRight = null)
        {
            if (code.Kind != SyncCodeKind.Recovery || !SyncList.IsName(name)) throw new ArgumentException("It takes a recovery code, and a name of up to 100 characters.");
            return Recover(app, secrets, file, name, code, boxes, way, System.IO.File.Exists, stop, isRight);
        }
        internal static async Task<(SyncRecovered, DateTime?)> Recover(ISyncApp app, ISyncSecrets secrets, string file, string name, SyncCode code, ISyncPlace boxes, Func<SyncDoor, ISyncPlace> way, Func<string, bool> isThere, CancellationToken stop, Func<IReadOnlyList<string>, Task<bool>>? isRight = null, string? folder = null)
        {
            if (await boxes.ReadBox(code.Place, stop, b => code.OpenRecovery(b, out _, out _, out _)).ConfigureAwait(false) is not { } entry || !code.OpenRecovery(entry, out var paper, out var list, out var keys)) return (SyncRecovered.NotThere, null);
            byte[]? made = null, was = null, seen = null; string since = SinceNote + paper!.Id; if (!await app.Together(() => { made = app.Store.GetNote(SelfNote); was = app.Store.GetNote(MeNote); seen = app.Store.GetNote(since); }, stop).ConfigureAwait(false)) return (SyncRecovered.Closed, null);
            var memory = new InMemory(); var book = new SyncBook(memory, paper!, list!, keys!); var place = way(new SyncDoor(keys!, paper!.Id, code.Token) { Record = new SyncRecordOf(memory, () => book, paper) });
            var today = DateTime.MinValue; var early = new List<SyncListStep>();   // an end of the 7 days that came too early, and everything behind it, as long as the list hasn't gone on without it
            try
            {
                // It goes the same way as the devices, which take no end of the 7 days that comes too early.
                await Follow().ConfigureAwait(false);
                if (!Counts() && Waits())
                {
                    var after = early.ToArray();
                    // Maybe its 7 days are over, and no device was left to say so. The server's clock knows, and this one here may be wrong.
                    if (place.Ordered) { await place.AddStep(book.EndRecoveryWait(), stop).ConfigureAwait(false); await Follow().ConfigureAwait(false); }
                    // Or a server has lost everything and got all steps back at one moment. Then a device's end looks too early
                    // although it wasn't, and nobody could follow with the code. It's believed only if no other step has taken its
                    // place, which is what happens to one that was really too early. A thief's code gets nothing from it, because all others check.
                    else if (book.Branches.Count == 0 && book.List.Since is { } first)
                    {
                        if (At(seen) == null || At(seen) > first) { byte[] now = BitConverter.GetBytes(first.Ticks); if (!await app.Together(() => app.Store.PutNote(since, now), stop).ConfigureAwait(false)) return (SyncRecovered.Closed, null); }
                        // Its own 7 days here are over. The other devices still count theirs, so this takes nothing from them.
                        if (book.List.RecoveryChanges <= today) { await place.AddStep(book.EndRecoveryWait(), stop).ConfigureAwait(false); await Follow().ConfigureAwait(false); }
                    }
                    if (Counts() || Waits()) { book.Believes = true; if (!place.Ordered) await Follow().ConfigureAwait(false); else foreach (var s in Counts() ? after : early.ToArray()) Learn(s); }
                }
                // Somebody who was removed can have gone on from an older list. The code itself can't tell the two apart.
                if (book.Branches.Count > 0) return (SyncRecovered.Unclear, null);
                if (!Counts()) return Waits() ? (SyncRecovered.Waits, book.List.RecoveryChanges) : (SyncRecovered.Replaced, null);

                if (!place.Ordered && isRight != null && !await isRight(book.List.Members.Select(m => m.Name).ToArray()).ConfigureAwait(false)) return (SyncRecovered.NotTheirs, null);

                // Maybe it was done already, and the app ended before anybody could see that. Keys that can't be read are as good as none here, because that's why somebody uses the code.
                var old = was == null ? null : SyncSelf.Readable(secrets, SyncId.From(was)); if (old != null && IsCopy(old, file, isThere)) old = null;
                if (old != null && book.List.Find(old.Keys.Id) != null)
                {
                    old.In(folder);
                    await place.Admit(book.Keys.NumberOfDevice(old.Keys.Id), SyncCode.PassOf(old.Token), stop).ConfigureAwait(false); return (SyncRecovered.Yes, null);
                }
                var me = made == null ? null : SyncSelf.Readable(secrets, SyncId.From(made));
                if (me == null || book.List.HasRemoved(me.Keys.Id))
                {
                    // Written down before the list names it, or every try would leave one more device there.
                    me = SyncSelf.Make(secrets, file, folder); byte[] id = me.Keys.Id.ToBytes(); if (!await app.Together(() => app.Store.PutNote(SelfNote, id), stop).ConfigureAwait(false)) return (SyncRecovered.Closed, null);
                    me.Save();
                }
                else me.In(folder);
                for (int i = 0; i < Tries && book.List.Find(me.Keys.Id) == null; i++) { await place.AddStep(book.Add(me.Keys.Public, name), stop).ConfigureAwait(false); await Follow().ConfigureAwait(false); }
                if (book.List.Find(me.Keys.Id) == null) throw new SyncPlaceException(SyncProblem.Damaged);
                await place.Admit(book.Keys.NumberOfDevice(me.Keys.Id), SyncCode.PassOf(me.Token), stop).ConfigureAwait(false);
                if (!await Begin(app, me, book.List, book.Keys, place.Way, stop, ask: true, isThere: isThere).ConfigureAwait(false)) return (SyncRecovered.Closed, null);
                return (SyncRecovered.Yes, null);
            }
            finally { (place as IDisposable)?.Dispose(); }

            bool Counts() => book.List.Recovery.Id.Equals(paper.Id);
            bool Waits() => book.List.Pending?.Id.Equals(paper.Id) == true;
            async Task Follow()
            {
                var steps = await place.Steps(book.Mark(place.Way, steps: true), stop).ConfigureAwait(false);
                // Without an order, each one is tried until nothing fits anymore, and whatever is left may follow on an early end.
                if (!place.Ordered)
                {
                    // First as they were the first time that somebody came here with this code, and then as they are now.
                    if (steps.Count > 0) today = steps[0].Arrived.ToUniversalTime();
                    if (At(seen) is { } first && first <= today) Check(book.Learn(place.Way, steps.Select(s => new SyncListStep(s.Bytes, first, null)).ToArray(), false));
                    Check(book.Learn(place.Way, steps, false)); early.Clear(); early.AddRange(steps); return;
                }
                foreach (var s in steps) { int number = book.List.Number; var said = Learn(s); if (book.List.Number > number) early.Clear(); else if (early.Count > 0 || said == SyncRefusal.TooEarly) early.Add(s); }
            }
            SyncRefusal Learn(SyncListStep s) { var said = book.Learn(s.Bytes, s.Arrived); Check(said); if (place.Ordered) book.SetMark(place.Way, s.Next, steps: true); return said; }
            void Check(SyncRefusal said) { if (said == SyncRefusal.Newer) throw new SyncPlaceException(SyncProblem.Newer); }
        }

        /// <summary>What a recovery code remembers while it follows the steps, which is nothing for later.</summary>
        private sealed class InMemory : ISyncStore
        {
            private readonly Dictionary<ItemName, SyncEntry> _entries = new Dictionary<ItemName, SyncEntry>(); private readonly Dictionary<string, byte[]> _notes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public long Count { get; set; }
            public SyncEntry? Get(ItemName name) => _entries.TryGetValue(name, out var e) ? e : null;
            public void Put(SyncEntry entry) => _entries[entry.Name] = entry;
            public IEnumerable<SyncEntry> All() => _entries.Values.ToArray();
            public IEnumerable<ItemName> Waiting() => _entries.Values.Where(e => e.Held != null).Select(e => e.Name).ToArray();
            public IEnumerable<ItemName> Lacking(SyncWay way) => _entries.Values.Where(e => (e.Missing & way) != 0).Select(e => e.Name).ToArray();
            public byte[]? GetNote(string name) => _notes.TryGetValue(name, out byte[]? b) ? b : null;
            public void PutNote(string name, byte[]? value) { if (value == null) _notes.Remove(name); else _notes[name] = value; }
            public IEnumerable<string> Notes(string start) => _notes.Keys.Where(n => n.StartsWith(start, StringComparison.Ordinal)).ToArray();
        }
    }
}
