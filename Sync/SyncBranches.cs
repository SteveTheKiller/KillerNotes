using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>One of several device lists that follow the same one, for the question which of them is right.</summary>
    public sealed class SyncBranch
    {
        internal SyncBranch(byte[] number, string? by, string[] added, string[] removed, bool isHere) { Number = number; By = by; Added = added; Removed = removed; IsHere = isHere; }
        /// <summary>What <see cref="SyncLoop.Choose"/> takes.</summary>
        public byte[] Number { get; }
        /// <summary>The device that made the first change on it, or null if it was a recovery code.</summary>
        public string? By { get; }
        public IReadOnlyList<string> Added { get; }
        public IReadOnlyList<string> Removed { get; }
        /// <summary>This device goes by it at the moment.</summary>
        public bool IsHere { get; }
    }

    // A folder has no order, so two devices can change the list at the same moment, and somebody who was removed can go on from
    // a list on which they still belonged. All steps that lie there are compared before one is taken, and older ones with what this
    // device has. What comes out must not depend on the order in which they arrive:
    //
    //   Only devices were added, or one side changed the recovery code: the list with the lower SHA-256 counts on every device.
    //   Whoever made the other one makes that change again.
    //   Somebody was removed on either side: nobody can tell who is right but a person. Until then nothing is taken or sent.
    //   The other side begins with a device that was removed here: it doesn't count, or a removed device could stop all others.
    public sealed partial class SyncBook
    {
        private const string StepNote = "loop:step:", WasNote = "loop:was:", RivalNote = "loop:rival:", LostNote = "loop:lost:", AgainNote = "loop:redo:", RenewNote = "loop:renew";
        /// <summary>The first list, sealed like a step. A device that joined later can't compare what was done right after it without.</summary>
        internal const string FirstNote = "loop:first";
        /// <summary>Enough for any real case. Somebody who makes more of them only makes work.</summary>
        private const int MostRivals = 50;

        private sealed class Known
        {
            internal Known(byte[] step, DateTime arrived, SyncList list, SyncId author) { Step = step; Arrived = arrived; List = list; Author = author; Hash = HashOf(list); }
            internal DateTime Arrived; internal readonly byte[] Step; internal readonly SyncList List; internal readonly SyncId Author; internal readonly string Hash;
        }
        private readonly Dictionary<string, Known> _read = new Dictionary<string, Known>(StringComparer.Ordinal);
        private static string HashOf(SyncList list) => SyncBytes.ToHex(SyncCrypto.Sha256(list.ToBytes()));
        private static string At(string note, int number) => note + number.ToString("D10", CultureInfo.InvariantCulture);

        /// <summary>The lists that don't match, or none. This device takes and sends nothing until somebody has chosen.</summary>
        internal IReadOnlyList<SyncBranch> Branches { get; private set; } = Array.Empty<SyncBranch>();
        /// <summary>Somebody was removed since the recovery code was made. In a folder, the code's file still opens what a removed device knows, so there should be a new one.</summary>
        internal bool RenewsCode => _store.GetNote(RenewNote) != null;

        /// <summary>The list has gone on behind an end of the 7 days that this device can't believe before that day. Whatever it sent until then could be read by somebody who was removed. Null if nothing is held up.</summary>
        internal DateTime? HeldUntil { get; private set; }
        /// <summary>Whether that's the list with such an end and nothing behind it, which is no reason to stop.</summary>
        internal static bool IsEarly(ISyncStore store, byte[] hash) => store.GetNote(EarlyNote) is { } early && SyncBytes.Compare(early, hash) == 0;
        private const string EarlyNote = "loop:early";

        /// <summary>Whether that list is on a side that doesn't count here. Null if nothing is known of it, and true if a person or a removal decided so.</summary>
        internal static bool? IsLost(ISyncStore store, byte[] hash) => store.GetNote(LostNote + SyncBytes.ToHex(hash)) is { Length: 1 } why ? why[0] == Refused : (bool?)null;
        private const byte Settled = 1, Refused = 2;
        /// <summary>The SHA-256 of an older list that this device had, or null if it doesn't know.</summary>
        internal static byte[]? HashOf(ISyncStore store, int number) => store.GetNote(At(WasNote, number)) is { Length: > 8 } was ? SyncCrypto.Sha256(SyncBytes.Cut(was, 8, was.Length - 8)) : null;

        /// <param name="turned">Called after each list that was taken, with the one before.</param>
        /// <param name="now">For what was kept here, if nothing lies there.</param>
        private SyncRefusal LearnAll(IReadOnlyList<SyncListStep> steps, Action<SyncList, byte[]>? turned, DateTime? now = null)
        {
            Branches = Array.Empty<SyncBranch>(); HeldUntil = null; var arrived = steps.Count > 0 ? steps[0].Arrived : now ?? DateTime.UtcNow;
            // What was found once counts also after somebody has taken it out of the folder.
            var all = steps.Concat(_store.Notes(StepNote).Concat(_store.Notes(RivalNote)).ToArray().Select(n => new SyncListStep(_store.GetNote(n)!, arrived, null))).ToArray();
            // The same steps say the same as the last time, unless one waits for its day or for an answer.
            string these = HashOf(List) + (Believes ? "+" : " ") + string.Join(" ", all.Select(IdOf).Distinct().OrderBy(i => i, StringComparer.Ordinal)); if (these == _settled) return SyncRefusal.None;
            _settled = null; bool more = true; var said = SyncRefusal.None; string first = HashOf(List); while (more) more = Turn(all, turned, out said);
            if (said == SyncRefusal.None && HashOf(List) == first) _settled = these;
            return said;
        }
        private string? _settled;
        private static string IdOf(SyncListStep s) => SyncBytes.ToHex(SyncCrypto.Sha256(s.Bytes));

        /// <summary>One list further, or to the other side.</summary>
        /// <returns>Whether there may be more.</returns>
        private bool Turn(IReadOnlyList<SyncListStep> steps, Action<SyncList, byte[]>? turned, out SyncRefusal said)
        {
            said = SyncRefusal.None; bool newer = false; var all = new List<Known>();
            foreach (var s in steps) if (Open(s, ref newer) is { } known) all.Add(known);
            var after = all.GroupBy(k => k.Hash).Select(g => g.ToArray()).ToLookup(g => SyncBytes.ToHex(g[0].List.Before)); var chain = Chain(all);
            for (int p = chain.Keys.Min(); p <= List.Number; p++)
            {
                var from = chain[p]; string parent = HashOf(from); var mine = p < List.Number ? chain[p + 1] : null; string? own = mine == null ? null : HashOf(mine);
                // Every one that is right as the next step after that list, whoever has the key it brings.
                var there = after[parent].Where(g => g[0].Hash != own).Select(g => g.FirstOrDefault(k => IsNext(from, k))).Where(k => k != null).Select(k => k!).ToList();
                // Also what came after it since the last time, or that would look like a list that isn't here yet.
                foreach (var k in there.Where(k => IsRefused(k.Hash) || mine != null && List.HasRemoved(k.Author)).ToArray()) { Lose(k, Refused); there.Remove(k); }
                if (there.Count == 0) continue;
                bool stays = mine != null && !IsRefused(own!); var branches = there.Select(k => (k.Hash, All: Behind(k))).ToList();
                var ownOnes = Enumerable.Range(p + 1, List.Number - p).Select(n => chain[n]).ToArray();
                if (stays) branches.Add((own!, ownOnes.Select(l => all.FirstOrDefault(k => k.Hash == HashOf(l)) ?? new Known(Array.Empty<byte>(), default, l, l.Author ?? default)).ToArray()));

                if (branches.Count > 1 && Asks(from, branches.Select(b => b.All)))
                {
                    foreach (var k in branches.SelectMany(b => b.All).Where(k => k.Step.Length > 0)) if (_store.GetNote(RivalNote + k.Hash) == null && _store.Notes(RivalNote).Count() < MostRivals) _store.PutNote(RivalNote + k.Hash, k.Step);
                    Branches = branches.OrderBy(b => b.Hash, StringComparer.Ordinal).Select(b => Tell(from, b.Hash, b.All, b.Hash == own)).ToArray();
                    said = SyncRefusal.Fork; return false;
                }
                string counts = branches.Select(b => b.Hash).OrderBy(h => h, StringComparer.Ordinal).First();
                foreach (var k in there.Where(k => k.Hash != counts)) Lose(k, Settled);
                if (counts == own) continue;
                var next = there.First(k => k.Hash == counts);
                // For somebody who isn't on that side, its key can't be read, and then this one stays where it is.
                if ((said = from.Open(next.Step, Keys, _me, next.Arrived, out _, out _, Believes)) != SyncRefusal.None) return false;
                if (mine != null) GoBack(from, ownOnes, all, stays);
                var before = List; if ((said = Learn(next.Step, next.Arrived)) != SyncRefusal.None) return false;
                Follows(before, next.Step); turned?.Invoke(before, next.Step); return true;
            }
            // The end of a new recovery code's 7 days, which this device can't believe yet. Alone it changes no key, so everything goes on.
            var early = after[HashOf(List)].Select(g => g.FirstOrDefault(k => List.Open(k.Step, Keys, _me, k.Arrived, out _, out _, Believes) == SyncRefusal.TooEarly)).FirstOrDefault(k => k != null);
            Note(EarlyNote, early == null ? null : SyncBytes.FromHex(early.Hash)); if (early != null && after[early.Hash].Any(g => g.Any(k => IsNext(early.List, k)))) HeldUntil = List.RecoveryChanges;
            if (newer) said = SyncRefusal.Newer; else if (early != null) said = SyncRefusal.TooEarly;
            return false;

            Known[] Behind(Known k) { var found = new List<Known> { k }; for (int i = 0; i < found.Count && found.Count <= MostRivals; i++) found.AddRange(after[found[i].Hash].Select(g => g.FirstOrDefault(n => IsNext(found[i].List, n))).Where(n => n != null).Select(n => n!)); return found.ToArray(); }
            void Lose(Known k, byte why)
            {
                foreach (var l in Behind(k))
                {
                    // This device's own change, which it may never have gone by. It's made again on the list that counts.
                    if (why == Settled && l.Author.Equals(_me.Id) && _store.GetNote(LostNote + l.Hash) == null && (chain.Values.Concat(all.Select(o => o.List)).FirstOrDefault(o => HashOf(o) == SyncBytes.ToHex(l.List.Before)) is { } before)) Remember(before, l.List);
                    if (why == Refused || !IsRefused(l.Hash)) Note(LostNote + l.Hash, new[] { why });
                }
            }
        }

        private bool IsRefused(string hash) => _store.GetNote(LostNote + hash) is { Length: 1 } why && why[0] == Refused;
        private bool IsNext(SyncList from, Known k) => from.Open(k.Step, Keys, _me, k.Arrived, out _, out _, Believes, anybody: true) == SyncRefusal.None;

        private Known? Open(SyncListStep s, ref bool newer)
        {
            string id = IdOf(s);
            if (!_read.TryGetValue(id, out var read))
            {
                var said = Keys.OpenList(s.Bytes, _ => null, out var list, out var author); newer |= said == SyncRefusal.Newer;
                if (list == null) return null;
                _read[id] = read = new Known(s.Bytes, s.Arrived, list, author);
            }
            read.Arrived = s.Arrived; return read;
        }

        /// <summary>This device's lists by their numbers, as far down as they're known without a gap.</summary>
        private Dictionary<int, SyncList> Chain(IReadOnlyList<Known> all)
        {
            var chain = new Dictionary<int, SyncList> { [List.Number] = List };
            for (int n = List.Number - 1; n > 0; n--)
            {
                string want = SyncBytes.ToHex(chain[n + 1].Before); SyncList? list = null;
                if (_store.GetNote(At(WasNote, n)) is { Length: > 8 } was) { long since = BitConverter.ToInt64(was, 0); list = SyncList.Read(SyncBytes.Cut(was, 8, was.Length - 8)); if (since > 0) list = list.At(new DateTime(since, DateTimeKind.Utc)); }
                if (list == null || HashOf(list) != want) list = all.FirstOrDefault(k => k.Hash == want)?.List;
                if (list == null) break;
                chain[n] = list;
            }
            return chain;
        }

        /// <summary>Whether only a person can say which one is right.</summary>
        private static bool Asks(SyncList from, IEnumerable<Known[]> branches)
        {
            int codes = 0;
            foreach (var b in branches)
            {
                if (b.Any(k => k.List.Removed.Count > from.Removed.Count)) return true;
                // The recovery code signs too, and nobody but the person who has it can do that again. Unknown is one that this device has taken already.
                if (b.Any(k => k.Step.Length > 0 && from.Find(k.Author) == null && b.All(o => o.List.Find(k.Author) == null))) return true;
                if (b.Any(k => !k.List.Recovery.Id.Equals(from.Recovery.Id) || k.List.Pending?.Id.Equals(from.Pending?.Id ?? default) != (from.Pending == null ? (bool?)null : true))) codes++;
            }
            return codes > 1;
        }

        private static SyncBranch Tell(SyncList from, string hash, Known[] all, bool isHere)
        {
            var last = all.OrderByDescending(k => k.List.Number).First().List;
            return new SyncBranch(SyncBytes.FromHex(hash)!, from.NameOf(all[0].Author), last.Members.Where(m => from.Find(m.Id) == null).Select(m => m.Name).ToArray(), last.Removed.Where(r => !from.HasRemoved(r.Id)).Select(r => r.Name).ToArray(), isHere);
        }

        /// <summary>To the list where the two sides part. What this device did on its own side is written down, and made again on the other one.</summary>
        /// <param name="again">Not if somebody has chosen the other side, because then it isn't wanted.</param>
        private void GoBack(SyncList to, SyncList[] own, IReadOnlyList<Known> all, bool again)
        {
            var before = to; bool keyed = List.Key != to.Key;
            foreach (var l in own)
            {
                string hash = HashOf(l); bool first = _store.GetNote(LostNote + hash) == null; Note(LostNote + hash, new[] { IsRefused(hash) || !again ? Refused : Settled });
                if (again && first && all.Any(k => k.Hash == hash && k.Author.Equals(_me.Id))) Remember(before, l);
                before = l;
            }
            foreach (string n in new[] { StepNote, WasNote }) foreach (string note in _store.Notes(n).Where(x => string.CompareOrdinal(x, At(n, to.Number)) > 0).ToArray()) _store.PutNote(note, null);
            if (_store.GetNote(At(WasNote, to.Number)) != null) _store.PutNote(At(WasNote, to.Number), null);
            List = to; Keys = Keys.UpTo(to.Key); Keep(to); ReadAgain(_ => true);
            // The others have never had the key that this was sent with.
            if (keyed) for (int way = 1; way <= (int)Keeping; way <<= 1) Lost((SyncWay)way);
        }

        private void Remember(SyncList from, SyncList to)
        {
            void Add(Action<MemoryStream> what) { var note = new MemoryStream(); what(note); _store.PutNote(At(AgainNote, _store.Notes(AgainNote).Select(n => int.Parse(n.Substring(AgainNote.Length), CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max() + 1), note.ToArray()); }
            foreach (var m in to.Members.Where(m => from.Find(m.Id) == null)) Add(n => { n.WriteByte(1); n.Raw(m.Keys.ToBytes()); n.Text(m.Name); });
            if (to.Pending != null && from.Pending?.Id.Equals(to.Pending.Id) != true) Add(n => { n.WriteByte(2); n.Raw(to.Pending.ToBytes()); });
            if (to.Pending == null && from.Pending != null) Add(n => { n.WriteByte(to.Recovery.Id.Equals(from.Pending.Id) ? (byte)4 : (byte)3); n.Raw(from.Pending.ToBytes()); });
        }

        /// <summary>The next change that has to be made once more, or null if none is left. It's gone from the notes once the list has it.</summary>
        internal byte[]? MakeAgain()
        {
            foreach (string note in _store.Notes(AgainNote).OrderBy(n => n, StringComparer.Ordinal).ToArray())
            {
                try
                {
                    var from = new SyncReader(_store.GetNote(note)!); byte what = from.One(); var keys = DevicePublic.Read(from.Raw(128)); bool waits = List.Pending?.Id.Equals(keys.Id) == true;
                    if (what == 1 && !List.Knows(keys.Id)) return Add(keys, from.Text());
                    if (what == 2 && !waits && List.Pending == null && !List.Knows(keys.Id)) return AskRecovery(keys);
                    if (what == 3 && waits) return StopRecovery();
                    if (what == 4 && waits) return EndRecoveryWait();
                }
                catch (SyncFormatException) { }
                _store.PutNote(note, null);
            }
            return null;
        }

        /// <summary>Somebody has said which one is right. All others that were shown don't count anymore, and the next look at the steps goes on from there.</summary>
        internal bool Choose(byte[] number) => Choose(number, Branches);
        internal bool Choose(byte[] number, IReadOnlyList<SyncBranch> shown)
        {
            string right = SyncBytes.ToHex(number); if (shown.All(b => SyncBytes.ToHex(b.Number) != right)) return false;
            foreach (var b in shown) if (SyncBytes.ToHex(b.Number) is var hash && hash != right) Note(LostNote + hash, new[] { Refused });
            foreach (var n in _store.Notes(RivalNote).ToArray()) if (IsRefused(n.Substring(RivalNote.Length))) _store.PutNote(n, null);
            Branches = Array.Empty<SyncBranch>(); _settled = null; return true;
        }

        /// <summary>After a list was taken in a folder.</summary>
        private void Follows(SyncList before, byte[] step)
        {
            Note(LostNote + HashOf(List), null); byte[] was = before.ToBytes(); _store.PutNote(At(WasNote, before.Number), BitConverter.GetBytes(before.Since?.Ticks ?? 0).Concat(was).ToArray()); _store.PutNote(At(StepNote, List.Number), step);
            if (!before.Recovery.Id.Equals(List.Recovery.Id)) Note(RenewNote, null); else if (List.Removed.Count > before.Removed.Count) Note(RenewNote, new byte[] { 1 });
        }

        /// <summary>For a device that has stopped by itself, see <see cref="HearsItsRemoval"/>. It looks at the same steps in the same way, and nothing of it is kept.</summary>
        private bool HearsInAnyOrder(IReadOnlyList<SyncListStep> steps)
        {
            var other = new SyncBook(new Aside(_store), _me, List, Keys); if (other.LearnAll(steps, null) == SyncRefusal.Fork || !other.Removed) return false;
            Note(Out, other._store.GetNote(Out)); List = other.List; Keys = other.Keys; return true;
        }

        /// <summary>The notes of another store, and no items. What's written stays here.</summary>
        private sealed class Aside : ISyncStore
        {
            private readonly ISyncStore _under; private readonly Dictionary<string, byte[]?> _notes = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
            internal Aside(ISyncStore under) { _under = under; Count = under.Count; }
            public long Count { get; set; }
            public SyncEntry? Get(ItemName name) => null;
            public void Put(SyncEntry entry) { }
            public IEnumerable<SyncEntry> All() => Array.Empty<SyncEntry>();
            public IEnumerable<ItemName> Waiting() => Array.Empty<ItemName>();
            public IEnumerable<ItemName> Lacking(SyncWay way) => Array.Empty<ItemName>();
            public byte[]? GetNote(string name) => _notes.TryGetValue(name, out var note) ? note : _under.GetNote(name);
            public void PutNote(string name, byte[]? value) => _notes[name] = value;
            public IEnumerable<string> Notes(string start) => _under.Notes(start).Where(n => !_notes.ContainsKey(n)).Concat(_notes.Where(n => n.Value != null && n.Key.StartsWith(start, StringComparison.Ordinal)).Select(n => n.Key)).ToArray();
        }
    }
}
