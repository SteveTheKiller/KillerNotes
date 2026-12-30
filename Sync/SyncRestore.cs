using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    // What a way has to have besides the items: the steps of the list, whoever may come in, and the entry of the recovery code.
    // Every device keeps all of that, so any one of them can fill a way that lost everything, or a new one.
    public sealed partial class SyncLoop
    {
        /// <summary>Before a way: what it doesn't have. It's one of the three below, and each has the ones before it in it.</summary>
        private const string NeedNote = "loop:need:";
        private const byte Steps = 1, Everything = 2, TheCopy = 3;
        /// <summary>The SHA-256 of the newest list whose step isn't kept here yet, because this device joined after it.</summary>
        private const string OlderNote = "loop:older";
        /// <summary>Before a way that got its steps back: when it gets them once more.</summary>
        private const string LaterNote = "loop:later:";
        /// <summary>Before a way: when somebody looked the last time who may come in there.</summary>
        private const string WhoNote = "loop:who:";
        /// <summary>One item for each recovery code: how it comes in, where its entry lies, and the entry, which only the code itself opens.</summary>
        private const string OneCode = Own + " code";

        private void Need(SyncWay way, byte what)
        {
            if (way != SyncWay.Local && (_app.Store.GetNote(NeedNote + (int)way)?[0] ?? 0) < what) { _app.Store.PutNote(NeedNote + (int)way, new[] { what }); _wrote = true; }
        }

        // ---- the steps from before this device joined ----

        /// <summary>
        /// Without them, a server that this device fills again would be worth nothing to the recovery code, whose entry begins with
        /// the first list. Each list names the one before it by its SHA-256, so nobody has to be trusted for this.
        /// </summary>
        private async Task KeepOlder(Road road, IReadOnlyList<SyncListStep> steps, CancellationToken stop)
        {
            byte[]? want = null; var keys = await In(b => { want = _app.Store.GetNote(OlderNote); return b.Keys; }, stop).ConfigureAwait(false);
            if (want == null || steps.Count == road.Looked) return;
            road.Looked = steps.Count;
            // Not in a transaction, because checking the keys on a list takes a while.
            var lists = new Dictionary<string, (byte[] Step, SyncList List)>(StringComparer.Ordinal); var found = new List<(byte[] Step, SyncList List)>();
            foreach (var s in steps) { keys.OpenList(s.Bytes, _ => null, out var list, out _); if (list?.Number > 1) lists[SyncBytes.ToHex(SyncCrypto.Sha256(list.ToBytes()))] = (s.Bytes, list); }
            while (lists.TryGetValue(SyncBytes.ToHex(want), out var next)) { found.Add(next); want = next.List.Before; }
            if (found.Count == 0) return;
            await In(b =>
            {
                foreach (var (step, list) in found) _app.Store.PutNote(StepOf(list.Number), step);
                _app.Store.PutNote(OlderNote, found.Last().List.Number > 2 ? want : null); _wrote = true;   // the first list was never a step
                return 0;
            }, stop).ConfigureAwait(false);
        }

        // ---- a way gets back what it doesn't have ----

        /// <summary>
        /// Turns sync on for a calendar or notepad that isn't in sync with anything yet. <c>Open</c> starts it then, and the
        /// first <see cref="Pass"/> makes the copy.
        /// </summary>
        /// <param name="file">Where the calendar or notepad is.</param>
        /// <param name="name">What the others will call this device.</param>
        /// <returns>The recovery code. Nobody can show it again, because nobody keeps it. Null if the calendar or notepad is closed or locked.</returns>
        public static Task<SyncCode?> TurnOn(ISyncApp app, ISyncSecrets secrets, string file, string name, CancellationToken stop) => TurnOn(app, secrets, file, name, null, stop);
        /// <param name="folder">Where a sync program or a network drive keeps it the same for everybody. Null for the server.</param>
        public static async Task<SyncCode?> TurnOn(ISyncApp app, ISyncSecrets secrets, string file, string name, string? folder, CancellationToken stop)
        {
            var me = SyncSelf.Make(secrets, file, folder); var paper = DeviceKeys.Make(); var code = SyncCode.Make(SyncCodeKind.Recovery); var keys = SyncKeys.Make(); var list = SyncList.First(me.Keys, name, paper.Public);
            var entry = Tell(paper, code, code.SealRecovery(paper, list, keys));
            if (await Begin(app, me, list, keys, 0, stop, b => { b.Change(new[] { entry }); app.Store.PutNote(CodeNote, new byte[] { 1 }); app.Store.PutNote(SyncBook.FirstNote, list.Seal(keys, me.Keys)); }).ConfigureAwait(false)) return code;
            me.Forget(); return null;
        }

        /// <summary>The whole copy was deleted on the server (<see cref="SyncState.Gone"/>), and somebody wants it back. The next <see cref="Pass"/> does it, and the other devices come in again by themselves.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> PutCopyBack(CancellationToken stop)
        {
            try { return await In(b => { foreach (var road in _roads) if (road.Place is ISyncServer) Need(road.Way, TheCopy); return true; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
        }

        /// <summary>
        /// Deletes the whole copy on the server: at once with the recovery code, and otherwise after 7 days, in which every device
        /// shows it and can stop it. Everything stays as it is on the devices.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        /// <exception cref="SyncPlaceException">The server can't be reached, or it doesn't know the code.</exception>
        public Task<bool> EndCopy(SyncCode? code, CancellationToken stop) => OnServer(async (road, server) =>
        {
            if (code == null) { await server.End(stop).ConfigureAwait(false); return; }
            var door = await In(b => new SyncDoor(b.Keys, b.List.Recovery.Id, code.Token), stop).ConfigureAwait(false); var with = _ways(door).OfType<ISyncServer>().First();
            try { await with.End(stop).ConfigureAwait(false); } finally { (with as IDisposable)?.Dispose(); }
        }, stop);
        /// <summary>Stops that.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        /// <exception cref="SyncPlaceException">The server can't be reached.</exception>
        public Task<bool> KeepCopy(CancellationToken stop) => OnServer((_, server) => server.Stay(null, stop), stop);
        /// <summary>And the next pass asks the server how it stands.</summary>
        private async Task<bool> OnServer(Func<Road, ISyncServer, Task> work, CancellationToken stop)
        {
            try
            {
                foreach (var road in _roads) if (road.Place is ISyncServer server)
                {
                    await work(road, server).ConfigureAwait(false);
                    await In(b => { string note = WhoNote + (int)road.Way; if (_app.Store.GetNote(note) is { } last) _app.Store.PutNote(note, new byte[8].Concat(last.Skip(8)).ToArray()); return 0; }, stop).ConfigureAwait(false);
                }
                return true;
            }
            catch (ClosedException) { return false; }
        }

        /// <summary>
        /// Turns sync off on this device alone. Everything stays as it is here, and on the others. They still show this device
        /// until one of them removes it.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> TurnOff(CancellationToken stop)
        {
            await _one.WaitAsync(stop).ConfigureAwait(false);
            try { await EndOffers(stop).ConfigureAwait(false); if (!await _app.Together(_app.Clear, stop).ConfigureAwait(false)) return false; _me.Forget(); return true; }
            finally { _one.Release(); }
        }

        /// <summary>The first device makes the copy on the server, and so does one whose person wants it back after it was deleted.</summary>
        private async Task Make(Road road, CancellationToken stop)
        {
            if (road.Place is not ISyncServer server) return;
            byte[]? me = null; Code? code = null; bool make = await In(b => { me = b.Keys.NumberOfDevice(_me.Keys.Id); code = CodeOf(b, b.List.Recovery.Id); return _app.Store.GetNote(NeedNote + (int)road.Way)?[0] == TheCopy; }, stop).ConfigureAwait(false);
            if (!make) return;
            // If nobody knows the code's entry anymore, the status asks for a new code. Until then one stands there that nobody has.
            code ??= new Code(SyncCrypto.Random(32), SyncCrypto.Random(32), SyncCrypto.Random(32), new byte[1]);
            await server.Make(me!, code.Number, code.Pass, code.Place, code.Entry, stop).ConfigureAwait(false);
            await In(b => { _app.Store.PutNote(NeedNote + (int)road.Way, new[] { Everything }); return 0; }, stop).ConfigureAwait(false);
        }

        private async Task PutBack(Road road, CancellationToken stop)
        {
            string note = NeedNote + (int)road.Way, later = LaterNote + (int)road.Way; byte need = 0; bool again = false, look = false;
            await In(b =>
            {
                need = _app.Store.GetNote(note)?[0] ?? 0; again = At(_app.Store.GetNote(later)) <= Now(); look = road.Place is ISyncServer && !(LastLook(road).At is { } last && (Now() - last).Duration() < Old);
                return 0;
            }, stop).ConfigureAwait(false);
            if (need > 0 || again)
            {
                var steps = await road.Place.Steps(null, stop).ConfigureAwait(false); await KeepOlder(road, steps, stop).ConfigureAwait(false);
                var there = steps.Select(s => SyncBytes.ToHex(SyncCrypto.Sha256(s.Bytes))).ToArray(); var kept = await In(b => KeptSteps(_app.Store), stop).ConfigureAwait(false);
                var put = again ? kept : Lacking(kept, there, road.Place.Ordered);
                // Where the steps have no order, the first list goes there too, so that whoever joins later can compare what follows it.
                if (!road.Place.Ordered && await In(b => _app.Store.GetNote(SyncBook.FirstNote), stop).ConfigureAwait(false) is { } first && !there.Contains(SyncBytes.ToHex(SyncCrypto.Sha256(first)))) put = new[] { first }.Concat(put).ToArray();
                foreach (byte[] step in put) await road.Place.AddStep(step, stop).ConfigureAwait(false);
                // The steps came back at one moment, so for a device that was away, a recovery code that has waited its 7 days
                // hasn't waited at all, and it takes no step after that one. After 7 days it does.
                bool once = !again && need > Steps && road.Place.Ordered && put.Count > 0;
                await In(b => { if (again || once) _app.Store.PutNote(later, once ? BitConverter.GetBytes((Now() + SyncList.Wait).Ticks) : null); return 0; }, stop).ConfigureAwait(false);
            }
            if (road.Way != SyncWay.Local) await TakeCodesOff(road, stop).ConfigureAwait(false);
            if (need >= Everything || look) await LetIn(road, need >= Everything, look, stop).ConfigureAwait(false);
            if (road.Place is SyncFolder folder && road.Way != SyncWay.Local && !((Now() - road.CodesAt)?.Duration() < Old))
                try
                {
                    foreach (var code in await In(b => Belong(b, road).Codes, stop).ConfigureAwait(false)) await folder.KeepPaper(code.Number, code.Place, code.Entry, stop).ConfigureAwait(false);
                    road.CodesAt = Now(); road.NoCode = false;
                }
                // Somebody may only have it open. In all other cases a person has to know, and it's tried again in the next pass.
                catch (SyncPlaceException ex) { road.NoCode |= ex.Problem != SyncProblem.Unreachable; }
            if (need > 0) await In(b => { _app.Store.PutNote(note, null); _wrote = true; return 0; }, stop).ConfigureAwait(false);
        }

        /// <summary>
        /// In a place with an order, a reader tries each step once. So if one in the middle is missing, everything after it has to
        /// come once more behind it. Whoever has a step already passes over it.
        /// </summary>
        internal static IReadOnlyList<byte[]> Lacking(IReadOnlyList<byte[]> kept, IReadOnlyList<string> there, bool ordered)
        {
            string[] mine = kept.Select(k => SyncBytes.ToHex(SyncCrypto.Sha256(k))).ToArray();
            if (!ordered) return kept.Where((_, i) => !there.Contains(mine[i])).ToArray();
            int has = 0; foreach (string t in there) if (has < mine.Length && t == mine[has]) has++;
            return kept.Skip(has).ToArray();
        }

        // ---- who may come in ----

        /// <summary>A recovery code, as a place has to know it.</summary>
        private sealed class Code
        {
            internal Code(byte[] number, byte[] pass, byte[] place, byte[] entry) { Number = number; Pass = pass; Place = place; Entry = entry; }
            internal readonly byte[] Number, Pass, Place, Entry;
        }
        /// <summary>Null if no device has told this one. Another device may have written anything, and that must not stop this one.</summary>
        private Code? CodeOf(SyncBook b, SyncId paper) => _app.Store.Get(new ItemName(OneCode, paper))?.Full.Shown("entry")?.Here is { Length: > 64 } all
            ? new Code(b.Keys.NumberOfDevice(paper), SyncBytes.Cut(all, 0, 32), SyncBytes.Cut(all, 32, 32), SyncBytes.Cut(all, 64, all.Length - 64)) : null;
        private static ItemChange Tell(DeviceKeys paper, SyncCode code, byte[] entry) => ItemChange.Write(new ItemName(OneCode, paper.Id), new PartChange("entry", PartType.Last, PartValue.Of(SyncCode.PassOf(code.Token).Concat(code.Place).Concat(entry).ToArray())));

        /// <summary>Whom the list names, and how the server knows them.</summary>
        private sealed class Belonging
        {
            internal readonly HashSet<string> Numbers = new HashSet<string>(StringComparer.Ordinal), Removed = new HashSet<string>(StringComparer.Ordinal), Unknown = new HashSet<string>(StringComparer.Ordinal);
            internal readonly List<(byte[] Number, byte[] Pass)> Devices = new List<(byte[], byte[])>(); internal readonly List<Code> Codes = new List<Code>();
        }
        private Belonging Belong(SyncBook b, Road road)
        {
            var all = new Belonging(); var leaving = Leaving(); all.Unknown.UnionWith(LastLook(road).Unknown); foreach (var r in b.List.Removed) all.Removed.Add(SyncBytes.ToHex(b.Keys.NumberOfDevice(r.Id)));
            foreach (var m in b.List.Members)
            {
                byte[] number = b.Keys.NumberOfDevice(m.Id); all.Numbers.Add(SyncBytes.ToHex(number));
                if (!m.Id.Equals(_me.Keys.Id) && !leaving.Contains(m.Id) && (_app.Store.Get(new ItemName(OnePass, m.Id))?.Full.Shown("pass")?.Here ?? (_passes.TryGetValue(m.Id, out var ready) ? ready : null)) is { Length: 32 } pass) all.Devices.Add((number, pass));
            }
            foreach (var paper in new[] { b.List.Recovery, b.List.Pending }) if (paper != null) { all.Numbers.Add(SyncBytes.ToHex(b.Keys.NumberOfDevice(paper.Id))); if (CodeOf(b, paper.Id) is { } code) all.Codes.Add(code); }
            return all;
        }

        /// <summary>When this device looked the last time, what the server said then, and whom this device didn't know.</summary>
        private (DateTime? At, long Used, long Limit, DateTime? Ends, HashSet<string> Unknown) LastLook(Road road)
        {
            byte[]? note = _app.Store.GetNote(WhoNote + (int)road.Way); var unknown = new HashSet<string>(StringComparer.Ordinal); if (note == null || note.Length < 32) return (null, 0, 0, null, unknown);
            for (int at = 32; at + 32 <= note.Length; at += 32) unknown.Add(SyncBytes.ToHex(SyncBytes.Cut(note, at, 32)));
            return (At(SyncBytes.Cut(note, 0, 8)), BitConverter.ToInt64(note, 8), BitConverter.ToInt64(note, 16), At(SyncBytes.Cut(note, 24, 8)), unknown);
        }

        /// <summary>
        /// The server lets in whoever the list names and nobody else, also if Cloudflare put an older state back there. A device
        /// that's missing there is only let in again after the server lost everything, because maybe another device has just
        /// locked it out.
        ///
        /// Whoever was removed goes at once. Anybody else that this device doesn't know may only be new, or the steps that name it
        /// were lost and are about to come back. So it has time until the next look.
        /// </summary>
        /// <param name="look">Whether it's time to look for somebody who doesn't belong.</param>
        private async Task LetIn(Road road, bool everybody, bool look, CancellationToken stop)
        {
            var all = await In(b => Belong(b, road), stop).ConfigureAwait(false);
            if (road.Place is not ISyncServer server) { foreach (var c in all.Codes) await road.Place.Paper(c.Number, c.Pass, c.Place, c.Entry, stop).ConfigureAwait(false); return; }
            var info = await server.Info(stop).ConfigureAwait(false); var unknown = new List<byte[]>(); var there = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in info.Devices)
            {
                string number = SyncBytes.ToHex(d.Number); there.Add(number);
                if (all.Numbers.Contains(number)) { if (d.Leaves != null) await server.Stay(d.Number, stop).ConfigureAwait(false); continue; }
                unknown.Add(d.Number);
                if (d.Leaves == null && (all.Removed.Contains(number) || look && all.Unknown.Contains(number))) await server.LockOut(d.Number, stop).ConfigureAwait(false);
            }
            if (everybody) foreach (var (number, pass) in all.Devices) if (!there.Contains(SyncBytes.ToHex(number))) await server.Admit(number, pass, stop).ConfigureAwait(false);
            foreach (var c in all.Codes) if (everybody || !there.Contains(SyncBytes.ToHex(c.Number))) await server.Paper(c.Number, c.Pass, c.Place, c.Entry, stop).ConfigureAwait(false);
            if (look) await In(b => { _app.Store.PutNote(WhoNote + (int)road.Way, new[] { Now().Ticks, info.Used, info.Limit, info.Ends?.Ticks ?? -1 }.SelectMany(BitConverter.GetBytes).Concat(unknown.SelectMany(u => u)).ToArray()); _wrote = true; return 0; }, stop).ConfigureAwait(false);
        }
    }
}
