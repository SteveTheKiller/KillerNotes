using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>The ways that keep a copy, and the local network, which doesn't.</summary>
    [Flags]
    public enum SyncWay { Server = 1, Folder = 2, Drive = 4, Local = 8 }

    /// <summary>What a device remembers of one item.</summary>
    public sealed class SyncEntry
    {
        public SyncEntry(SyncItem? state, SyncItem? held, SyncWay missing)
        {
            State = state; Held = held; Missing = missing;
            Full = state == null ? held ?? throw new ArgumentException("An entry has a state.") : held == null ? state : SyncItem.Merge(state, held);
        }
        /// <summary>What the app shows, or null if nothing may be shown yet.</summary>
        public SyncItem? State { get; }
        /// <summary>What has arrived and isn't shown yet: the app hasn't looked, says that it has to wait, or the rest of its step isn't there.</summary>
        public SyncItem? Held { get; }
        /// <summary>The ways that don't have all of this yet.</summary>
        public SyncWay Missing { get; }
        /// <summary>Both together, which is what the others get.</summary>
        public SyncItem Full { get; }
        public ItemName Name => Full.Name;
    }

    /// <summary>Where the app keeps the entries: in the calendar or notepad itself, in the same transaction as the item's own row.</summary>
    public interface ISyncStore
    {
        /// <summary>The highest count this device has seen.</summary>
        long Count { get; set; }
        SyncEntry? Get(ItemName name);
        void Put(SyncEntry entry);
        IEnumerable<SyncEntry> All();
        /// <summary>The entries that have something Held.</summary>
        IEnumerable<ItemName> Waiting();
        /// <summary>The entries whose Missing has that way in it.</summary>
        IEnumerable<ItemName> Lacking(SyncWay way);

        /// <summary>
        /// Small things the book has to know after a restart, such as what it couldn't read, by a name of up to 120 plain
        /// letters. Null takes one away. A phone ends the app between two checks, so none of this may live in memory only.
        /// </summary>
        byte[]? GetNote(string name);
        void PutNote(string name, byte[]? value);
        /// <summary>The names that start with this.</summary>
        IEnumerable<string> Notes(string start);
    }

    /// <summary>One item of a step, as the app reports it.</summary>
    public sealed class ItemChange
    {
        private ItemChange(ItemName name, PartChange[] parts, SyncItem? based) { Name = name; Parts = parts; Based = based; }
        internal ItemName Name { get; }
        internal PartChange[] Parts { get; }
        internal SyncItem? Based { get; }
        public static ItemChange Write(ItemName name, params PartChange[] parts) => new ItemChange(name, parts, null);
        /// <summary>For an editor that was open for a while: the state it was opened with. If somebody changed the same text since, both are kept.</summary>
        public static ItemChange Write(ItemName name, SyncItem based, params PartChange[] parts) => new ItemChange(name, parts, based);
        public static ItemChange Delete(ItemName name) => new ItemChange(name, Array.Empty<PartChange>(), null);
    }

    /// <summary>Items that a removed device sent too late.</summary>
    public sealed class SyncLeftOut
    {
        internal SyncLeftOut(string device, int items) { Device = device; Items = items; }
        public string Device { get; }
        public int Items { get; }
    }

    /// <summary>Sync can't go on here before this device joins again like a new one. Nothing of the transaction stays.</summary>
    internal sealed class SyncStopException : Exception
    {
        internal SyncStopException(SyncStop why) : base("Sync has stopped on this device: " + why + ".") => Why = why;
        internal SyncStop Why { get; }
    }

    /// <summary>
    /// One device's side of a synced calendar or notepad: what it has, what each way still misses, and who belongs. It knows no
    /// server, folder or network. Those bring what arrived and take away what is missing.
    ///
    /// What the app shows changes only in <see cref="Change"/> and <see cref="Show(Func{SyncItem, bool})"/>. So an app can first
    /// <see cref="Receive(SyncWay, byte[], byte[])"/> everything, then compare its rows with the states to find what somebody changed, also with an older version, report
    /// that, and only then take what arrived. Each call belongs in one transaction with what the app writes because of it.
    /// </summary>
    public sealed partial class SyncBook
    {
        private const SyncWay Keeping = SyncWay.Server | SyncWay.Folder | SyncWay.Drive;
        /// <summary>Where each device has files of its own and never writes another one's.</summary>
        private const SyncWay Own = SyncWay.Folder | SyncWay.Drive;
        private const string Unread = "unread:", Left = "left:", Since = "since", Using = "ways", MarkOf = "mark:", Again = "again:", Out = "out", Far = "far:";
        /// <summary>Before the hex of a SHA-256: the note that is there as long as <see cref="Keeps"/> says so. KillerNotes looks for it in the notepad itself.</summary>
        internal const string Owed = "file:";
        /// <summary>Goes up with any format in this folder, so that an updated app reads again what the one before it couldn't.</summary>
        internal const byte Reads = 1;
        /// <summary>The count for what a device already had when it joined, if the others have it too. Every change that somebody makes has a higher one.</summary>
        internal const long Joined = 1;
        /// <summary>
        /// Counts go up by one with each change, so nobody is ever this far ahead of anybody. One that is comes from a fault or from
        /// somebody who wants to do harm. If it were taken, every device's next count would be above it, until there are none left.
        /// </summary>
        internal const long Ahead = 1L << 32;
        /// <summary>Whether so little is left above this count that another device's next one could be the last.</summary>
        internal static bool IsUsedUp(long count) => count > SyncItem.MostCount - Ahead;
        /// <summary>The count never goes down, and never so far up that nobody could read it again.</summary>
        private long Rise(long to) => IsUsedUp(to) ? throw new SyncStopException(SyncStop.UsedUp) : to > _store.Count ? _store.Count = to : _store.Count;
        private readonly ISyncStore _store;
        private readonly DeviceKeys _me;

        /// <param name="list">As the app has saved it after the last <see cref="Learn(SyncWay, IReadOnlyList{SyncListStep}, bool)"/>, together with the keys.</param>
        public SyncBook(ISyncStore store, DeviceKeys me, SyncList list, SyncKeys keys)
        {
            _store = store; _me = me; Keys = keys;
            List = list.Since == null && store.GetNote(Since) is { Length: 8 } since ? list.At(new DateTime(BitConverter.ToInt64(since, 0), DateTimeKind.Utc)) : list;
            if (list.Since != null) Keep(list);
            ReadAgain(n => store.GetNote(n)![0] != Reads);
        }
        /// <summary>A way is read from its start again, because something there couldn't be taken and now maybe can.</summary>
        private void ReadAgain(Func<string, bool> which)
        {
            foreach (string n in _store.Notes(Again).Where(which).ToArray()) { _store.PutNote(MarkOf + n.Substring(Again.Length), null); _store.PutNote(n, null); }
        }
        private void Keep(SyncList list) => Note(Since, list.Since is { } since ? BitConverter.GetBytes(since.Ticks) : null);
        /// <summary>Only if it's something else, or a look at a way where nothing is new would write into the calendar or notepad every time.</summary>
        private void Note(string name, byte[]? value)
        {
            byte[]? had = _store.GetNote(name);
            if (had == null || value == null ? had != value : SyncBytes.Compare(had, value) != 0) _store.PutNote(name, value);
        }

        /// <summary>The app saves this and the keys after every <see cref="Learn(SyncWay, IReadOnlyList{SyncListStep}, bool)"/> that took a list.</summary>
        public SyncList List { get; private set; }
        public SyncKeys Keys { get; private set; }
        /// <summary>This device was taken off the list. It sends nothing anymore.</summary>
        public bool Removed => List.HasRemoved(_me.Id);
        /// <summary>Which device did that, or null if it wasn't one, and when the step arrived. Null for one that wasn't removed.</summary>
        internal (string? By, DateTime On)? RemovedBy
        {
            get
            {
                if (!Removed || _store.GetNote(Out) is not { Length: SyncId.Size + 8 } note) return null;
                return (List.NameOf(SyncId.From(SyncBytes.Cut(note, 0, SyncId.Size))), new DateTime(BitConverter.ToInt64(note, SyncId.Size), DateTimeKind.Utc));
            }
        }
        /// <summary>For the status page: what removed devices sent that nobody takes anymore, and that this device doesn't have.</summary>
        public IReadOnlyList<SyncLeftOut> LeftOut => _store.Notes(Left).GroupBy(n => n.Substring(n.Length - 32)).OrderBy(n => n.Key, StringComparer.Ordinal)
            .Select(n => new SyncLeftOut(List.Removed.Where(r => r.Id.ToString() == n.Key).Select(r => r.Name).FirstOrDefault() ?? "", n.Count())).ToArray();
        /// <summary>The devices on the list that sent something with a count that can't be real. It may be that they only handed it on.</summary>
        internal IReadOnlyList<string> Wrong => List.Members.Where(m => _store.GetNote(Far + m.Id) != null).Select(m => m.Name).ToArray();
        /// <summary>Somebody has read it.</summary>
        public void ForgetLeftOut() { foreach (string n in _store.Notes(Left).Concat(_store.Notes(Far)).ToArray()) _store.PutNote(n, null); }

        // ---- the ways ----

        /// <summary>The ways that are turned on.</summary>
        public SyncWay Ways => WaysOf(_store);
        internal static SyncWay WaysOf(ISyncStore store) => store.GetNote(Using) is { Length: 1 } on ? (SyncWay)on[0] : 0;
        /// <summary>Turns ways on and off. One that's turned on gets everything.</summary>
        public void Use(SyncWay ways)
        {
            var more = ways & ~Ways & Keeping;
            _store.PutNote(Using, new[] { (byte)ways });
            foreach (string n in _store.Notes(Owed).ToArray()) Owe(n, ways);   // without what a way that's turned off was still to get
            for (int way = 1; way <= (int)Keeping; way <<= 1) if ((more & (SyncWay)way) != 0) Lost((SyncWay)way);
        }

        /// <summary>A way has nothing of this device anymore: everything is sent once more, unless it's found there.</summary>
        public void Lost(SyncWay way)
        {
            SetMark(way, null);
            foreach (var e in _store.All().ToArray()) { Owe(e.Full, way); if ((e.Missing | way & Keeping) != e.Missing) _store.Put(new SyncEntry(e.State, e.Held, e.Missing | way & Keeping)); }
        }

        /// <summary>How far a way was read, for items or for the steps of the list. Null means from the start.</summary>
        public byte[]? Mark(SyncWay way, bool steps = false) => _store.GetNote(MarkOf + (int)way + (steps ? "s" : ""));
        internal static byte[]? MarkOfServer(ISyncStore store) => store.GetNote(MarkOf + (int)SyncWay.Server);
        public void SetMark(SyncWay way, byte[]? mark, bool steps = false) => Note(MarkOf + (int)way + (steps ? "s" : ""), mark);

        /// <summary>Something lies there that this device can't read yet, because it lacks a key, a device or a newer app. The way is read again once that changes.</summary>
        public bool CantRead(SyncWay way) => _store.GetNote(Again + (int)way) != null;
        /// <summary>The same, and only an update of the app helps.</summary>
        public bool NeedsUpdate(SyncWay way) => _store.GetNote(Again + (int)way) is { Length: 2 } why && why[1] == 1;

        // ---- this device changes something ----

        /// <summary>One step. Its items arrive on the others together or not at all.</summary>
        /// <param name="here">Whether a file's bytes are here. Without it, all of them are.</param>
        /// <returns>All that the app has to write, with copies if an editor had been overtaken.</returns>
        public IReadOnlyList<SyncItem> Change(IEnumerable<ItemChange> step, Func<SyncFile, bool>? here = null)
        {
            var all = step.ToArray(); var before = new List<SyncItem>(); var made = new List<SyncItem>(); var changes = all.Where(c => !Joins(c, made)).Select(c => AfterABackup(c, before, here)).Where(c => c != null).Select(c => c!).ToArray(); var names = changes.Select(c => c.Name).ToArray();
            if (changes.Length == 0) return before.Concat(made).ToArray();
            foreach (var c in changes) if (_store.Get(c.Name)?.State is { InConflict: true } open) before.AddRange(End(open));
            var overtaken = changes.Select(c => Overtaken(c, _store.Get(c.Name)?.State)).Where(o => o != null).Select(o => o!).ToArray();
            names = names.Concat(overtaken.Select(o => o.Name)).ToArray();
            long count = Rise(Math.Max(_store.Count, Joined) + 1); var together = names.Length > 1 ? names : null;
            foreach (var c in changes.Concat(overtaken))
            {
                var state = _store.Get(c.Name)?.State ?? SyncItem.New(c.Name.Kind, c.Name.Id);
                made.Add(Mine(c.Parts.Length > 0 ? state.Write(_me.Id, count, c.Parts, together) : state.Delete(_me.Id, count, together)));
            }
            return before.Concat(made).GroupBy(i => i.Name).Select(i => i.Last()).ToArray();
        }

        /// <summary>
        /// The app has something that the others have too, and this device never had a state for it. So it's joining with things of
        /// its own, and nobody knows which one is newer. What says the same is taken over as it is, and nothing is sent for it. The
        /// rest gets the lowest count there is, however much this device has, or its old names and colors would undo everything
        /// that was changed since. A text that differs is kept beside the other one. What an older copy doesn't mention isn't the
        /// same: taken over like that, it would look as if somebody here had removed it, and it would be gone everywhere.
        /// </summary>
        private bool Joins(ItemChange c, List<SyncItem> made)
        {
            if (c.Parts.Length == 0 || _store.Get(c.Name) is not { State: null, Held: { } held } e || held.Seen.ContainsKey(_me.Id) || held.Gone.ContainsKey(_me.Id)) return false;
            if (!held.InConflict && c.Parts.All(p => held.Shown(p.Name)?.SameAs(p.Value) ?? p.Value.IsNone) && held.Parts.All(p => held.Shown(p)!.IsNone || c.Parts.Any(mine => mine.Name == p)))
            {
                Rise(held.HighestCount); _store.Put(new SyncEntry(held, null, e.Missing));
                return true;
            }
            // Not as one step with others: whoever has it already must not wait for the rest because of this.
            made.Add(Mine(SyncItem.New(c.Name.Kind, c.Name.Id).Write(_me.Id, Joined, c.Parts)));
            return true;
        }

        /// <summary>
        /// A backup was put back, and what this device had changed after it has arrived again from the others. A new change here
        /// says that it knows everything this device ever did, so it would replace all of that, also a text it has never seen.
        /// So the state takes that first, and the change counts as made on the older one. A deletion doesn't happen, because
        /// it's about something older than what's there. If a long text in it isn't here yet, the app couldn't show it. Then it
        /// goes on waiting, the app gets back what the backup says, and the change becomes a copy.
        /// </summary>
        private ItemChange? AfterABackup(ItemChange c, List<SyncItem> before, Func<SyncFile, bool>? here)
        {
            if (_store.Get(c.Name) is not { Held: { } held } e || !new[] { held.Seen, held.Gone }.Any(s => s.TryGetValue(_me.Id, out long own) && e.State?.Contains(new SyncMark(_me.Id, own)) != true)) return c;
            if (here != null && e.Full.Parts.SelectMany(e.Full.Values).Any(v => v.AsFile is { } text && !here(text)))
            {
                var was = e.State ?? SyncItem.New(c.Name.Kind, c.Name.Id); before.Add(was); if (c.Parts.Length == 0) return null;
                return CopyOf(was, _me.Id, c.Parts);
            }
            Rise(e.Full.HighestCount); _store.Put(new SyncEntry(e.Full, null, e.Missing));
            before.AddRange(e.Full.InConflict ? End(e.Full) : new[] { e.Full });
            return c.Parts.Length > 0 ? ItemChange.Write(c.Name, c.Based ?? e.State ?? SyncItem.New(c.Name.Kind, c.Name.Id), c.Parts) : null;
        }

        /// <summary>The copy that keeps a text which arrived while somebody was typing over the one before it.</summary>
        private static ItemChange? Overtaken(ItemChange change, SyncItem? now)
        {
            if (change.Based == null || now == null || now.Deleted) return null;
            var lost = change.Parts.Where(p => p.Type == PartType.Keep && now.Shown(p.Name) is { } n && !n.SameAs(p.Value) && !(change.Based.Shown(p.Name)?.SameAs(n) ?? false)).ToArray();
            if (lost.Length == 0) return null;
            return CopyOf(now, now.Shown(lost[0].Name)!.Mark.Device, Array.Empty<PartChange>());
        }
        /// <param name="by">Who wrote what the copy keeps.</param>
        private static ItemChange CopyOf(SyncItem item, SyncId by, PartChange[] with)
        {
            var parts = item.Parts.Where(p => p != SyncItem.CopyPart && !with.Any(c => c.Name == p)).Select(p => new PartChange(p, item.TypeOf(p)!.Value, item.Shown(p)!))
                .Concat(with.Where(c => c.Name != SyncItem.CopyPart)).Concat(new[] { new PartChange(SyncItem.CopyPart, PartType.Last, PartValue.Of(by.ToBytes())) });
            return ItemChange.Write(new ItemName(item.Kind, SyncId.From(SyncCrypto.Random(SyncId.Size))), parts.ToArray());
        }

        private SyncItem Mine(SyncItem state) { _store.Put(new SyncEntry(state, _store.Get(state.Name)?.Held, Keeping)); return state; }
        private IReadOnlyList<SyncItem> End(SyncItem open) => open.Split(_me.Id, Rise(_store.Count + 1), n => _store.Get(n) != null).Select(Mine).ToArray();

        // ---- something arrives ----

        /// <summary>Keeps what arrived. Nothing of it is shown before <see cref="Show(Func{SyncItem, bool})"/>, so many can come in one after the other.</summary>
        public SyncRefusal Receive(SyncWay way, byte[] number, byte[] sealedItem) => Receive(way, number, sealedItem, out _);
        /// <param name="author">Who sent it, if it was taken.</param>
        /// <param name="look">Gets it before anything here changes, with what this device has of it.</param>
        internal SyncRefusal Receive(SyncWay way, byte[] number, byte[] sealedItem, out SyncId author, Action<SyncItem, SyncEntry?>? look = null)
        {
            string hex = SyncBytes.ToHex(number);
            var refusal = Keys.Open(number, sealedItem, List.Find, out var item, out author);
            // The next step of the list can bring the key or the device, and an update the format. Until then this may be newer
            // than what this device has, so it must not put its own in that place. And the way's mark goes past it now, so the
            // way is read once more after that.
            bool left = refusal == SyncRefusal.UnknownDevice && List.HasRemoved(author), unread = refusal == SyncRefusal.NoKey || refusal == SyncRefusal.Newer || refusal == SyncRefusal.UnknownDevice && !left;
            if (unread && (way & Keeping) != 0) Note(Again + (int)way, new[] { Reads, (byte)(refusal == SyncRefusal.Newer || NeedsUpdate(way) ? 1 : 0) });
            if (way == SyncWay.Server && unread != (_store.GetNote(Unread + hex) != null)) _store.PutNote(Unread + hex, unread ? new byte[] { 1 } : null);
            if (left)
            {
                Leave(author, number, item!);
                // Nobody takes it from there, so this device's own has to go back in that place.
                if (way == SyncWay.Server && _store.Get(item!.Name) is { } mine && (mine.Missing & way) == 0) _store.Put(new SyncEntry(mine.State, mine.Held, mine.Missing | way));
            }
            if (refusal != SyncRefusal.None) return refusal;
            if (item!.HighestCount > _store.Count + Ahead)
            {
                // Nothing of it counts, also not what it says about this device. What this device has goes to the ways once more when
                // the other one is off the list. Until then it stays, or the two would write over each other forever.
                if (author.Equals(_me.Id)) throw new SyncStopException(SyncStop.UsedUp);
                Note(Far + author, new byte[] { 1 }); return SyncRefusal.TooFar;
            }

            var had = _store.Get(item.Name); look?.Invoke(item, had);
            Owe(item, Ways);
            // In the order in which the entry puts them together. A deletion drops the values it knew, so in another order the text
            // that's still shown here could be missing in this, and nobody would hear that this device has it.
            var held = had?.Held == null ? item : SyncItem.Merge(had.Held, item); var full = had?.State == null ? held : SyncItem.Merge(had.State, held);
            bool news = had == null || !Same(full, had.Full), allThere = Same(full, item);
            // Only this device's own marks count here already. The others do in Show. What the app finds in its rows before that
            // was changed by somebody who didn't know of this yet, so it must not come out as newer.
            foreach (var seen in new[] { item.Seen, item.Gone }) if (seen.TryGetValue(_me.Id, out long own) && own > _store.Count) _store.Count = own;
            if (!news)
            {
                // Something older on the server has to be replaced. In another device's file it stays, and this device's own
                // file has the newer one or is about to get it.
                var still = allThere ? had!.Missing & ~way : had!.Missing | way & Keeping & ~Own;
                if (still != had.Missing) _store.Put(new SyncEntry(had.State, had.Held, still));
                return refusal;
            }
            _store.Put(new SyncEntry(had?.State, held, allThere ? Keeping & ~way : Keeping));
            foreach (string n in _store.Notes(Left + hex).ToArray()) if (Covers(full, _store.GetNote(n)!)) _store.PutNote(n, null);
            return refusal;
        }

        /// <summary>
        /// Takes what has arrived. An item whose step isn't complete stays where it is, and so does one that the app says has to
        /// wait, together with the others of its step.
        /// </summary>
        /// <param name="ready">Gets an item as it would become, and the copy too if two texts are in conflict, because the other
        /// one's text can be missing here. False for one that's open with unsaved typing, for example, or whose long text isn't
        /// here yet. It's asked again the next time.</param>
        /// <returns>The items that the app now has to write or delete, with a copy for each text that would have been lost.</returns>
        public IReadOnlyList<SyncItem> Show(Func<SyncItem, bool>? ready = null) => Show(ready, new Showing(), _ => false);

        /// <summary>One look at everything that waits, which may take several transactions. Nothing may be received meanwhile.</summary>
        internal sealed class Showing
        {
            /// <summary>What nobody has looked at yet, or null before the first one.</summary>
            internal Queue<ItemName>? Left; internal readonly HashSet<ItemName> Looked = new HashSet<ItemName>();
            internal bool Done => Left is { Count: 0 };
        }
        /// <param name="enough">Asked with how many there are by now, before the next one. Whatever was changed together always comes together, so it can be a lot more.</param>
        internal IReadOnlyList<SyncItem> Show(Func<SyncItem, bool>? ready, Showing by, Func<int, bool> enough)
        {
            if (by.Left == null)
            {
                var waiting = _store.Waiting().ToArray().Select(n => _store.Get(n)).Where(e => e?.Held != null).Select(e => e!).ToArray();
                // Whatever is changed here from now on comes after all of it, also after what stays hidden.
                Rise(waiting.Select(e => e.Full.HighestCount).DefaultIfEmpty(0).Max());
                by.Left = new Queue<ItemName>(waiting.Select(e => e.Name));
            }
            // Nothing is written before the app has said yes to all of these, because it looks at the states for that.
            var all = new Dictionary<ItemName, SyncEntry>(); var show = new List<SyncItem>();
            while (by.Left.Count > 0 && !enough(all.Count))
            {
                var name = by.Left.Dequeue(); if (by.Looked.Contains(name)) continue;
                // Everything that it could be waiting for, and what that could be waiting for. Nothing else matters for these.
                var can = new Dictionary<ItemName, SyncEntry>(); var next = new Stack<ItemName>(); next.Push(name);
                while (next.Count > 0)
                {
                    var n = next.Pop(); if (can.ContainsKey(n) || all.ContainsKey(n) || _store.Get(n) is not { Held: { } } e) continue;
                    can[n] = e; by.Looked.Add(n); foreach (var s in e.Full.Together) foreach (var i in s.Items) if (!can.ContainsKey(i)) next.Push(i);
                }
                if (ready != null) foreach (var e in can.Values.Where(e => !Becomes(e.Full).All(ready)).ToArray()) can.Remove(e.Name);
                while (can.Values.Where(e => !e.Full.Together.All(s => s.Items.All(i => i.Equals(e.Name) || Beside(can, i, s.Mark)))).ToArray() is { Length: > 0 } early)
                    foreach (var e in early) can.Remove(e.Name);
                foreach (var e in can) all.Add(e.Key, e.Value);
            }
            foreach (var e in all.Values) _store.Put(new SyncEntry(e.Full, null, e.Missing));
            foreach (var e in all.Values) show.AddRange(e.Full.InConflict ? End(e.Full) : new[] { e.Full });
            return show;

            bool Beside(Dictionary<ItemName, SyncEntry> can, ItemName name, SyncMark step)
            {
                if ((can.TryGetValue(name, out var too) || all.TryGetValue(name, out too)) && too.Full.Contains(step)) return true;
                var other = _store.Get(name);
                if (other?.State?.Contains(step) == true) return true;
                // A removed device's step doesn't wait for something that never came, because it would be left out if it did.
                return List.HasRemoved(step.Device) && other?.Full.Contains(step) != true;
            }
        }

        /// <summary>What <see cref="Show(Func{SyncItem, bool})"/> would give the app for this, without keeping any of it.</summary>
        private IReadOnlyList<SyncItem> Becomes(SyncItem full) => full.InConflict ? full.Split(_me.Id, full.HighestCount + 1, n => _store.Get(n) != null) : new[] { full };

        private static bool Same(SyncItem a, SyncItem b) => SyncBytes.Compare(a.ToBytes(), b.ToBytes()) == 0;

        private void Leave(SyncId device, byte[] number, SyncItem item)
        {
            if (_store.Get(item.Name) is { } had && Same(SyncItem.Merge(had.Full, item), had.Full)) return;   // nothing in it is missing here
            // With what it had seen, so the note goes away if the same changes come from a device that stays.
            var marks = new MemoryStream();
            foreach (var m in item.Seen.Concat(item.Gone)) { marks.Raw(m.Key.ToBytes()); marks.Number(m.Value); }
            _store.PutNote(Left + SyncBytes.ToHex(number) + ":" + device, marks.ToArray());
        }
        private static bool Covers(SyncItem item, byte[] marks)
        {
            var from = new SyncReader(marks);
            while (from.Left > 0) if (!item.Contains(new SyncMark(from.Id(), from.Number()))) return false;
            return true;
        }

        // ---- something goes out ----

        /// <summary>What a way doesn't have yet. Ask after everything that is there has been received.</summary>
        public IEnumerable<SyncEntry> Missing(SyncWay way) => _store.Lacking(way).ToArray().Select(n => Missing(way, n)).Where(e => e != null).Select(e => e!);
        /// <summary>The same for one of them. Null if that way has it, or if it's not for this device to write there.</summary>
        internal SyncEntry? Missing(SyncWay way, ItemName name) => Removed || way == SyncWay.Server && _store.GetNote(Unread + SyncBytes.ToHex(Keys.NumberOf(name))) != null ? null
            : _store.Get(name) is { } e && (e.Missing & way) != 0 ? e : null;

        /// <summary>Encrypts one to send it on any way. From then on this device keeps its files, see <see cref="Keeps"/>.</summary>
        public SealedItem Seal(SyncEntry entry)
        {
            if (Removed) throw new InvalidOperationException("This device was removed.");
            Owe(entry.Full, Ways);
            return SealForTest(entry);
        }
        /// <summary>For the server, which also gets when it is, for phones that are locked. In an app without that, random bytes go along.</summary>
        internal SealedItem SealWithTimes(SyncEntry entry, ISyncTimes? app)
        {
            if (Removed) throw new InvalidOperationException("This device was removed.");
            Owe(entry.Full, Ways);
            return new SealedItem(Keys.NumberOf(entry.Name), Keys.SealWithTimes(entry.Full, _me, app?.TimesOf(entry.Name.Kind)));
        }
        internal SealedItem SealForTest(SyncEntry entry) => new SealedItem(Keys.NumberOf(entry.Name), Keys.Seal(entry.Full, _me));

        /// <summary>The way has confirmed it. If the item changed in the meantime, it stays missing.</summary>
        public void Delivered(SyncWay way, SyncEntry entry)
        {
            if (_store.Get(entry.Name) is { } now && Same(now.Full, entry.Full)) _store.Put(new SyncEntry(now.State, now.Held, now.Missing & ~way));
        }

        // Texts go out before their pictures, so nobody waits for a long upload to read a note. The other device shows that the
        // picture is still on its way. So whoever has sent or received an item sees to it that its files get to every way too,
        // and doesn't let go of them before, also if nothing here names them anymore.

        /// <summary>The files that a way may not have yet. If it has one, or gets it from here, it's <see cref="Delivered(SyncWay, SyncFile)"/>. One that isn't here either stays on this list until it is.</summary>
        public IReadOnlyList<SyncFile> Files(SyncWay way) => Removed ? Array.Empty<SyncFile>()
            : _store.Notes(Owed).Where(n => (_store.GetNote(n)![0] & (int)way) != 0).Select(n => new SyncFile(SyncBytes.FromHex(n.Substring(Owed.Length))!)).OrderBy(f => f).ToArray();
        public void Delivered(SyncWay way, SyncFile file) => Owe(Owed + SyncBytes.ToHex(file.Sha256), ~way);
        /// <summary>Of <see cref="Files"/>, the ones that aren't here. Whatever no item here names anymore either is taken off the list, because this device can't help with it.</summary>
        public void NotHere(IEnumerable<SyncFile> files)
        {
            var named = new HashSet<SyncFile>(_store.All().SelectMany(e => e.Full.Files));
            foreach (var f in files.Where(f => !named.Contains(f)).ToArray()) Owe(Owed + SyncBytes.ToHex(f.Sha256), 0);
        }
        /// <summary>Whether the app has to keep a file's bytes, although no item here names it anymore.</summary>
        public bool Keeps(SyncFile file) => !Removed && _store.GetNote(Owed + SyncBytes.ToHex(file.Sha256)) != null;

        private void Owe(SyncItem item, SyncWay ways)
        {
            ways &= Ways & Keeping;
            if (ways != 0) foreach (var f in item.Files) Owe(Owed + SyncBytes.ToHex(f.Sha256), ~(SyncWay)0, ways);
        }
        private void Owe(string note, SyncWay stay, SyncWay more = 0)
        {
            byte had = _store.GetNote(note) is { } b ? b[0] : (byte)0, now = (byte)(((SyncWay)had & stay | more) & Ways & Keeping);
            if (now != had) _store.PutNote(note, now == 0 ? null : new[] { now });
        }

        /// <summary>For the local network: a number for each item and one for its state, so two devices find out what differs.</summary>
        public IReadOnlyList<(byte[] Number, byte[] State)> Digest() => _store.All().Select(e => (Keys.NumberOf(e.Name), Keys.StateOf(e.Full))).ToArray();
        public IEnumerable<SyncEntry> Differs(IReadOnlyList<(byte[] Number, byte[] State)> there)
        {
            if (Removed) return Array.Empty<SyncEntry>();
            var has = there.GroupBy(t => SyncBytes.ToHex(t.Number)).ToDictionary(t => t.Key, t => t.First().State);
            return _store.All().Where(e => !has.TryGetValue(SyncBytes.ToHex(Keys.NumberOf(e.Name)), out var state) || SyncBytes.Compare(state, Keys.StateOf(e.Full)) != 0);
        }

        // ---- who belongs ----

        // Each of these only makes a step. It counts here too once Learn has read it back from where the steps lie, because
        // another device's may have arrived first. Then this one is made again. The same goes for an app that ended in between.

        /// <summary>The welcome goes out only after the step counts.</summary>
        public byte[] Add(DevicePublic device, string name) => List.With(device, name).Seal(Keys, _me);
        /// <summary>Everything that has arrived anywhere should be received first, because after this nothing the device signed counts.</summary>
        public byte[] Remove(SyncId device) => device.Equals(_me.Id) ? throw new ArgumentException("Another device has to do this, because whoever does it knows the new key.") : List.Without(device, Keys).List.Seal(Keys, _me);
        /// <summary>A new recovery code, with the old one at hand. It counts at once.</summary>
        public byte[] ReplaceRecovery(DevicePublic recovery, DeviceKeys old) => List.WithRecovery(recovery).Seal(Keys, old);
        /// <summary>A new recovery code without the old one. It waits for 7 days, and every device shows it and can stop it.</summary>
        public byte[] AskRecovery(DevicePublic recovery) => List.WithPending(recovery).Seal(Keys, _me);
        public byte[] StopRecovery() => List.WithPending(null).Seal(Keys, _me);
        /// <summary>After <see cref="SyncList.RecoveryChanges"/>, any device does this, or the code itself if none is left.</summary>
        public byte[] EndRecoveryWait() => List.WithPendingCounting().Seal(Keys, _me);

        /// <summary>
        /// Takes the steps that a way has, this device's own ones too. Where they lie in one order, one that's refused is passed
        /// over and never tried again, so all devices come to the same list. With a server, only its order counts. The app keeps the
        /// list, the keys and everything this changed in one transaction. A removal can make something ready for <see cref="Show(Func{SyncItem, bool})"/>.
        /// </summary>
        /// <returns>Newer if the app is too old for a step. Then nothing after it is taken, and it's tried again the next time. Fork
        /// if there are two lists without a server and only a person can say which one is right, see <see cref="Branches"/>.</returns>
        public SyncRefusal Learn(SyncWay way, IReadOnlyList<SyncListStep> steps, bool ordered) => Learn(way, steps, ordered, null);
        internal SyncRefusal Learn(SyncWay way, IReadOnlyList<SyncListStep> steps, bool ordered, Action<SyncList, byte[]>? turned, DateTime? now = null)
        {
            if (ordered)
            {
                foreach (var s in steps)
                {
                    if (Learn(s.Bytes, s.Arrived) == SyncRefusal.Newer) return SyncRefusal.Newer;
                    SetMark(way, s.Next, steps: true);
                }
                return SyncRefusal.None;
            }
            if (way != SyncWay.Server && (Ways & SyncWay.Server) != 0) return SyncRefusal.None;
            return LearnAll(steps, turned, now);
        }

        /// <summary>For a device that has stopped by itself: whether one of these steps takes it off the list. Nothing else of them counts, and no item is touched.</summary>
        internal bool HearsItsRemoval(SyncWay way, IReadOnlyList<SyncListStep> steps, bool ordered)
        {
            if (Removed || way != SyncWay.Server && (Ways & SyncWay.Server) != 0) return false;
            if (!ordered) return HearsInAnyOrder(steps);
            var list = List; var keys = Keys;
            for (bool rose = true; rose;)
            {
                rose = false;
                foreach (var s in steps)
                {
                    if (list.Open(s.Bytes, keys, _me, s.Arrived, out var next, out var opened, Believes) != SyncRefusal.None) continue;
                    list = next!; keys = opened!; rose = true; if (!list.HasRemoved(_me.Id)) continue;
                    Note(Out, list.Author!.Value.ToBytes().Concat(BitConverter.GetBytes(s.Arrived.ToUniversalTime().Ticks)).ToArray()); List = list; Keys = keys; return true;
                }
            }
            return false;
        }

        /// <summary>Only for a recovery code, see <see cref="SyncList.Open"/>.</summary>
        internal bool Believes { get; set; }

        /// <param name="arrived">When the server got it. For a folder, which has no clock of its own, now.</param>
        internal SyncRefusal Learn(byte[] sealedList, DateTime arrived)
        {
            var refusal = List.Open(sealedList, Keys, _me, arrived, out var list, out var keys, Believes);
            if (refusal != SyncRefusal.None) return refusal;
            bool someoneLeft = list!.Removed.Count > List.Removed.Count;
            if (list.HasRemoved(_me.Id) && !Removed) Note(Out, list.Author!.Value.ToBytes().Concat(BitConverter.GetBytes(arrived.ToUniversalTime().Ticks)).ToArray());
            List = list; Keys = keys!; Keep(list); ReadAgain(_ => true);
            // What only the removed device had signed is worth nothing in any place now, and maybe nobody else has it. So
            // everything counts as missing until it was read again with a signature that counts, and the rest is sent once more.
            if (someoneLeft) for (int way = 1; way <= (int)Keeping; way <<= 1) Lost((SyncWay)way);
            return refusal;
        }
    }
}
