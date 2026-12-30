using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>A device on the list, with the name its owner sees.</summary>
    public sealed class SyncMember
    {
        internal SyncMember(DevicePublic keys, string name) { Keys = keys; Name = name; }
        public DevicePublic Keys { get; }
        public string Name { get; }
        public SyncId Id => Keys.Id;
    }

    /// <summary>
    /// Who belongs to a synced calendar or notepad. Every change is a new list that names the one before it and is signed by a
    /// device on that one, or by the recovery code. A device takes only the list that follows its own, so nobody can go back
    /// and start from an old one, where a removed device still belonged.
    /// </summary>
    public sealed class SyncList
    {
        /// <summary>How long a recovery code that was made without the old one waits, so that any device can stop it.</summary>
        public static readonly TimeSpan Wait = TimeSpan.FromDays(7);

        private readonly struct Wrapped
        {
            internal Wrapped(int key, SyncId reader, byte[] bytes) { Key = key; Reader = reader; Bytes = bytes; }
            internal readonly int Key; internal readonly SyncId Reader; internal readonly byte[] Bytes;
        }

        private readonly byte[] _before;
        private readonly Wrapped[] _wrapped;

        private SyncList(int number, byte[] before, IEnumerable<SyncMember> members, IEnumerable<(SyncId Id, string Name)> removed, DevicePublic recovery, DevicePublic? pending, DateTime? since, int key, IEnumerable<Wrapped> wrapped)
        {
            Number = number; _before = before; Recovery = recovery; Pending = pending; Since = pending == null ? null : since; Key = key;
            Members = members.OrderBy(m => m.Id).ToArray(); Removed = removed.OrderBy(r => r.Id).ToArray();
            _wrapped = wrapped.OrderBy(w => w.Reader).ToArray();
        }

        public int Number { get; }
        /// <summary>The SHA-256 of the list before this one.</summary>
        internal byte[] Before => _before;
        public IReadOnlyList<SyncMember> Members { get; }
        /// <summary>With their names, so the status page can say from whom something was left out.</summary>
        public IReadOnlyList<(SyncId Id, string Name)> Removed { get; }
        /// <summary>The sync key that everything new is encrypted with.</summary>
        public int Key { get; }
        internal DevicePublic Recovery { get; }
        /// <summary>The keys of a recovery code that was made without the old one, and doesn't count yet.</summary>
        internal DevicePublic? Pending { get; }
        /// <summary>When the list with the waiting code arrived. It isn't in the list's bytes, because whoever signs it could lie.</summary>
        public DateTime? Since { get; }
        /// <summary>Who signed the step to this list. Only known when it has just come in.</summary>
        internal SyncId? Author { get; private set; }
        /// <summary>For the status page: when the waiting code may count, or null if none waits.</summary>
        public DateTime? RecoveryChanges => Since + Wait;
        public bool RecoveryWaits => Pending != null;

        /// <summary>A device's keys if what it signs counts. For <c>SyncKeys.Open</c>.</summary>
        public DevicePublic? Find(SyncId device) => Members.FirstOrDefault(m => m.Id.Equals(device))?.Keys;
        public string? NameOf(SyncId device) => Members.FirstOrDefault(m => m.Id.Equals(device))?.Name ?? Removed.Where(r => r.Id.Equals(device)).Select(r => r.Name).FirstOrDefault();
        public bool HasRemoved(SyncId device) => Removed.Any(r => r.Id.Equals(device));

        public static SyncList First(DeviceKeys device, string name, DevicePublic recovery) =>
            new SyncList(1, new byte[32], new[] { new SyncMember(device.Public, Named(name)) }, Array.Empty<(SyncId, string)>(), recovery, null, null, 1, Array.Empty<Wrapped>());

        public SyncList With(DevicePublic device, string name) => Everyone().Contains(device.Id) ? throw new ArgumentException("That device was on the list before. It needs new keys.")
            : Next(Members.Concat(new[] { new SyncMember(device, Named(name)) }), Removed, Recovery, Pending, Key, Array.Empty<Wrapped>());

        /// <summary>
        /// Takes a device off, and makes a new sync key that all others and the recovery code can open. What the device signed
        /// doesn't count anymore, so every device that stays sends what it has under its own signature (<see cref="SyncBook"/>).
        /// </summary>
        public (SyncList List, SyncKeys Keys) Without(SyncId device, SyncKeys keys)
        {
            if (Find(device) == null || Members.Count == 1) throw new ArgumentException("That device isn't on the list, or it's the last one.");
            var newer = keys.WithNewKey(); var left = Members.Where(m => !m.Id.Equals(device)).ToArray();
            var wrapped = Readers(left, Recovery, Pending).Select(k => new Wrapped(newer.Newest, k.Id, newer.WrapFor(newer.Newest, k)));
            return (Next(left, Removed.Concat(new[] { (device, NameOf(device)!) }), Recovery, Pending, newer.Newest, wrapped), newer);
        }

        /// <summary>A new recovery code that counts at once. Only the old code's own signature makes this one valid.</summary>
        public SyncList WithRecovery(DevicePublic recovery) => Next(Members, Removed, recovery, null, Key, Array.Empty<Wrapped>());
        /// <summary>A new recovery code that waits, or null to stop the one that does.</summary>
        public SyncList WithPending(DevicePublic? recovery) => Next(Members, Removed, Recovery, recovery, Key, Array.Empty<Wrapped>());
        /// <summary>The code that waited counts from now on, and the one before is worth nothing.</summary>
        public SyncList WithPendingCounting() => WithRecovery(Pending ?? throw new InvalidOperationException("No recovery code is waiting."));

        private SyncList Next(IEnumerable<SyncMember> members, IEnumerable<(SyncId, string)> removed, DevicePublic recovery, DevicePublic? pending, int key, IEnumerable<Wrapped> wrapped) =>
            new SyncList(Number + 1, SyncCrypto.Sha256(ToBytes()), members, removed, recovery, pending, Since, key, wrapped);
        internal SyncList At(DateTime? since) => new SyncList(Number, _before, Members, Removed, Recovery, Pending, since, Key, _wrapped);
        private static IEnumerable<DevicePublic> Readers(IEnumerable<SyncMember> members, DevicePublic recovery, DevicePublic? pending) =>
            members.Select(m => m.Keys).Concat(new[] { recovery }).Concat(pending == null ? Array.Empty<DevicePublic>() : new[] { pending });
        private SyncId[] Everyone() => Readers(Members, Recovery, Pending).Select(k => k.Id).Concat(Removed.Select(r => r.Id)).ToArray();
        /// <summary>Whether that number was ever used here, also by a removed device or a recovery code. It can't be added then.</summary>
        internal bool Knows(SyncId id) => Everyone().Contains(id);
        internal static bool IsName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 100;
        private static string Named(string name) => !IsName(name) ? throw new ArgumentException("A device has a name of up to 100 characters.") : name;

        // For the tests: lists that nobody may accept.
        internal SyncList KeepingKey(int key) => new SyncList(Number, _before, Members, Removed, Recovery, Pending, Since, key, Array.Empty<Wrapped>());
        internal SyncList Forgetting() => Next(Members, Array.Empty<(SyncId, string)>(), Recovery, Pending, Key, Array.Empty<Wrapped>());
        internal SyncList Swapping(SyncId device, DevicePublic keys) => Next(Members.Select(m => m.Id.Equals(device) ? new SyncMember(keys, m.Name) : m), Removed, Recovery, Pending, Key, Array.Empty<Wrapped>());
        internal SyncList WithoutTelling(SyncId reader) => new SyncList(Number, _before, Members, Removed, Recovery, Pending, Since, Key, _wrapped.Where(w => !w.Reader.Equals(reader)));

        public byte[] ToBytes()
        {
            var to = new MemoryStream();
            to.WriteByte(1); to.Number(Number); to.Raw(_before);
            to.Number(Members.Count); foreach (var m in Members) { to.Raw(m.Keys.ToBytes()); to.Text(m.Name); }
            to.Number(Removed.Count); foreach (var r in Removed) { to.Raw(r.Id.ToBytes()); to.Text(r.Name); }
            to.Raw(Recovery.ToBytes()); to.Bytes(Pending?.ToBytes() ?? Array.Empty<byte>()); to.Number(Key);
            to.Number(_wrapped.Length); foreach (var w in _wrapped) { to.Number(w.Key); to.Raw(w.Reader.ToBytes()); to.Bytes(w.Bytes); }
            return to.ToArray();
        }

        public static SyncList Read(byte[] bytes)
        {
            var from = new SyncReader(bytes);
            if (from.One() is var format && format != 1) throw format == 0 ? SyncReader.Damaged() : new SyncFormatException("A newer version wrote this.", newer: true);
            int number = Small(); byte[] before = from.Raw(32);
            var members = new SyncMember[from.Many(129)]; for (int i = 0; i < members.Length; i++) members[i] = new SyncMember(DevicePublic.Read(from.Raw(128)), from.Text());
            var removed = new (SyncId Id, string Name)[from.Many(SyncId.Size + 1)]; for (int i = 0; i < removed.Length; i++) removed[i] = (from.Id(), from.Text());
            var recovery = DevicePublic.Read(from.Raw(128)); byte[] waits = from.Bytes(); var pending = waits.Length == 0 ? null : DevicePublic.Read(waits); int key = Small();
            var wrapped = new Wrapped[from.Many(18)]; for (int i = 0; i < wrapped.Length; i++) wrapped[i] = new Wrapped(Small(), from.Id(), from.Bytes());
            var list = new SyncList(number, before, members, removed, recovery, pending, null, key, wrapped); var all = list.Everyone();
            bool sound = members.Length > 0 && all.Distinct().Count() == all.Length;
            return sound && SyncBytes.Compare(list.ToBytes(), bytes) == 0 ? list : throw SyncReader.Damaged();   // one way to write it, as with items

            int Small() { long n = from.Number(); return n > 0 && n < int.MaxValue ? (int)n : throw SyncReader.Damaged(); }
        }

        /// <summary>For the others. It's encrypted with the key from before the change, which all of them have.</summary>
        public byte[] Seal(SyncKeys before, DeviceKeys author) => before.SealList(this, author);

        /// <summary>
        /// Takes the list that follows this one, and the new sync key if it brings one. Every device comes to the same answer, so
        /// where the steps lie in one order, the first good one counts and the others are left out.
        /// </summary>
        /// <param name="me">This device's keys, or the recovery code's.</param>
        /// <param name="arrived">When the server got it. For a folder, which has no clock of its own, now.</param>
        /// <param name="believes">A recovery code that waits takes a device's word that its 7 days are over. It's for nobody else, and <see cref="SyncLoop"/> says when.</param>
        /// <param name="anybody">Only whether it's right as the next one, also if this device isn't among those who get the key. The keys that come out are the ones from before then.</param>
        public SyncRefusal Open(byte[] sealedList, SyncKeys keys, DeviceKeys me, DateTime arrived, out SyncList? next, out SyncKeys? nextKeys, bool believes = false, bool anybody = false)
        {
            next = null; nextKeys = null;
            var refusal = keys.OpenList(sealedList, d => Find(d) ?? (Recovery.Id.Equals(d) ? Recovery : Pending?.Id.Equals(d) == true ? Pending : null), out var list, out var author);
            if (list != null && SyncBytes.Compare(list.ToBytes(), ToBytes()) == 0) return SyncRefusal.Known;
            if (refusal != SyncRefusal.None || list == null) return refusal;
            if (list.Number < Number) return SyncRefusal.Known;
            if (list.Number > Number + 1) return SyncRefusal.NotNext;
            if (list.Number == Number || SyncBytes.Compare(list._before, SyncCrypto.Sha256(ToBytes())) != 0) return SyncRefusal.Fork;

            // A code that waits can end its own wait, for the day when no device is left to do it, and nothing else.
            bool itself = Pending != null && author.Equals(Pending.Id);
            if (itself && SyncBytes.Compare(list.ToBytes(), WithPendingCounting().ToBytes()) != 0) return SyncRefusal.Damaged;

            var gone = Members.Where(m => list.Find(m.Id) == null).Select(m => m.Id).ToArray();
            if (Removed.Any(r => !list.HasRemoved(r.Id)) || gone.Any(g => !list.HasRemoved(g)) || list.Key != Key + (gone.Length > 0 ? 1 : 0)) return SyncRefusal.Damaged;
            // Nobody takes themselves off, because whoever does it knows the new key.
            if (gone.Contains(author) || Members.Any(m => list.Find(m.Id) is { } same && SyncBytes.Compare(same.ToBytes(), m.Keys.ToBytes()) != 0)) return SyncRefusal.Damaged;
            var readers = gone.Length == 0 ? Array.Empty<SyncId>() : Readers(list.Members, list.Recovery, list.Pending).Select(k => k.Id).OrderBy(i => i).ToArray();
            if (!list._wrapped.Select(w => w.Reader).SequenceEqual(readers) || list._wrapped.Any(w => w.Key != list.Key)) return SyncRefusal.Damaged;

            if (!Same(list.Recovery, Recovery) && !author.Equals(Recovery.Id))
            {
                // Without the old code, only the one that has waited long enough can take its place.
                if (!Same(list.Recovery, Pending) || list.Pending != null) return SyncRefusal.Damaged;
                if ((itself || !believes || !me.Id.Equals(Pending!.Id)) && (Since == null || arrived.ToUniversalTime() - Since < Wait)) return SyncRefusal.TooEarly;
            }

            var after = keys;
            if (gone.Length > 0 && !list.HasRemoved(me.Id) && !anybody)
            {
                byte[]? key = list._wrapped.Where(w => w.Reader.Equals(me.Id)).Select(w => keys.Unwrap(w.Key, w.Bytes, me)).FirstOrDefault();
                if (key == null) return SyncRefusal.Damaged;
                after = keys.With(list.Key, key);
            }
            next = list.At(Same(list.Pending, Pending) ? Since : arrived.ToUniversalTime()); next.Author = author; nextKeys = after;
            return SyncRefusal.None;
        }

        private static bool Same(DevicePublic? a, DevicePublic? b) => a == null || b == null ? a == b : SyncBytes.Compare(a.ToBytes(), b.ToBytes()) == 0;
    }
}
