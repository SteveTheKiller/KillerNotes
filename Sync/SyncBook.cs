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
        /// <summary>What has arrived but waits for the rest of its step.</summary>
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

    /// <summary>What came of something that arrived.</summary>
    public sealed class SyncArrival
    {
        internal SyncArrival(SyncRefusal refusal, IReadOnlyList<SyncItem> show) { Refusal = refusal; Show = show; }
        public SyncRefusal Refusal { get; }
        /// <summary>The items that the app now has to write or delete.</summary>
        public IReadOnlyList<SyncItem> Show { get; }
    }

    /// <summary>Items that a removed device sent too late.</summary>
    public sealed class SyncLeftOut
    {
        internal SyncLeftOut(string device, int items) { Device = device; Items = items; }
        public string Device { get; }
        public int Items { get; }
    }

    /// <summary>
    /// One device's side of a synced calendar or notepad: what it has, what each way still misses, and who belongs. It knows no
    /// server, folder or network. Those bring what arrived and take away what is missing.
    /// </summary>
    public sealed class SyncBook
    {
        private const SyncWay Keeping = SyncWay.Server | SyncWay.Folder | SyncWay.Drive;
        /// <summary>Where each device has files of its own and never writes another one's.</summary>
        private const SyncWay Own = SyncWay.Folder | SyncWay.Drive;
        private const string Unread = "unread:", Left = "left:", Since = "since";
        private readonly ISyncStore _store;
        private readonly DeviceKeys _me;

        /// <param name="list">As the app has saved it after the last <see cref="Learn"/>, together with the keys.</param>
        public SyncBook(ISyncStore store, DeviceKeys me, SyncList list, SyncKeys keys)
        {
            _store = store; _me = me; Keys = keys;
            List = list.Since == null && store.GetNote(Since) is { Length: 8 } since ? list.At(new DateTime(BitConverter.ToInt64(since, 0), DateTimeKind.Utc)) : list;
            if (list.Since != null) Keep(list);
        }
        private void Keep(SyncList list) => _store.PutNote(Since, list.Since is { } since ? BitConverter.GetBytes(since.Ticks) : null);

        /// <summary>The app saves this and the keys after every <see cref="Learn"/> that took a list.</summary>
        public SyncList List { get; private set; }
        public SyncKeys Keys { get; private set; }
        /// <summary>This device was taken off the list. It sends nothing anymore.</summary>
        public bool Removed => List.HasRemoved(_me.Id);
        /// <summary>For the status page: what removed devices sent that nobody takes anymore, and that this device doesn't have.</summary>
        public IReadOnlyList<SyncLeftOut> LeftOut => _store.Notes(Left).GroupBy(n => n.Substring(n.Length - 32)).OrderBy(n => n.Key, StringComparer.Ordinal)
            .Select(n => new SyncLeftOut(List.Removed.Where(r => r.Id.ToString() == n.Key).Select(r => r.Name).FirstOrDefault() ?? "", n.Count())).ToArray();
        /// <summary>Somebody has read it.</summary>
        public void ForgetLeftOut() { foreach (string n in _store.Notes(Left).ToArray()) _store.PutNote(n, null); }

        // ---- this device changes something ----

        /// <summary>One step. Its items arrive on the others together or not at all.</summary>
        /// <returns>All that the app has to write, with copies if an editor had been overtaken.</returns>
        public IReadOnlyList<SyncItem> Change(IEnumerable<ItemChange> step)
        {
            var changes = step.ToArray(); var before = new List<SyncItem>(); var made = new List<SyncItem>(); var names = changes.Select(c => c.Name).ToArray();
            foreach (var c in changes) if (_store.Get(c.Name)?.State is { InConflict: true } open) before.AddRange(End(open));
            var overtaken = changes.Select(c => Overtaken(c, _store.Get(c.Name)?.State)).Where(o => o != null).Select(o => o!).ToArray();
            names = names.Concat(overtaken.Select(o => o.Name)).ToArray();
            long count = ++_store.Count; var together = names.Length > 1 ? names : null;
            foreach (var c in changes.Concat(overtaken))
            {
                var state = _store.Get(c.Name)?.State ?? SyncItem.New(c.Name.Kind, c.Name.Id);
                made.Add(Mine(c.Parts.Length > 0 ? state.Write(_me.Id, count, c.Parts, together) : state.Delete(_me.Id, count, together)));
            }
            return before.Concat(made).GroupBy(i => i.Name).Select(i => i.Last()).ToArray();
        }

        /// <summary>The copy that keeps a text which arrived while somebody was typing over the one before it.</summary>
        private static ItemChange? Overtaken(ItemChange change, SyncItem? now)
        {
            if (change.Based == null || now == null || now.Deleted) return null;
            var lost = change.Parts.Where(p => p.Type == PartType.Keep && now.Shown(p.Name) is { } n && !n.SameAs(p.Value) && !(change.Based.Shown(p.Name)?.SameAs(n) ?? false)).ToArray();
            if (lost.Length == 0) return null;
            var by = now.Shown(lost[0].Name)!.Mark.Device;
            var parts = now.Parts.Where(p => p != SyncItem.CopyPart).Select(p => new PartChange(p, now.TypeOf(p)!.Value, now.Shown(p)!))
                .Concat(new[] { new PartChange(SyncItem.CopyPart, PartType.Last, PartValue.Of(by.ToBytes())) });
            return ItemChange.Write(new ItemName(change.Name.Kind, SyncId.From(SyncCrypto.Random(SyncId.Size))), parts.ToArray());
        }

        private SyncItem Mine(SyncItem state) { _store.Put(new SyncEntry(state, _store.Get(state.Name)?.Held, Keeping)); return state; }
        private IReadOnlyList<SyncItem> End(SyncItem open) => open.Split(_me.Id, ++_store.Count, n => _store.Get(n) != null).Select(Mine).ToArray();

        // ---- something arrives ----

        public SyncArrival Receive(SyncWay way, byte[] number, byte[] sealedItem)
        {
            string hex = SyncBytes.ToHex(number); var nothing = Array.Empty<SyncItem>();
            var refusal = Keys.Open(number, sealedItem, List.Find, out var item, out var author);
            // What this device can't read yet may be newer than what it has, so it must not put its own in that place.
            if (way == SyncWay.Server)
            {
                bool unread = refusal == SyncRefusal.NoKey || refusal == SyncRefusal.Newer;
                if (unread != (_store.GetNote(Unread + hex) != null)) _store.PutNote(Unread + hex, unread ? new byte[] { 1 } : null);
            }
            if (refusal == SyncRefusal.UnknownDevice && List.HasRemoved(author)) { Leave(author, number, item!); return new SyncArrival(refusal, nothing); }
            if (refusal != SyncRefusal.None) return new SyncArrival(refusal, nothing);

            var had = _store.Get(item!.Name); var full = had == null ? item : SyncItem.Merge(had.Full, item);
            bool news = had == null || !Same(full, had.Full), allThere = Same(full, item);
            _store.Count = Math.Max(_store.Count, item.HighestCount);
            if (!news)
            {
                // Something older on the server has to be replaced. In another device's file it stays, and this device's own
                // file has the newer one or is about to get it.
                var still = allThere ? had!.Missing & ~way : had!.Missing | way & Keeping & ~Own;
                if (still != had.Missing) _store.Put(new SyncEntry(had.State, had.Held, still));
                return new SyncArrival(refusal, nothing);
            }
            _store.Put(new SyncEntry(had?.State, had?.Held == null ? item : SyncItem.Merge(had.Held, item), allThere ? Keeping & ~way : Keeping));
            foreach (string left in _store.Notes(Left + hex).ToArray()) if (Covers(full, _store.GetNote(left)!)) _store.PutNote(left, null);
            // Whatever this completes can be shown now: the item itself, and others that were waiting for it.
            return new SyncArrival(refusal, Show(new[] { item.Name }.Concat(full.Together.SelectMany(s => s.Items))));
        }

        private IReadOnlyList<SyncItem> Show(IEnumerable<ItemName> names)
        {
            var show = new List<SyncItem>();
            foreach (var name in names.Distinct())
                if (_store.Get(name) is { Held: not null } e && Complete(e.Full))
                {
                    _store.Put(new SyncEntry(e.Full, null, e.Missing));
                    show.AddRange(e.Full.InConflict ? End(e.Full) : new[] { e.Full });
                }
            return show;
        }

        /// <summary>A removed device's step doesn't wait for its rest, because that would be left out if it came.</summary>
        private bool Complete(SyncItem item) => item.Together.All(s => List.HasRemoved(s.Mark.Device) || s.Items.All(i => i.Equals(item.Name) || _store.Get(i)?.Full.Contains(s.Mark) == true));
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
        public IEnumerable<SyncEntry> Missing(SyncWay way) => Removed ? Array.Empty<SyncEntry>()
            : _store.All().Where(e => (e.Missing & way) != 0 && (way != SyncWay.Server || _store.GetNote(Unread + SyncBytes.ToHex(Keys.NumberOf(e.Name))) == null));

        public (byte[] Number, byte[] Bytes) Seal(SyncEntry entry) => Removed ? throw new InvalidOperationException("This device was removed.") : SealForTest(entry);
        internal (byte[] Number, byte[] Bytes) SealForTest(SyncEntry entry) => (Keys.NumberOf(entry.Name), Keys.Seal(entry.Full, _me));

        /// <summary>The way has confirmed it. If the item changed in the meantime, it stays missing.</summary>
        public void Delivered(SyncWay way, SyncEntry entry)
        {
            if (_store.Get(entry.Name) is { } now && Same(now.Full, entry.Full)) _store.Put(new SyncEntry(now.State, now.Held, now.Missing & ~way));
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
        /// <summary>After <see cref="SyncList.RecoveryChanges"/>, any device does this.</summary>
        public byte[] EndRecoveryWait() => List.WithPendingCounting().Seal(Keys, _me);

        /// <summary>
        /// Takes the next step, this device's own ones too. The steps are read in the order in which they arrived, and one that's
        /// refused is passed over. After a removal, every way has to be read again from its start. The app keeps the list, the keys
        /// and everything this changed in one transaction.
        /// </summary>
        /// <param name="arrived">When the server got it. For a folder, which has no clock of its own, now.</param>
        public SyncArrival Learn(byte[] sealedList, DateTime arrived)
        {
            var refusal = List.Open(sealedList, Keys, _me, arrived, out var list, out var keys);
            return new SyncArrival(refusal, refusal == SyncRefusal.None ? Follow(list!, keys!) : Array.Empty<SyncItem>());
        }

        private IReadOnlyList<SyncItem> Follow(SyncList list, SyncKeys keys)
        {
            bool someoneLeft = list.Removed.Count > List.Removed.Count;
            List = list; Keys = keys; Keep(list);
            if (!someoneLeft) return Array.Empty<SyncItem>();
            // What only the removed device had signed is worth nothing in any place now, and maybe nobody else has it. So
            // everything counts as missing until it was read again with a signature that counts, and the rest is sent once more.
            var all = _store.All().ToArray();
            foreach (var e in all) _store.Put(new SyncEntry(e.State, e.Held, Keeping));
            return Show(all.Where(e => e.Held != null).Select(e => e.Name));
        }
    }
}
