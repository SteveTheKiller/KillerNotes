using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KillerFamily.Sync
{
    public enum SyncCodeKind
    {
        /// <summary>Works once, for 10 minutes, to add a device.</summary>
        Pairing = 0,
        /// <summary>On paper, for the day when no device is left.</summary>
        Recovery = 1,
    }

    /// <summary>"Join Steve-PC? Calendar Work, 412 appointments."</summary>
    public sealed class SyncCard
    {
        internal SyncCard(string device, string name, long items) { Device = device; Name = name; Items = items; }
        public string Device { get; }
        /// <summary>The calendar's or notepad's.</summary>
        public string Name { get; }
        public long Items { get; }
    }

    /// <summary>
    /// 128 random bits as 28 letters and numbers. A code never goes to a server. Three things are made from it: the place where
    /// both sides look, the token that opens the place, and the key for what lies there.
    /// </summary>
    public sealed class SyncCode
    {
        private const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";   // Crockford's Base32, without I, L, O and U
        private const int Check = 1021;   // the highest prime below 32 x 32, so one wrong letter or two swapped neighbors never fit
        private readonly byte[] _secret, _key;

        private SyncCode(SyncCodeKind kind, byte[] secret)
        {
            Kind = kind; _secret = secret;
            string what = kind == SyncCodeKind.Pairing ? "killer-sync 1 pairing " : "killer-sync 1 recovery ";
            byte[] From(string purpose, int length) => SyncCrypto.Hkdf(secret, Array.Empty<byte>(), SyncBytes.Utf8.GetBytes(what + purpose), length);
            Place = From("place", 32); Answer = From("answer", 32); Token = From("token", 32); _key = From("key", 64);
        }

        public static SyncCode Make(SyncCodeKind kind) => new SyncCode(kind, SyncCrypto.Random(16));
        public SyncCodeKind Kind { get; }
        /// <summary>The number of the box where the hello lies, or a recovery code's entry.</summary>
        public byte[] Place { get; }
        /// <summary>The number of the box where the welcome lies.</summary>
        public byte[] Answer { get; }
        /// <summary>A recovery code comes in with this, as a device does with its own token.</summary>
        public byte[] Token { get; }
        /// <summary>What a server keeps of a token (<see cref="ISyncPlace.Admit"/>). Nobody can come in with that.</summary>
        public static byte[] PassOf(byte[] token) => token?.Length == 32 ? SyncCrypto.Sha256(token) : throw new ArgumentException("A token has 32 bytes.");

        /// <summary>In groups of four, for people. 26 letters hold the 128 bits and the kind, and 2 catch typing mistakes.</summary>
        public override string ToString()
        {
            var digits = new List<int>(); int bits = 0, held = 0, rest = 0;
            foreach (byte b in _secret) { held = held << 8 | b; for (bits += 8; bits >= 5; bits -= 5) digits.Add(held >> (bits - 5) & 31); held &= 31; }
            digits.Add((held << 2 | (int)Kind) & 31);   // 3 bits are left, and 2 say what the code is for
            foreach (int d in digits) rest = (rest * 32 + d) % Check;
            digits.Add(rest / 32); digits.Add(rest % 32);
            var text = new StringBuilder();
            for (int i = 0; i < digits.Count; i++) { if (i > 0 && i % 4 == 0) text.Append('-'); text.Append(Letters[digits[i]]); }
            return text.ToString();
        }

        /// <summary>Null if it can't be a code. Small letters, spaces, lines and lookalikes are fine.</summary>
        public static SyncCode? Read(string text)
        {
            var digits = new List<int>();
            foreach (char typed in text ?? "")
            {
                if (typed == '-' || char.IsWhiteSpace(typed)) continue;
                char c = char.ToUpperInvariant(typed);
                int d = Letters.IndexOf(c == 'O' ? '0' : c == 'I' || c == 'L' ? '1' : c);
                if (d < 0 || digits.Count == 28) return null;
                digits.Add(d);
            }
            if (digits.Count != 28 || !Fits(digits) && !Untangle(digits)) return null;
            var secret = new byte[16]; int held = 0, bits = 0, at = 0;
            for (int i = 0; i < 26 && at < 16; i++) { held = held << 5 | digits[i]; bits += 5; if (bits >= 8) { bits -= 8; secret[at++] = (byte)(held >> bits); } held &= 255; }
            return new SyncCode((SyncCodeKind)(digits[25] & 3), secret);
        }

        private static bool Fits(List<int> digits)
        {
            int rest = 0; for (int i = 0; i < 26; i++) rest = (rest * 32 + digits[i]) % Check;
            return rest == digits[26] * 32 + digits[27] && (digits[25] & 3) <= 1;
        }
        /// <summary>S and 5 look the same in handwriting and in some fonts, and both are in a code. So they're tried the other way around, as few
        /// of them as it takes. If two ways fit, nobody knows which one is meant.</summary>
        private static bool Untangle(List<int> digits)
        {
            const int five = 5; int s = Letters.IndexOf('S'); var at = Enumerable.Range(0, digits.Count).Where(i => digits[i] == five || digits[i] == s).ToArray(); if (at.Length > 12) return false;
            void Turn(int which) { for (int k = 0; k < at.Length; k++) if ((which >> k & 1) == 1) digits[at[k]] = digits[at[k]] == s ? five : s; }
            int Many(int which) { int n = 0; for (; which != 0; which &= which - 1) n++; return n; }
            var fits = new List<int>(); for (int which = 1; which < 1 << at.Length; which++) { Turn(which); if (Fits(digits)) fits.Add(which); Turn(which); }
            if (fits.Count == 0) return false;
            int least = fits.Min(Many); var best = fits.Where(w => Many(w) == least).ToArray(); if (best.Length != 1) return false;
            Turn(best[0]); return true;
        }

        // ---- pairing: the new device says who it is, and the other one answers after somebody said yes ----

        /// <summary>Lies where the hello goes later, so whoever has the code sees who invites them, and into what, before they say anything.</summary>
        public byte[] SealCard(string device, string name, int items) => Lock("card", to => { to.Text(device); to.Text(name); to.Number(items); });
        /// <summary>Null if it isn't one. Then the code was used already, or its time is up.</summary>
        public SyncCard? OpenCard(byte[] card)
        {
            SyncCard? c = null;
            return Unlock("card", card, from => { c = new SyncCard(from.Text(), from.Text(), from.Number()); return true; }) ? c : null;
        }
        /// <summary>Lies where the welcome would be.</summary>
        public byte[] SealNo() => Lock("no", _ => { });
        public bool IsNo(byte[] answer) => Unlock("no", answer, _ => true);

        /// <param name="pass"><see cref="PassOf"/> of the new device's own token, so that the other one can have it let in.</param>
        public byte[] SealHello(DevicePublic device, string name, byte[] pass) => pass?.Length != 32 ? throw new ArgumentException("A pass has 32 bytes.")
            : Lock("hello", to => { to.Raw(device.ToBytes()); to.Text(name); to.Raw(pass); });
        public bool OpenHello(byte[] hello, out DevicePublic? device, out string name, out byte[] pass)
        {
            DevicePublic? d = null; string n = ""; byte[] p = Array.Empty<byte>();
            bool so = Unlock("hello", hello, from => { d = DevicePublic.Read(from.Raw(128)); n = from.Text(); p = from.Raw(32); return SyncList.IsName(n); });
            device = so ? d : null; name = so ? n : ""; pass = so ? p : Array.Empty<byte>();
            return so;
        }

        /// <summary>The list with the new device on it, and all sync keys, each encrypted once more for that device alone.</summary>
        public byte[] SealWelcome(SyncList list, SyncKeys keys, DevicePublic device) => Lock("welcome", to => Welcome(to, list, keys, device));
        public bool OpenWelcome(byte[] welcome, DeviceKeys me, out SyncList? list, out SyncKeys? keys)
        {
            SyncList? l = null; SyncKeys? k = null;
            bool so = Unlock("welcome", welcome, from => Welcomed(from, me, out l, out k) && l!.Find(me.Id) != null);
            list = so ? l : null; keys = so ? k : null;
            return so;
        }

        // ---- recovery: the paper is one more device, and its own keys wait at its place ----

        /// <summary>
        /// What the server keeps for the paper. Every list after this one has to be kept beside it. For a code that takes another
        /// one's place, this is the list before it was asked for, so the paper learns from the next ones whether it counts.
        /// If the step has to be made again on a later list, so does this.
        /// </summary>
        public byte[] SealRecovery(DeviceKeys paper, SyncList list, SyncKeys keys) => Lock("entry", to => { to.Raw(paper.ToBytes()); Welcome(to, list, keys, paper.Public); });
        public bool OpenRecovery(byte[] entry, out DeviceKeys? paper, out SyncList? list, out SyncKeys? keys)
        {
            DeviceKeys? p = null; SyncList? l = null; SyncKeys? k = null;
            bool so = Unlock("entry", entry, from => { p = DeviceKeys.Read(from.Raw(2 * SyncCrypto.PairSize)); return Welcomed(from, p, out l, out k); });
            paper = so ? p : null; list = so ? l : null; keys = so ? k : null;
            return so;
        }

        /// <summary>Everything that a new device needs. The keys in it are for this reader alone.</summary>
        internal static void Welcome(MemoryStream to, SyncList list, SyncKeys keys, DevicePublic reader)
        {
            to.Raw(keys.Copy.ToBytes()); to.Bytes(list.ToBytes()); to.Number(list.Since?.Ticks ?? 0); to.Number(keys.Newest);
            for (int n = 1; n <= keys.Newest; n++) to.Bytes(keys.WrapFor(n, reader));
        }
        internal static bool Welcomed(SyncReader from, DeviceKeys me, out SyncList? list, out SyncKeys? keys)
        {
            keys = null;
            var copy = from.Id(); list = SyncList.Read(from.Bytes()); var all = new Dictionary<int, byte[]>();
            long since = from.Number(); if (since > DateTime.MaxValue.Ticks) return false;
            if (since > 0) list = list.At(new DateTime(since, DateTimeKind.Utc));
            int count = from.Many(100);
            for (int n = 1; n <= count; n++) { if (SyncKeys.Unwrap(copy, n, from.Bytes(), me) is not { } key) return false; all[n] = key; }
            if (count == 0 || count != list.Key) return false;
            keys = new SyncKeys(copy, all);
            return true;
        }

        private byte[] Also(string what) { var to = new MemoryStream(); to.Text("killer-sync 1 " + what); to.Raw(Place); return to.ToArray(); }
        private byte[] Lock(string what, Action<MemoryStream> write)
        {
            var to = new MemoryStream(); write(to); SyncCrypto.Fill(to);
            return SyncCrypto.Lock(_key, Also(what), new byte[] { 1 }, to.ToArray());
        }
        private bool Unlock(string what, byte[] locked, Func<SyncReader, bool> read)
        {
            if (locked == null || locked.Length == 0 || locked[0] != 1 || SyncCrypto.Unlock(_key, Also(what), 1, locked) is not { } plain) return false;
            var from = new SyncReader(plain);
            try { return read(from) && SyncCrypto.Filled(from); }
            catch (SyncFormatException) { return false; }
        }
    }
}
