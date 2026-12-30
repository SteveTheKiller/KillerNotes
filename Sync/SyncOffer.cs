using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.Sync
{
    /// <summary>
    /// Another calendar or notepad that one of this person's devices offers to this one. Nothing of it is here yet, and this
    /// device asks no server for it before somebody says yes (<see cref="SyncDesk.Take"/>).
    /// </summary>
    public sealed class SyncOffer
    {
        private const string Purpose = "killer-sync 1 offer";
        /// <summary>The first byte. An app from before folders passes over one that lies in a folder, because it couldn't take it.</summary>
        private const byte OnServer = 1, InFolder = 2;
        private SyncOffer(SyncId me, DeviceKeys keys, byte[] token, string device, string title, long items, DateTime until, SyncList list, SyncKeys sync, SyncWay way)
        {
            Way = way; Me = me; Keys = keys; Token = token; Device = device; Title = title; Items = items; Until = until; List = list; Sync = sync;
        }

        /// <summary>The device that offers it.</summary>
        public string Device { get; }
        /// <summary>What it's called there.</summary>
        public string Title { get; }
        /// <summary>How many appointments or notes it had when it was offered.</summary>
        public long Items { get; }
        /// <summary>When it ends by itself (UTC).</summary>
        public DateTime Until { get; }

        /// <summary>How the others there sync it. In a folder, somebody may have to say where that is on this device.</summary>
        public SyncWay Way { get; }

        /// <summary>Who this device is in the one that it came through, and in the new one.</summary>
        internal SyncId Me { get; }
        internal SyncId Id => Keys.Id;
        internal DeviceKeys Keys { get; }
        internal byte[] Token { get; }
        internal SyncList List { get; }
        internal SyncKeys Sync { get; }

        /// <summary>
        /// Everything that the asked device needs, for its spare keys alone. It travels in the calendar or notepad that both have,
        /// and the other devices there must not find out what's offered.
        /// </summary>
        internal static byte[] Seal(SyncId home, DevicePublic spare, string title, long items, DateTime until, SyncList list, SyncKeys keys, SyncWay way = SyncWay.Server)
        {
            byte[] once = SyncCrypto.MakePair(), mine = SyncCrypto.PublicOf(once), shared = SyncCrypto.Shared(once, spare.Receive, home.ToBytes()) ?? throw new ArgumentException("That isn't a device's key.");
            var to = new MemoryStream(); to.Text(title); to.Number(items); to.Number(until.Ticks); SyncCode.Welcome(to, list, keys, spare); SyncCrypto.Fill(to);
            return SyncCrypto.Lock(Key(shared, mine, spare), Also(home, spare.Id), new[] { way == SyncWay.Folder ? InFolder : OnServer }.Concat(mine).ToArray(), to.ToArray());
        }
        internal static SyncOffer? Open(SyncId home, SyncId me, DeviceKeys spare, byte[] token, string device, byte[] bytes)
        {
            if (bytes.Length < 65 || bytes[0] != OnServer && bytes[0] != InFolder) return null;
            byte[] once = SyncBytes.Cut(bytes, 1, 64);
            if (SyncCrypto.Shared(spare.Receiving, once, home.ToBytes()) is not { } shared || SyncCrypto.Unlock(Key(shared, once, spare.Public), Also(home, spare.Id), 65, bytes) is not { } plain) return null;
            try
            {
                var from = new SyncReader(plain); string title = from.Text(); long items = from.Number(), until = from.Number();
                return until <= DateTime.MaxValue.Ticks && SyncCode.Welcomed(from, spare, out var list, out var keys) && SyncCrypto.Filled(from) && list!.Find(spare.Id) != null
                    ? new SyncOffer(me, spare, token, device, title, items, new DateTime(until, DateTimeKind.Utc), list, keys!, bytes[0] == InFolder ? SyncWay.Folder : SyncWay.Server) : null;
            }
            catch (SyncFormatException) { return null; }
        }
        private static byte[] Key(byte[] shared, byte[] once, DevicePublic spare) { var info = new MemoryStream(); info.Text(Purpose); info.Raw(once); info.Raw(spare.Receive); return SyncCrypto.Expand(shared, info.ToArray(), 64); }
        private static byte[] Also(SyncId home, SyncId spare) { var to = new MemoryStream(); to.Text(Purpose); to.Raw(home.ToBytes()); to.Raw(spare.ToBytes()); return to.ToArray(); }

        /// <summary>What a device signs, each for one purpose and for one calendar or notepad.</summary>
        internal static byte[] Signed(string what, SyncId home, params byte[][] about) { var to = new MemoryStream(); to.Text("killer-sync 1 signed " + what); to.Raw(home.ToBytes()); foreach (var a in about) to.Raw(a); return to.ToArray(); }
    }

    /// <summary>A device from another calendar or notepad of this person, which can be offered this one without a code.</summary>
    public sealed class SyncKnown
    {
        internal SyncKnown(string name, string from, SyncId home, SyncId id) { Name = name; From = from; Home = home; Id = id; }
        public string Name { get; }
        /// <summary>The calendar or notepad that both have. It has to be open here once more, because the question goes out with it.</summary>
        public string From { get; }
        internal SyncId Home { get; }
        internal SyncId Id { get; }
    }

    /// <summary>
    /// A key set that this device keeps ready, so that one certain other device can offer it something. Each is good for one offer.
    /// The other device gets the public half, signed with the identity that it knows since both were paired.
    /// </summary>
    internal sealed class SyncSpare
    {
        internal const int Size = 2 * SyncCrypto.PublicSize + 32, Said = Size + 64;
        private SyncSpare(SyncId who, DeviceKeys keys, byte[] token, byte[] signature) { For = who; Keys = keys; Token = token; Signature = signature; }
        /// <summary>Somebody said yes with it. It stays until the other device can hear that, and is never used again, also if sync goes off again in the new one.</summary>
        internal bool Used { get; set; }
        internal SyncId For { get; }
        internal DeviceKeys Keys { get; }
        internal byte[] Token { get; }
        private byte[] Signature { get; }
        /// <summary>What the other device gets to know.</summary>
        internal byte[] Public => Half(Keys, Token).Concat(Signature).ToArray();
        private static byte[] Half(DeviceKeys keys, byte[] token) => keys.Public.ToBytes().Concat(SyncCode.PassOf(token)).ToArray();

        internal static SyncSpare Make(SyncId home, SyncId who, DeviceKeys me)
        {
            var keys = DeviceKeys.Make(); byte[] token = SyncCrypto.Random(32); return new SyncSpare(who, keys, token, SyncCrypto.Sign(me.Signing, SyncOffer.Signed("spare", home, who.ToBytes(), Half(keys, token))));
        }
        /// <summary>Those that the other device has really signed for this one. Anybody else who writes there can sign only with an identity of their own.</summary>
        internal static List<byte[]> Check(SyncId home, SyncId me, DevicePublic by, byte[] said)
        {
            var good = new List<byte[]>(); if (said.Length % Said != 0 || said.Length > 100 * Said) return good;
            for (int at = 0; at < said.Length; at += Said)
            {
                byte[] half = SyncBytes.Cut(said, at, Size); if (!SyncCrypto.Signed(by.Sign, SyncOffer.Signed("spare", home, me.ToBytes(), half), SyncBytes.Cut(said, at + Size, 64))) continue;
                try { DevicePublic.Read(SyncBytes.Cut(half, 0, 2 * SyncCrypto.PublicSize)); good.Add(half); } catch (SyncFormatException) { }
            }
            return good;
        }

        // ---- all of them for one calendar or notepad, as one secret ----

        internal static string NameOf(SyncId me) => SyncBytes.ToHex(SyncBytes.Cut(SyncCrypto.Sha256(SyncBytes.Utf8.GetBytes("killer-sync 1 spares").Concat(me.ToBytes()).ToArray()), 0, 16));
        internal static List<SyncSpare> Load(ISyncSecrets secrets, SyncId me)
        {
            var all = new List<SyncSpare>(); if (secrets.Load(NameOf(me)) is not { } bytes) return all;
            try { var from = new SyncReader(bytes); if (from.One() != 2) return all; while (from.Left > 0) all.Add(new SyncSpare(from.Id(), DeviceKeys.Read(from.Raw(2 * SyncCrypto.PairSize)), from.Raw(32), from.Raw(64)) { Used = from.One() == 1 }); return all; }
            catch (SyncFormatException) { return new List<SyncSpare>(); }
        }
        /// <summary>Null if they're there and can't be read. Then no new ones are made, because nobody could keep them.</summary>
        internal static List<SyncSpare>? Readable(ISyncSecrets secrets, SyncId me) { try { return Load(secrets, me); } catch (SyncSecretsException) { return null; } }
        internal static void Save(ISyncSecrets secrets, SyncId me, List<SyncSpare> all)
        {
            var to = new MemoryStream(); to.WriteByte(2); foreach (var s in all) { to.Raw(s.For.ToBytes()); to.Raw(s.Keys.ToBytes()); to.Raw(s.Token); to.Raw(s.Signature); to.WriteByte(s.Used ? (byte)1 : (byte)0); }
            secrets.Save(NameOf(me), all.Count > 0 ? to.ToArray() : null);
        }
        internal static void Forget(ISyncSecrets secrets, SyncId me) => secrets.Save(NameOf(me), null);
        /// <summary>Somebody said no with it, so it's gone for good.</summary>
        internal static void Spend(ISyncSecrets secrets, SyncId me, SyncId spare) { lock (secrets) { if (Readable(secrets, me) is { } all && all.RemoveAll(s => s.Keys.Id.Equals(spare)) > 0) Save(secrets, me, all); } }
        internal static void Use(ISyncSecrets secrets, SyncId me, SyncId spare) { lock (secrets) { if (Readable(secrets, me) is { } all && all.FirstOrDefault(s => s.Keys.Id.Equals(spare)) is { Used: false } one) { one.Used = true; Save(secrets, me, all); } } }
    }

    /// <summary>
    /// The devices that this one knows from all its calendars or notepads, and what it has offered to them. Only one file is open
    /// at a time, so this lies beside them, with the other secrets.
    /// </summary>
    internal sealed class SyncPeople
    {
        internal enum Step : byte
        {
            /// <summary>Somebody wants it, and nobody outside knows yet.</summary>
            Wanted = 1,
            /// <summary>It's on the new one's list, and the offer can go out.</summary>
            Ready = 2,
            /// <summary>It said yes and has synced. From now on this only says that both are the same device.</summary>
            Taken = 3,
            /// <summary>Nothing came of it, or the device lost what both had, so it comes off the new one's list too.</summary>
            Over = 4,
        }
        internal sealed class Person { internal SyncId Id; internal string Name = ""; internal List<byte[]> Spares = new List<byte[]>(); }
        /// <summary>One calendar or notepad, who this device is in it, and the others there.</summary>
        internal sealed class Place { internal SyncId Copy, Me; internal string File = "", Title = ""; internal List<Person> People = new List<Person>(); }
        internal sealed class Asked
        {
            /// <summary>What's offered, and who this device is there.</summary>
            internal SyncId Into, Me; internal string Title = "";
            /// <summary>What both have, and who is asked.</summary>
            internal SyncId From, Whom; internal string Name = "";
            internal byte[] Spare = Array.Empty<byte>(); internal DateTime Until; internal Step Step = Step.Wanted;
            /// <summary>How the server knows the new one, this device there, and the asked one. For locking it out at once, while the new one may be closed or locked.</summary>
            internal byte[] Numbers = Array.Empty<byte>();
            internal byte[] Sealed = Array.Empty<byte>();
            /// <summary>It lies in what both have. / The server has locked it out. / It isn't on the new one's list.</summary>
            internal bool Said, Shut, Out;
            internal DevicePublic Device => new DevicePublic(SyncBytes.Cut(Spare, 0, 64), SyncBytes.Cut(Spare, 64, 64));
            internal byte[] Pass => SyncBytes.Cut(Spare, 128, 32);
            internal SyncId Id => Device.Id;
            internal bool Waits => Step is Step.Wanted or Step.Ready;
            internal void End() { Step = Step.Over; Sealed = Array.Empty<byte>(); }
        }

        internal readonly List<Place> Places = new List<Place>(); internal readonly List<Asked> All = new List<Asked>();
        internal static readonly string Name = SyncBytes.ToHex(SyncBytes.Cut(SyncCrypto.Sha256(SyncBytes.Utf8.GetBytes("killer-sync 1 others")), 0, 16));

        /// <summary>If it can't be read, nobody is known here for now, and nothing writes over it. Whatever it's about can wait, and the open file can't.</summary>
        internal static SyncPeople Load(ISyncSecrets secrets) { try { return Read(secrets.Load(Name)); } catch (SyncSecretsException) { return new SyncPeople(); } }
        internal static void ForgetUnreadable(ISyncSecrets secrets) { lock (secrets) try { secrets.Load(Name); } catch (SyncSecretsException) { secrets.Save(Name, null); } }
        private static SyncPeople Read(byte[]? bytes)
        {
            var all = new SyncPeople(); if (bytes == null) return all;
            try
            {
                var from = new SyncReader(bytes); if (from.One() != 1) return all;
                for (int n = from.Many(2); n > 0; n--)
                {
                    var place = new Place { Copy = from.Id(), Me = from.Id(), File = from.Text(), Title = from.Text() }; all.Places.Add(place);
                    for (int m = from.Many(2); m > 0; m--) { var person = new Person { Id = from.Id(), Name = from.Text() }; place.People.Add(person); for (int s = from.Many(SyncSpare.Size); s > 0; s--) person.Spares.Add(from.Raw(SyncSpare.Size)); }
                }
                for (int n = from.Many(2); n > 0; n--)
                    all.All.Add(new Asked
                    {
                        Into = from.Id(), Me = from.Id(), Title = from.Text(), From = from.Id(), Whom = from.Id(), Name = from.Text(), Spare = from.Raw(SyncSpare.Size), Until = new DateTime(from.Number(), DateTimeKind.Utc), Step = (Step)from.One(),
                        Numbers = from.Bytes(), Sealed = from.Bytes(), Said = from.One() == 1, Shut = from.One() == 1, Out = from.One() == 1,
                    });
                return all;
            }
            catch (SyncFormatException) { return new SyncPeople(); }
        }
        private byte[]? ToBytes()
        {
            if (Places.Count == 0 && All.Count == 0) return null;
            var to = new MemoryStream(); to.WriteByte(1); to.Number(Places.Count);
            foreach (var p in Places)
            {
                to.Raw(p.Copy.ToBytes()); to.Raw(p.Me.ToBytes()); to.Text(p.File); to.Text(p.Title); to.Number(p.People.Count);
                foreach (var m in p.People) { to.Raw(m.Id.ToBytes()); to.Text(m.Name); to.Number(m.Spares.Count); foreach (var s in m.Spares) to.Raw(s); }
            }
            to.Number(All.Count);
            foreach (var a in All)
            {
                foreach (var id in new[] { a.Into, a.Me }) to.Raw(id.ToBytes()); to.Text(a.Title); foreach (var id in new[] { a.From, a.Whom }) to.Raw(id.ToBytes()); to.Text(a.Name); to.Raw(a.Spare); to.Number(a.Until.Ticks); to.WriteByte((byte)a.Step);
                to.Bytes(a.Numbers); to.Bytes(a.Sealed); foreach (bool b in new[] { a.Said, a.Shut, a.Out }) to.WriteByte(b ? (byte)1 : (byte)0);
            }
            return to.ToArray();
        }

        /// <summary>Reads it, changes it and saves it if anything is different, while nobody else does.</summary>
        internal static T Change<T>(ISyncSecrets secrets, Func<SyncPeople, T> work)
        {
            lock (secrets)
            {
                byte[]? was; try { was = secrets.Load(Name); } catch (SyncSecretsException) { return work(new SyncPeople()); }
                var all = Read(was); var answer = work(all); byte[]? now = all.ToBytes();
                if (was == null || now == null ? was != now : SyncBytes.Compare(was, now) != 0) secrets.Save(Name, now);
                return answer;
            }
        }

        /// <summary>This device isn't on that one anymore, because sync was turned off there or somebody has removed it.</summary>
        internal bool Left(ISyncSecrets secrets, SyncId copy) => Places.All(p => !p.Copy.Equals(copy) || SyncSelf.IsGone(secrets, p.Me));
        /// <summary>One device has another number in each calendar or notepad. This is the first one, as far as it's known here.</summary>
        internal (SyncId Copy, SyncId Id) First(SyncId copy, SyncId id)
        {
            for (int i = 0; i <= All.Count && All.FirstOrDefault(a => a.Step != Step.Over && a.Into.Equals(copy) && a.Id.Equals(id)) is { } a; i++) (copy, id) = (a.From, a.Whom);
            return (copy, id);
        }
    }

    // A second calendar or notepad for a device that is paired already.
    //
    // Every device keeps a few spare key sets ready for each other one, in what both have. Whoever offers something puts one of
    // them on the list of the new calendar or notepad, as in pairing, and leaves the question where both can read it. A yes makes
    // the asked device use that set. After a no, after 30 days, or if it loses what both had, it comes off the new list like any
    // device that's removed, and the others get a new key.
    //
    // Only the new one's own list and items know for sure whether somebody has come in there. So the 30 days take the question
    // back where both can read it, and whoever is on the new list comes off it only when that one is open here and nobody has come.
    public sealed partial class SyncLoop
    {
        /// <summary>One item for each offer. Its number comes from the spare keys, so the asked device finds it. Deleted means that it's over.</summary>
        private const string OneOffer = Own + " offer";
        /// <summary>Before the device that they're for, in this device's own item.</summary>
        private const string SpareStart = "spare:";
        /// <summary>How many are ready for each other device. Making one takes a few thousandths of a second.</summary>
        internal int Spares { get; set; } = 4;
        /// <summary>For how long somebody can say yes.</summary>
        internal static readonly TimeSpan OfferTime = TimeSpan.FromDays(30);

        private ISyncSecrets _secrets = null!; private Func<string, bool> _isThere = _ => true; private SyncId _copy;
        /// <summary>What people call this calendar or notepad.</summary>
        internal string Title { get; set; } = "";
        /// <summary>Whether this app can take in another one. Without it, nobody can offer this device anything.</summary>
        internal bool TakesOffers { get; set; }

        private volatile SyncOffer[] _offers = Array.Empty<SyncOffer>();
        /// <summary>From this device's own offers, for the status: until when somebody can answer, where the question still waits, and what else a device would lose.</summary>
        private Dictionary<SyncId, (DateTime Until, string? Waits)> _asked = new Dictionary<SyncId, (DateTime, string?)>(); private Dictionary<SyncId, string[]> _also = new Dictionary<SyncId, string[]>();
        /// <summary>How the server lets those in that haven't said yes yet, in case that it loses everything meanwhile.</summary>
        private Dictionary<SyncId, byte[]> _passes = new Dictionary<SyncId, byte[]>();
        /// <summary>What each device said about its spares the last time, and what of it was good. Checking takes a while.</summary>
        private readonly Dictionary<SyncId, (byte[] Said, List<byte[]> Good)> _checked = new Dictionary<SyncId, (byte[], List<byte[]>)>();

        private static bool CanOffer(Road road) => road.Place is ISyncServer || road.Place is SyncFolder && road.Way == SyncWay.Folder;
        private static ItemName OfferOf(SyncId spare) => new ItemName(OneOffer, SyncId.From(SyncBytes.Cut(SyncCrypto.Sha256(SyncBytes.Utf8.GetBytes("killer-sync 1 offer").Concat(spare.ToBytes()).ToArray()), 0, SyncId.Size)));

        // ---- what a person does ----

        /// <summary>Who could be asked: the devices of the other calendars or notepads here that aren't on this one.</summary>
        /// <returns>Null if the calendar or notepad is closed or locked.</returns>
        public async Task<IReadOnlyList<SyncKnown>?> Known(CancellationToken stop)
        {
            HashSet<string> names; bool can = false;
            // A device that's on it with a code of its own can't be told from another one with the same name, and asking it again would be odd.
            try { names = await In(b => { can = Elsewhere(b) == null && _roads.Any(CanOffer) && !Halted; return new HashSet<string>(b.List.Members.Select(m => m.Name), StringComparer.Ordinal); }, stop).ConfigureAwait(false); } catch (ClosedException) { return null; }
            if (!can) return Array.Empty<SyncKnown>();
            lock (_secrets)
            {
                var all = SyncPeople.Load(_secrets); var asked = new HashSet<(SyncId, SyncId)>(all.All.Where(a => a.Into.Equals(_copy) && a.Step != SyncPeople.Step.Over).Select(a => all.First(a.From, a.Whom)));
                return all.Places.Where(p => !p.Copy.Equals(_copy) && _isThere(p.File) && SyncSelf.Readable(_secrets, p.Me) != null).SelectMany(p => p.People.Where(m => m.Spares.Count > 0 && !names.Contains(m.Name)).Select(m => (First: all.First(p.Copy, m.Id), Known: new SyncKnown(m.Name, p.Title, p.Copy, m.Id))))
                    .Where(k => !asked.Contains(k.First)).GroupBy(k => k.First).Select(k => k.First().Known).OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(k => k.From, StringComparer.CurrentCultureIgnoreCase).ToArray();
            }
        }

        /// <summary>Asks one of them. The next <see cref="Pass"/> puts it on the list, and the question goes out as soon as the one that both have is open here.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> Offer(SyncKnown device, CancellationToken stop)
        {
            try { await In(b => { Here(b); Decided(); return 0; }, stop).ConfigureAwait(false); } catch (ClosedException) { return false; }
            SyncPeople.Change(_secrets, all =>
            {
                var spares = all.Places.Where(p => p.Copy.Equals(device.Home)).SelectMany(p => p.People).FirstOrDefault(m => m.Id.Equals(device.Id))?.Spares;
                if (spares == null || spares.Count == 0) throw new InvalidOperationException("That device can't be asked anymore.");
                all.All.Add(new SyncPeople.Asked { Into = _copy, Me = _me.Keys.Id, Title = Title, From = device.Home, Whom = device.Id, Name = device.Name, Spare = spares[0], Until = Now() + OfferTime }); spares.RemoveAt(0);
                return 0;
            });
            return true;
        }

        /// <summary>
        /// Somebody said yes on this device. The file is a new one, and it's in sync with the others from now on. It never takes
        /// the same offer twice, because two files with one device's keys would write over each other.
        /// </summary>
        /// <returns>False if the calendar or notepad is closed or locked, or if the offer was taken already.</returns>
        internal static async Task<bool> Take(ISyncApp app, ISyncSecrets secrets, string file, SyncOffer offer, Func<string, bool> isThere, CancellationToken stop, string? folder = null)
        {
            if (offer.Way == SyncWay.Folder != (folder != null)) throw new ArgumentException("It lies somewhere else.");
            if (Taken(secrets, offer.Id) != false || SyncSpare.Readable(secrets, offer.Me)?.Any(s => !s.Used && s.Keys.Id.Equals(offer.Id)) != true) return false;
            // The file is named last. If the app ends before that, the offer is still there. And if somebody says yes to it once
            // more, the first file counts as a copy of the second one and doesn't sync.
            var me = SyncSelf.With(secrets, offer.Keys, offer.Token, "", folder);
            if (!await Begin(app, me, offer.List, offer.Sync, offer.Way, stop, ask: true, isThere: isThere).ConfigureAwait(false)) { me.Forget(); return false; }
            me.Moved(file); SyncSpare.Use(secrets, offer.Me, offer.Id); return true;
        }
        /// <summary>Null if nobody can tell, because the keys are there and can't be read.</summary>
        private static bool? Taken(ISyncSecrets secrets, SyncId spare) => SyncSelf.Readable(secrets, spare) is { } it ? it.File.Length > 0 : SyncSelf.IsGone(secrets, spare) ? false : null;

        /// <summary>Somebody said no.</summary>
        /// <returns>False if the calendar or notepad is closed or locked.</returns>
        public async Task<bool> Refuse(SyncOffer offer, CancellationToken stop)
        {
            var no = No(offer.Keys);
            try { await In(b => { if (_app.Store.Get(no.Name)?.State is { Deleted: false }) b.Change(new[] { no }); _wrote = true; return 0; }, stop).ConfigureAwait(false); }
            catch (ClosedException) { return false; }
            SyncSpare.Spend(_secrets, _me.Keys.Id, offer.Id); _offers = _offers.Where(o => !o.Id.Equals(offer.Id)).ToArray(); return true;
        }
        private ItemChange No(DeviceKeys spare) => Says("no", spare);
        private ItemChange Says(string answer, DeviceKeys spare) => ItemChange.Write(OfferOf(spare.Id), Last("answer", SyncCrypto.Sign(spare.Signing, SyncOffer.Signed(answer, _copy, spare.Id.ToBytes()))));

        // ---- in the calendar or notepad that's offered ----

        private bool IsHere(SyncId device) => _app.Store.Get(new ItemName(OnePass, device))?.Full.Deleted == false;

        /// <summary>Puts whoever is asked on the list, and takes off again where nothing came of it.</summary>
        /// <returns>Whether the list changed, or has to.</returns>
        private async Task<bool> Give(Road by, CancellationToken stop)
        {
            if (!CanOffer(by)) return false;
            bool changed = false; var asked = SyncPeople.Change(_secrets, all => { Tidy(all); return all.All.Where(a => a.Into.Equals(_copy)).ToArray(); });
            foreach (var a in asked)
            {
                var id = a.Id; var (known, on, here) = await In(b => (b.List.Knows(id), b.List.Find(id) != null, IsHere(id)), stop).ConfigureAwait(false);
                if (a.Step == SyncPeople.Step.Ready && here) { Mark(a, n => { n.Step = SyncPeople.Step.Taken; n.Sealed = Array.Empty<byte>(); }); continue; }
                if (known && !on && a.Step != SyncPeople.Step.Over || a.Waits && Now() >= a.Until) Mark(a, n => n.End());
                if (a.Step == SyncPeople.Step.Over)
                {
                    if (!on) { if (!a.Out) Mark(a, n => n.Out = true); }
                    else changed |= await In(b => { if (_app.Store.GetNote(LeavesNote + id) != null) return false; _app.Store.PutNote(LeavesNote + id, new byte[] { 1 }); return true; }, stop).ConfigureAwait(false);
                }
                if (a.Step != SyncPeople.Step.Wanted) continue;
                changed |= await Step(by, b => !b.List.Knows(id) ? b.Add(a.Device, a.Name) : null, stop).ConfigureAwait(false); if (Halted) return true;
                // The same order as in pairing: the step, the way in, and only then everything that's needed for it.
                byte[]? door = await In(b => b.List.Find(id) == null ? null : b.Keys.NumberOfCopy.Concat(b.Keys.NumberOfDevice(_me.Keys.Id)).Concat(b.Keys.NumberOfDevice(id)).ToArray(), stop).ConfigureAwait(false); if (door == null) continue;
                await by.Place.Admit(SyncBytes.Cut(door, 64, 32), a.Pass, stop).ConfigureAwait(false);
                byte[] offer = await In(b => SyncOffer.Seal(a.From, a.Device, Title, _app.Store.All().Count(e => e.State != null && Counts(e.State)), a.Until, b.List, b.Keys, by.Way), stop).ConfigureAwait(false);
                Mark(a, n => { n.Step = SyncPeople.Step.Ready; n.Numbers = door; n.Sealed = offer; n.Title = Title; });
            }
            return changed;
        }
        /// <summary>For the one that's saved, and for this one here.</summary>
        private void Mark(SyncPeople.Asked mine, Action<SyncPeople.Asked> what) { SyncPeople.Change(_secrets, all => { foreach (var a in all.All.Where(a => a.Id.Equals(mine.Id))) what(a); return 0; }); what(mine); }

        /// <summary>What sync was turned off for, here or by another device, has no say anymore.</summary>
        private void Tidy(SyncPeople all)
        {
            foreach (var a in all.All)
            {
                if (SyncSelf.IsGone(_secrets, a.Me)) { a.End(); a.Out = true; }
                if (a.Waits && all.Left(_secrets, a.From)) a.End();
            }
            // Whoever loses one also loses what was offered through that one.
            while (all.All.FirstOrDefault(a => a.Step != SyncPeople.Step.Over && all.All.Any(o => o.Step == SyncPeople.Step.Over && o.Into.Equals(a.From) && o.Id.Equals(a.Whom))) is { } next) next.End();
            all.All.RemoveAll(a => (a.Step == SyncPeople.Step.Taken || a.Out) && all.Left(_secrets, a.From)); all.Places.RemoveAll(p => SyncSelf.IsGone(_secrets, p.Me));
        }

        // ---- in the one that both have ----

        /// <summary>
        /// Everything about offers that needs only the items here: this device's spares for the others, theirs for this one, the
        /// questions in both directions, and the answers.
        /// </summary>
        /// <returns>Whether something has to be sent.</returns>
        private async Task<bool> Meet(CancellationToken stop)
        {
            var asked = SyncPeople.Load(_secrets).All.Where(a => a.From.Equals(_copy)).Select(a => a.Id).ToArray(); var mySpares = TakesOffers ? SyncSpare.Readable(_secrets, _me.Keys.Id) : null; var spares = mySpares ?? new List<SyncSpare>();
            var members = new List<(SyncMember Who, byte[] Said)>(); var items = new Dictionary<SyncId, SyncItem>(); string mine = SpareStart + _me.Keys.Id;
            await In(b =>
            {
                members.Clear(); items.Clear(); var leaving = Leaving();
                foreach (var m in b.List.Members) if (!m.Id.Equals(_me.Keys.Id) && !leaving.Contains(m.Id)) members.Add((m, _app.Store.Get(new ItemName(OnePass, m.Id))?.Full.Shown(mine)?.Here ?? Array.Empty<byte>()));
                foreach (var id in asked.Concat(spares.Select(s => s.Keys.Id))) if (_app.Store.Get(OfferOf(id))?.Full is { } item) items[id] = item;
                return 0;
            }, stop).ConfigureAwait(false);

            var changes = new List<ItemChange>(); var people = SyncPeople.Change(_secrets, all => { Tidy(all); Ask(all, members, items, changes); Tidy(all); return all; }); var ready = mySpares != null ? Listen(members, items, changes) : null;
            foreach (var a in people.All.Where(a => a.Step == SyncPeople.Step.Over)) await ShutOut(a, stop).ConfigureAwait(false);
            Say(people);
            return await In(b =>
            {
                var me = new ItemName(OnePass, _me.Keys.Id); var state = _app.Store.Get(me)?.State;
                if (ready != null && state != null)
                {
                    foreach (string part in state.Parts) if (part.StartsWith(SpareStart, StringComparison.Ordinal) && !ready.ContainsKey(part)) ready[part] = null;
                    var says = ready.Select(r => Last(r.Key, r.Value)).Where(p => !(state.Shown(p.Name) ?? PartValue.None).SameAs(p.Value)).ToArray(); if (says.Length > 0) changes.Add(ItemChange.Write(me, says));
                }
                foreach (var c in changes) { b.Change(new[] { c }); _wrote = true; }
                return changes.Count > 0;
            }, stop).ConfigureAwait(false);
        }
        private static PartChange Last(string part, byte[]? value) => new PartChange(part, PartType.Last, value == null ? PartValue.None : PartValue.Of(value));

        /// <summary>What this device offers to the others.</summary>
        private void Ask(SyncPeople all, List<(SyncMember Who, byte[] Said)> members, Dictionary<SyncId, SyncItem> items, List<ItemChange> changes)
        {
            var people = members.Select(m => (m.Who, Good: Good(m.Who, m.Said))).ToArray();
            foreach (var a in all.All.Where(a => a.From.Equals(_copy)).ToArray())
            {
                items.TryGetValue(a.Id, out var item); bool there = item is { Deleted: false }; var whom = people.Where(p => p.Who.Id.Equals(a.Whom)).ToArray();
                bool late = Now() >= a.Until;
                if (a.Step == SyncPeople.Step.Ready && Said("yes", a, item)) { a.Step = SyncPeople.Step.Taken; a.Sealed = Array.Empty<byte>(); }
                if (whom.Length == 0 && a.Step != SyncPeople.Step.Over || a.Waits && Said("no", a, item) || a.Step == SyncPeople.Step.Wanted && late) a.End();
                a.Said = item != null && a.Waits;
                var name = OfferOf(a.Id);
                // Maybe somebody has come in, and that's only to be seen in the new one. So the date takes back the question, and Give decides about the rest.
                if (a.Step == SyncPeople.Step.Ready && late) { if (there) changes.Add(ItemChange.Delete(name)); }
                else if (a.Step == SyncPeople.Step.Ready && item == null) { changes.Add(ItemChange.Write(name, Last("offer", SyncCrypto.Sign(_me.Keys.Signing, SyncOffer.Signed("offer", _copy, a.Id.ToBytes(), a.Sealed)).Concat(a.Sealed).ToArray()))); a.Said = true; }
                if (a.Waits) continue;
                // The asked device makes a new spare as soon as it sees that this one is gone, also if it never saw the question.
                if (item == null) changes.Add(ItemChange.Write(name, Last("offer", new byte[1])));
                if (item == null || there) changes.Add(ItemChange.Delete(name));
                else if (a.Out && !whom.Any(p => p.Good.Any(s => SyncBytes.Compare(s, a.Spare) == 0))) all.All.Remove(a);
            }
            var here = all.Places.FirstOrDefault(p => p.Copy.Equals(_copy)); if (here == null) { if (people.All(p => p.Good.Count == 0)) return; all.Places.Add(here = new SyncPeople.Place { Copy = _copy }); }
            (here.Me, here.File, here.Title) = (_me.Keys.Id, _me.File, Title);
            here.People = people.Select(p => new SyncPeople.Person { Id = p.Who.Id, Name = p.Who.Name, Spares = p.Good.Where(s => all.All.All(a => SyncBytes.Compare(a.Spare, s) != 0)).ToList() }).ToList();
        }
        private List<byte[]> Good(SyncMember who, byte[] said)
        {
            if (_checked.TryGetValue(who.Id, out var last) && SyncBytes.Compare(last.Said, said) == 0) return last.Good;
            var good = SyncSpare.Check(_copy, _me.Keys.Id, who.Keys, said); _checked[who.Id] = (said, good); return good;
        }
        /// <summary>Only whoever has the spare's private half can answer.</summary>
        private bool Said(string answer, SyncPeople.Asked a, SyncItem? item) => item?.Shown("answer")?.Here is { Length: 64 } said && SyncCrypto.Signed(a.Device.Sign, SyncOffer.Signed(answer, _copy, a.Id.ToBytes()), said);

        /// <summary>What the others offer to this device, and enough spares for each of them.</summary>
        /// <returns>What this device's own item has to say about its spares.</returns>
        private Dictionary<string, byte[]?> Listen(List<(SyncMember Who, byte[] Said)> members, Dictionary<SyncId, SyncItem> items, List<ItemChange> changes)
        {
            var offers = new List<SyncOffer>(); var ready = new Dictionary<SyncId, List<SyncSpare>>();
            lock (_secrets)
            {
                var all = SyncSpare.Load(_secrets, _me.Keys.Id); bool save = false;
                foreach (var s in all.ToArray())
                {
                    var by = members.Where(m => m.Who.Id.Equals(s.For)).Select(m => m.Who).FirstOrDefault(); items.TryGetValue(s.Keys.Id, out var item); bool gone = by == null || item is { Deleted: true };
                    if (!gone && item?.Shown("offer")?.Here is { Length: > 64 } said && SyncBytes.Cut(said, 64, said.Length - 64) is var bytes && SyncCrypto.Signed(by!.Keys.Sign, SyncOffer.Signed("offer", _copy, s.Keys.Id.ToBytes(), bytes), SyncBytes.Cut(said, 0, 64)))
                    {
                        var taken = Taken(_secrets, s.Keys.Id);
                        if (item.Shown("answer")?.Here != null) gone = true;
                        // The other device hears of the yes here too, for the day when it ends its questions without the new one at hand. The spare goes once that's written.
                        else if (s.Used || taken == true) { if (!s.Used) { s.Used = save = true; } changes.Add(Says("yes", s.Keys)); continue; }
                        else if (taken == null) continue;
                        else if (SyncOffer.Open(_copy, _me.Keys.Id, s.Keys, s.Token, by.Name, bytes) is not { } offer || Now() >= offer.Until) continue;
                        // Two others can offer the same one before they hear of each other. This device says no by itself to one that it has already.
                        else if (SyncPeople.Load(_secrets).Places.Any(p => p.Copy.Equals(offer.Sync.Copy) && _isThere(p.File) && SyncSelf.Readable(_secrets, p.Me) != null)) { changes.Add(No(s.Keys)); continue; }
                        else { offers.Add(offer); continue; }
                    }
                    if (gone) { all.Remove(s); save = true; if (!s.Used && Taken(_secrets, s.Keys.Id) == false) SyncSelf.Readable(_secrets, s.Keys.Id)?.Forget(); continue; }
                    if (s.Used) continue;
                    if (!ready.TryGetValue(s.For, out var some)) ready[s.For] = some = new List<SyncSpare>(); some.Add(s);
                }
                foreach (var (who, _) in members)
                {
                    if (!ready.TryGetValue(who.Id, out var some)) ready[who.Id] = some = new List<SyncSpare>();
                    while (some.Count < Spares) { var one = SyncSpare.Make(_copy, who.Id, _me.Keys); some.Add(one); all.Add(one); save = true; }
                }
                if (save) SyncSpare.Save(_secrets, _me.Keys.Id, all);   // before anybody hears of them
            }
            _offers = offers.ToArray(); return ready.ToDictionary(r => SpareStart + r.Key, r => (byte[]?)r.Value.SelectMany(s => s.Public).ToArray(), StringComparer.Ordinal);
        }

        /// <summary>For the status.</summary>
        private void Say(SyncPeople all)
        {
            var mine = all.All.Where(a => a.Into.Equals(_copy) && a.Waits).ToArray();
            _asked = mine.ToDictionary(a => a.Id, a => (a.Until, a.Said ? null : all.Places.Where(p => p.Copy.Equals(a.From)).Select(p => p.Title).FirstOrDefault())); _passes = mine.ToDictionary(a => a.Id, a => a.Pass);
            _also = all.All.Where(a => a.From.Equals(_copy) && a.Step != SyncPeople.Step.Over).Select(a => a.Whom).Distinct().ToDictionary(d => d, d => Through(_copy, d).Distinct().OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToArray());
            IEnumerable<string> Through(SyncId copy, SyncId device) => all.All.Where(a => a.From.Equals(copy) && a.Whom.Equals(device) && a.Step != SyncPeople.Step.Over).SelectMany(a => new[] { a.Title }.Concat(Through(a.Into, a.Id)));
        }

        /// <summary>At once, because the new one may be closed or locked here. It comes off its list, and the others get a new key, when that's open.</summary>
        private async Task ShutOut(SyncPeople.Asked a, CancellationToken stop)
        {
            if (a.Out || a.Shut || a.Numbers.Length != 96 || SyncSelf.Readable(_secrets, a.Me) is not { } me) return;
            // A folder lets everybody in, so there's nothing to lock. The new key does it.
            var ways = me.Folder != null ? Array.Empty<ISyncPlace>() : (Folder == null ? _ways : _server)(new SyncDoor(SyncBytes.Cut(a.Numbers, 0, 32), SyncBytes.Cut(a.Numbers, 32, 32), me.Token)).ToArray(); bool done = true;
            foreach (var way in ways) { try { await way.LockOut(SyncBytes.Cut(a.Numbers, 64, 32), stop).ConfigureAwait(false); } catch (SyncPlaceException) { done = false; } finally { (way as IDisposable)?.Dispose(); } }
            if (done) Mark(a, n => n.Shut = true);
        }

        /// <summary>This device doesn't belong here anymore, or is about to turn sync off. Nobody could end these questions later.</summary>
        private async Task EndOffers(CancellationToken stop)
        {
            _offers = Array.Empty<SyncOffer>();
            foreach (var a in SyncPeople.Change(_secrets, all =>
            {
                var mine = all.All.Where(a => a.Waits && (a.From.Equals(_copy) || a.Into.Equals(_copy))).ToArray(); foreach (var a in mine) a.End();
                all.Places.RemoveAll(p => p.Copy.Equals(_copy)); return mine;
            })) { await ShutOut(a, stop).ConfigureAwait(false); if (a.Into.Equals(_copy)) Mark(a, n => n.Out = true); }
        }
    }
}
