using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace KillerFamily.Sync
{
    /// <summary>Who wrote a value, and that device's count when it did. Of two, the higher count is higher, then the higher device.</summary>
    public readonly struct SyncMark : IEquatable<SyncMark>, IComparable<SyncMark>
    {
        public SyncMark(SyncId device, long count) { Device = device; Count = count; }
        public SyncId Device { get; }
        public long Count { get; }
        public int CompareTo(SyncMark other) => Count != other.Count ? Count.CompareTo(other.Count) : Device.CompareTo(other.Device);
        public bool Equals(SyncMark other) => Count == other.Count && Device.Equals(other.Device);
        public override bool Equals(object? other) => other is SyncMark mark && Equals(mark);
        public override int GetHashCode() => Device.GetHashCode() ^ Count.GetHashCode();
    }

    /// <summary>What happens when two devices change a part without knowing of each other.</summary>
    public enum PartType
    {
        /// <summary>One change wins: a color, a pin, a group. Also anything that is added and taken away one by one, each as its own part.</summary>
        Last = 1,
        /// <summary>Both stay, and one becomes a copy beside the item: whatever somebody typed.</summary>
        Keep = 2,
    }

    /// <summary>A part's value: bytes, a big file that travels by itself, or none for a part that was taken away.</summary>
    public sealed class PartValue
    {
        /// <summary>Longer values have to be files.</summary>
        public const int MostBytes = 256 * 1024;

        private PartValue(SyncMark mark, byte[]? here, SyncFile? file, byte[]? same, SyncFile[] files) { Mark = mark; Here = here; AsFile = file; _same = same; Files = files; }
        public static readonly PartValue None = new PartValue(default, null, null, null, Array.Empty<SyncFile>());

        /// <param name="same">32 bytes that are equal for two values that say the same in other bytes, or null if the bytes tell.</param>
        /// <param name="files">The pictures and recordings that the value names. They are sent with it, and stay as long as it does.</param>
        public static PartValue Of(byte[] bytes, byte[]? same = null, IEnumerable<SyncFile>? files = null) => bytes == null ? throw new ArgumentNullException(nameof(bytes))
            : bytes.Length > MostBytes ? throw new ArgumentException("A value this long has to be a file.") : new PartValue(default, bytes, null, Checked(same), Sorted(files));
        public static PartValue File(SyncFile file, byte[]? same = null, IEnumerable<SyncFile>? files = null) => new PartValue(default, null, file ?? throw new ArgumentNullException(nameof(file)), Checked(same), Sorted(files));

        private readonly byte[]? _same;
        public SyncMark Mark { get; }
        public byte[]? Here { get; }
        public SyncFile? AsFile { get; }
        public IReadOnlyList<SyncFile> Files { get; }
        public bool IsNone => Here == null && AsFile == null;

        internal PartValue By(SyncMark mark) => new PartValue(mark, Here, AsFile, _same, (SyncFile[])Files);
        internal bool SameAs(PartValue other) => _same != null && other._same != null ? SyncBytes.Compare(_same, other._same) == 0 : SyncBytes.Compare(Written(), other.Written()) == 0;
        private static byte[]? Checked(byte[]? same) => same == null || same.Length == 32 ? same : throw new ArgumentException("A value to compare by has 32 bytes.");
        private static SyncFile[] Sorted(IEnumerable<SyncFile>? files) => (files ?? Array.Empty<SyncFile>()).Distinct().OrderBy(f => f).ToArray();

        internal byte[] Written()
        {
            var to = new MemoryStream();
            if (IsNone) { to.WriteByte(0); return to.ToArray(); }
            if (Here != null) { to.WriteByte(1); to.Bytes(Here); } else { to.WriteByte(2); AsFile!.Write(to); }
            to.Bytes(_same ?? Array.Empty<byte>());
            to.Number(Files.Count); foreach (var f in Files) f.Write(to);
            return to.ToArray();
        }

        internal static PartValue Read(SyncReader from, SyncMark mark)
        {
            byte how = from.One();
            if (how == 0) return None.By(mark);
            if (how > 2) throw SyncReader.Damaged();
            byte[]? here = how == 1 ? from.Bytes() : null; var file = how == 2 ? SyncFile.Read(from) : null;
            byte[] same = from.Bytes(); var files = new SyncFile[from.Many(32)];
            for (int i = 0; i < files.Length; i++) files[i] = SyncFile.Read(from);
            return here?.Length > MostBytes || same.Length != 0 && same.Length != 32 ? throw SyncReader.Damaged() : new PartValue(mark, here, file, same.Length > 0 ? same : null, Sorted(files));
        }
    }

    /// <summary>A picture, a drawing, a recording or a long value, which travels by itself and is known by its SHA-256.</summary>
    public sealed class SyncFile : IEquatable<SyncFile>, IComparable<SyncFile>
    {
        public SyncFile(byte[] sha256) => Sha256 = sha256?.Length == 32 ? sha256 : throw new ArgumentException("A file is known by its SHA-256.");
        // Without a length, because a device can edit a note whose drawing hasn't arrived yet, and then knows only this.
        public byte[] Sha256 { get; }
        public int CompareTo(SyncFile? other) => other == null ? 1 : SyncBytes.Compare(Sha256, other.Sha256);
        public bool Equals(SyncFile? other) => CompareTo(other) == 0;
        public override bool Equals(object? other) => Equals(other as SyncFile);
        public override int GetHashCode() => BitConverter.ToInt32(Sha256, 0);
        internal void Write(MemoryStream to) => to.Raw(Sha256);
        internal static SyncFile Read(SyncReader from) => new SyncFile(from.Raw(32));
    }

    /// <summary>One changed part, as the app reports it.</summary>
    public readonly struct PartChange
    {
        public PartChange(string name, PartType type, PartValue value) { Name = name; Type = type; Value = value; }
        public string Name { get; }
        public PartType Type { get; }
        public PartValue Value { get; }
    }

    /// <summary>An item's kind and ID.</summary>
    public readonly struct ItemName : IEquatable<ItemName>, IComparable<ItemName>
    {
        public ItemName(string kind, SyncId id) { Kind = kind; Id = id; }
        public string Kind { get; }
        public SyncId Id { get; }
        public int CompareTo(ItemName other) { int kind = SyncBytes.ByName.Order.Compare(Kind, other.Kind); return kind != 0 ? kind : Id.CompareTo(other.Id); }
        public bool Equals(ItemName other) => Kind == other.Kind && Id.Equals(other.Id);
        public override bool Equals(object? other) => other is ItemName name && Equals(name);
        public override int GetHashCode() => Id.GetHashCode();
    }

    /// <summary>The items that one step changed. None of them is shown before all have arrived.</summary>
    public sealed class SyncStep
    {
        internal SyncStep(SyncMark mark, IEnumerable<ItemName> items) { Mark = mark; Items = items.Distinct().OrderBy(i => i).ToArray(); }
        public SyncMark Mark { get; }
        public IReadOnlyList<ItemName> Items { get; }
    }

    /// <summary>
    /// The state of one note, appointment, group and so on, as every device keeps it and sends it. It never changes: writing,
    /// deleting and merging each give a new state. Two devices that have merged the same changes, in any order and any number
    /// of times, hold the same bytes, at the latest once they have told each other what came out. A deletion drops the values it
    /// knew, so an item that comes back can have an older one until then. The format and its reasons are written down in sync-format.html.
    /// </summary>
    public sealed class SyncItem
    {
        public const int MostBytes = 900 * 1024;
        /// <summary>Nobody counts this far. A higher one comes from a fault, and after the highest number there is, nothing could be changed anymore.</summary>
        internal const long MostCount = 1L << 53;
        /// <summary>The part of a copy that says whose change it holds.</summary>
        public const string CopyPart = "copy";

        private sealed class Part
        {
            internal Part(PartType type, IEnumerable<PartValue> values) { Type = type; Values = values.OrderBy(v => v.Mark).ToArray(); }
            internal readonly PartType Type;
            internal readonly PartValue[] Values;
        }

        private readonly SortedDictionary<string, Part> _parts;
        private readonly SortedDictionary<SyncId, long> _seen, _gone;

        private SyncItem(ItemName name, SortedDictionary<string, Part> parts, SortedDictionary<SyncId, long> seen, SortedDictionary<SyncId, long> gone, IEnumerable<SyncStep> together)
        {
            Name = name; _parts = parts; _seen = seen; _gone = gone;
            if (!parts.Values.Any(p => p.Values.Any(v => !Has(gone, v.Mark)))) { parts.Clear(); seen.Clear(); }
            // A step counts as long as something of it is left here.
            var left = new HashSet<SyncMark>(parts.Values.SelectMany(p => p.Values).Select(v => v.Mark));
            Together = together.Where(s => left.Contains(s.Mark) || gone.TryGetValue(s.Mark.Device, out long last) && last == s.Mark.Count)
                .GroupBy(s => s.Mark).Select(s => new SyncStep(s.Key, s.SelectMany(i => i.Items))).OrderBy(s => s.Mark).ToArray();
        }

        public static SyncItem New(string kind, SyncId id) => string.IsNullOrEmpty(kind) ? throw new ArgumentException("An item has a kind.")
            : new SyncItem(new ItemName(kind, id), NoParts(), NoCounts(), NoCounts(), Array.Empty<SyncStep>());

        public ItemName Name { get; }
        public string Kind => Name.Kind;
        public SyncId Id => Name.Id;
        /// <summary>Deleted, or not written yet.</summary>
        public bool Deleted => _parts.Count == 0;
        public IReadOnlyDictionary<SyncId, long> Seen => _seen;
        public IReadOnlyDictionary<SyncId, long> Gone => _gone;
        public IReadOnlyList<SyncStep> Together { get; }
        public IEnumerable<string> Parts => _parts.Keys;
        /// <summary>The highest count in here. A device's next step has to be above it.</summary>
        public long HighestCount => _seen.Values.Concat(_gone.Values).DefaultIfEmpty(0).Max();

        /// <summary>All values that a part holds, lowest mark first. More than one only while two devices disagree.</summary>
        public IReadOnlyList<PartValue> Values(string part) => _parts.TryGetValue(part, out var p) ? p.Values : Array.Empty<PartValue>();
        /// <summary>The value that every device shows, or null for a part the item never had.</summary>
        public PartValue? Shown(string part) => _parts.TryGetValue(part, out var p) ? p.Values[p.Values.Length - 1] : null;
        public PartType? TypeOf(string part) => _parts.TryGetValue(part, out var p) ? p.Type : null;
        /// <summary>Every file that a value in here needs, each once.</summary>
        public IReadOnlyList<SyncFile> Files => _parts.Values.SelectMany(p => p.Values).SelectMany(v => v.AsFile == null ? v.Files : v.Files.Concat(new[] { v.AsFile })).Distinct().OrderBy(f => f).ToArray();
        public bool InConflict => _parts.Values.Any(Differs);
        /// <summary>Whether this state already contains that change, or a deletion that knew of it.</summary>
        public bool Contains(SyncMark mark) => Has(_seen, mark) || Has(_gone, mark);

        /// <summary>Changes parts. The other items of the same step are named in <paramref name="together"/>. A conflict has to be ended first.</summary>
        public SyncItem Write(SyncId device, long count, IEnumerable<PartChange> changes, IEnumerable<ItemName>? together = null) =>
            InConflict ? throw new InvalidOperationException("The item is in conflict. Split ends it.") : WriteOver(device, count, changes, together);

        private SyncItem WriteOver(SyncId device, long count, IEnumerable<PartChange> changes, IEnumerable<ItemName>? together)
        {
            // An item that came back from a deletion is written whole. This device knew what the deletion had seen, and its
            // new count says so, but the item came back with older values. Two such states would each take the other's text
            // for replaced and drop both.
            bool whole = _gone.Any(g => !_seen.TryGetValue(g.Key, out long n) || n < g.Value);
            if (whole)
            {
                var given = changes.ToArray(); if (given.Length == 0) return this;
                changes = _parts.Where(p => !given.Any(c => c.Name == p.Key)).Select(p => new PartChange(p.Key, p.Value.Type, Last(p.Value))).Concat(given);
            }
            var mark = Next(device, count); var parts = Copy(_parts); int written = 0;
            foreach (var c in changes)
            {
                if (string.IsNullOrEmpty(c.Name) || c.Value == null || c.Type != PartType.Last && c.Type != PartType.Keep) throw new ArgumentException("A part has a name, a type and a value.");
                if (_parts.TryGetValue(c.Name, out var old) && old.Type != c.Type) throw new ArgumentException("A part keeps its type.");
                parts[c.Name] = new Part(c.Type, new[] { c.Value.By(mark) }); written++;
            }
            if (written == 0) return this;
            var seen = whole ? Joined(_seen, _gone) : Copy(_seen); seen[device] = count;
            return new SyncItem(Name, parts, seen, Copy(_gone), Step(mark, together));
        }

        /// <summary>Deletes the item for good. What stays is its name and what the deletion had seen.</summary>
        public SyncItem Delete(SyncId device, long count, IEnumerable<ItemName>? together = null)
        {
            var mark = Next(device, count); var gone = Joined(_seen, _gone); gone[device] = count;
            return new SyncItem(Name, NoParts(), NoCounts(), gone, Step(mark, together));
        }

        public static SyncItem Merge(SyncItem a, SyncItem b)
        {
            if (!a.Name.Equals(b.Name)) throw new ArgumentException("Two different items.");
            var parts = NoParts();
            foreach (string name in a._parts.Keys.Union(b._parts.Keys))
            {
                a._parts.TryGetValue(name, out var x); b._parts.TryGetValue(name, out var y);
                var type = x?.Type == PartType.Keep || y?.Type == PartType.Keep ? PartType.Keep : PartType.Last;
                var both = (x?.Values ?? Array.Empty<PartValue>()).Concat(y?.Values ?? Array.Empty<PartValue>()).GroupBy(v => v.Mark)
                    .Select(v => (Value: v.Aggregate((m, n) => SyncBytes.Compare(m.Written(), n.Written()) >= 0 ? m : n), v.Key));
                // A value that a deletion knew counts only if there's no other. Otherwise the deletion would take one with it that
                // it didn't know, and a device that read the same state again would get that one back.
                var left = type == PartType.Last ? both.OrderBy(v => Has(a._gone, v.Key) || Has(b._gone, v.Key) ? 0 : 1).ThenBy(v => v.Key).Select(v => v.Value).Reverse().Take(1)
                    : both.Where(v => Stays(x, b, v.Key) && Stays(y, a, v.Key)).Select(v => v.Value);
                var values = left.ToArray();
                if (values.Length > 0) parts[name] = new Part(type, values);

                // A value of one side stays if the other has it too or never saw it.
                bool Stays(Part? mine, SyncItem other, SyncMark mark) => mine == null || !mine.Values.Any(v => v.Mark.Equals(mark))
                    || !Has(other._seen, mark) || other._parts.TryGetValue(name, out var theirs) && theirs.Values.Any(v => v.Mark.Equals(mark));
            }
            return new SyncItem(a.Name, parts, Joined(a._seen, b._seen), Joined(a._gone, b._gone), a.Together.Concat(b.Together));
        }

        /// <summary>
        /// Ends a conflict in one step: first the item with the values it shows, then one whole copy for each device that lost.
        /// The copies' IDs are calculated, so devices that do this at the same time make the same ones.
        /// </summary>
        /// <param name="known">Whether this device already has or had an item with that name. Then the copy was made before, and
        /// what became of it since counts, also if somebody deleted it.</param>
        public IReadOnlyList<SyncItem> Split(SyncId device, long count, Func<ItemName, bool>? known = null)
        {
            var open = _parts.Where(p => Differs(p.Value)).ToArray();
            if (open.Length == 0) return new[] { this };
            var lost = open.SelectMany(p => p.Value.Values.Where(v => !v.SameAs(Last(p.Value))).Select(v => (p.Key, Value: v)))
                .GroupBy(v => v.Value.Mark.Device).OrderBy(d => d.Key).ToArray();
            var ids = lost.Select(d => new ItemName(Kind, CopyId(d.Select(v => v.Value.Mark)))).ToArray();
            var made = ids.Where(n => known == null || !known(n)).ToArray();
            var step = made.Length > 0 ? made.Concat(new[] { Name }).ToArray() : null;
            var all = new List<SyncItem> { WriteOver(device, count, open.Select(p => new PartChange(p.Key, p.Value.Type, Last(p.Value))), step) };
            for (int i = 0; i < lost.Length; i++)
            {
                if (!made.Contains(ids[i])) continue;
                // A device can have two values left in one part only if its number was used twice. The later one is taken.
                var theirs = lost[i].GroupBy(v => v.Key).ToDictionary(v => v.Key, v => v.OrderBy(o => o.Value.Mark).Last().Value);
                var parts = _parts.Where(p => p.Key != CopyPart).Select(p => new PartChange(p.Key, p.Value.Type, theirs.TryGetValue(p.Key, out var v) ? v : Last(p.Value)))
                    .Concat(new[] { new PartChange(CopyPart, PartType.Last, PartValue.Of(lost[i].Key.ToBytes())) });
                all.Add(New(Kind, ids[i].Id).Write(device, count, parts, step));
            }
            return all;
        }

        /// <summary>
        /// The same state with less in it. The parts that stay keep their names and what they say, and of the others only the
        /// marks are left, under another name. So this merges like the whole item: nothing in <see cref="Merge"/> goes by a value.
        /// </summary>
        /// <param name="hidden">What the others are called then, the same on every device.</param>
        internal SyncItem Only(Func<string, bool> stays, Func<string, string> hidden)
        {
            var parts = NoParts();
            foreach (var p in _parts)
            {
                bool all = stays(p.Key);
                parts[all ? p.Key : hidden(p.Key)] = new Part(p.Value.Type, p.Value.Values.Select(v => (all && v.Here != null ? PartValue.Of(v.Here) : PartValue.None).By(v.Mark)));
            }
            return new SyncItem(Name, parts, Copy(_seen), Copy(_gone), Array.Empty<SyncStep>());
        }

        private SyncId CopyId(IEnumerable<SyncMark> lost)
        {
            var to = new MemoryStream();
            to.Text("killer-sync 1 copy"); to.Text(Kind); to.Raw(Id.ToBytes());
            foreach (var mark in lost.Distinct().OrderBy(m => m)) { to.Raw(mark.Device.ToBytes()); to.Number(mark.Count); }
            using var sha = SHA256.Create();
            return SyncId.From(sha.ComputeHash(to.ToArray()));
        }

        public byte[] ToBytes()
        {
            var to = new MemoryStream();
            var marks = _parts.Values.SelectMany(p => p.Values).Select(v => v.Mark.Device).Concat(Together.Select(s => s.Mark.Device)).Concat(_seen.Keys).Concat(_gone.Keys);
            var devices = marks.Distinct().OrderBy(d => d).ToList();
            void Mark(SyncMark m) { to.Number(devices.BinarySearch(m.Device)); to.Number(m.Count); }
            to.WriteByte(1); to.Text(Kind); to.Raw(Id.ToBytes());
            to.Number(devices.Count); foreach (var d in devices) to.Raw(d.ToBytes());
            foreach (var counts in new[] { _seen, _gone }) foreach (var d in devices) to.Number(counts.TryGetValue(d, out long n) ? n : 0);
            to.Number(Together.Count);
            foreach (var step in Together) { Mark(step.Mark); to.Number(step.Items.Count); foreach (var i in step.Items) { to.Text(i.Kind); to.Raw(i.Id.ToBytes()); } }
            to.Number(_parts.Count);
            foreach (var part in _parts)
            {
                to.Text(part.Key); to.WriteByte((byte)part.Value.Type); to.Number(part.Value.Values.Length);
                foreach (var v in part.Value.Values) { Mark(v.Mark); to.Raw(v.Written()); }
            }
            return to.Length <= MostBytes ? to.ToArray() : throw new ArgumentException("The item is too big.");
        }

        public static SyncItem Read(byte[] bytes)
        {
            var from = new SyncReader(bytes);
            if (from.One() is var format && format != 1) throw format == 0 ? SyncReader.Damaged() : new SyncFormatException("A newer version wrote this.", newer: true);
            if (bytes.Length > MostBytes) throw SyncReader.Damaged();
            var name = Item();
            var devices = new SyncId[from.Many(SyncId.Size)];
            for (int i = 0; i < devices.Length; i++) devices[i] = from.Id();
            var seen = Counts(); var gone = Counts();
            var together = new SyncStep[from.Many(3)];
            for (int i = 0; i < together.Length; i++) { var mark = Mark(); var items = new ItemName[from.Many(1 + SyncId.Size)]; for (int n = 0; n < items.Length; n++) items[n] = Item(); together[i] = new SyncStep(mark, items); }
            var parts = NoParts();
            for (int n = from.Many(5); n > 0; n--)
            {
                string part = from.Text(); var type = (PartType)from.One(); var values = new PartValue[from.Many(3)];
                for (int i = 0; i < values.Length; i++) values[i] = PartValue.Read(from, Mark());
                if (part.Length == 0 || parts.ContainsKey(part) || values.Length == 0 || type != PartType.Keep && (type != PartType.Last || values.Length > 1)) throw SyncReader.Damaged();
                if (values.Any(v => !Has(seen, v.Mark))) throw SyncReader.Damaged();
                parts[part] = new Part(type, values);
            }
            // There is one way to write a state. This also refuses wrong orders, doubles and leftovers.
            var item = new SyncItem(name, parts, seen, gone, together);
            return SyncBytes.Compare(item.ToBytes(), bytes) == 0 ? item : throw SyncReader.Damaged();

            ItemName Item() { string kind = from.Text(); return kind.Length > 0 ? new ItemName(kind, from.Id()) : throw SyncReader.Damaged(); }
            SyncMark Mark() { long d = from.Number(), count = from.Number(); return d < devices.Length && count > 0 && count <= MostCount ? new SyncMark(devices[d], count) : throw SyncReader.Damaged(); }
            SortedDictionary<SyncId, long> Counts() { var all = NoCounts(); foreach (var d in devices) if (from.Number() is var n && n > 0) all[d] = n <= MostCount ? n : throw SyncReader.Damaged(); return all; }
        }

        private SyncMark Next(SyncId device, long count) => count > MostCount ? throw new ArgumentException("Nobody could read that count again.") : count > HighestCount ? new SyncMark(device, count) : throw new ArgumentException("A step's count is above every count before it.");
        private IEnumerable<SyncStep> Step(SyncMark mark, IEnumerable<ItemName>? items) => items == null ? Together : Together.Concat(new[] { new SyncStep(mark, items.Concat(new[] { Name })) });
        private static PartValue Last(Part part) => part.Values[part.Values.Length - 1];
        private static bool Differs(Part part) => part.Values.Length > 1 && part.Values.Any(v => !v.SameAs(Last(part)));
        private static bool Has(IDictionary<SyncId, long> counts, SyncMark mark) => counts.TryGetValue(mark.Device, out long n) && n >= mark.Count;
        private static SortedDictionary<string, Part> NoParts() => new SortedDictionary<string, Part>(SyncBytes.ByName.Order);
        private static SortedDictionary<SyncId, long> NoCounts() => new SortedDictionary<SyncId, long>();
        private static SortedDictionary<string, Part> Copy(SortedDictionary<string, Part> parts) => new SortedDictionary<string, Part>(parts, SyncBytes.ByName.Order);
        private static SortedDictionary<SyncId, long> Copy(SortedDictionary<SyncId, long> counts) => new SortedDictionary<SyncId, long>(counts);
        private static SortedDictionary<SyncId, long> Joined(SortedDictionary<SyncId, long> a, SortedDictionary<SyncId, long> b)
        {
            var all = Copy(a);
            foreach (var n in b) if (!all.TryGetValue(n.Key, out long had) || had < n.Value) all[n.Key] = n.Value;
            return all;
        }
    }
}
