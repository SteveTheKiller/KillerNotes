using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace KillerFamily.Sync
{
    /// <summary>
    /// The standard methods the format is made of, with the calls that .NET Framework 4.8 has too: HKDF, AES-256-CBC with
    /// HMAC-SHA-256 over the encrypted data, and ECDSA and ECDH with P-256.
    /// </summary>
    internal static class SyncCrypto
    {
        internal const int KeySize = 32, PublicSize = 64, PairSize = 96;

        internal static byte[] Random(int count) { var bytes = new byte[count]; using var random = RandomNumberGenerator.Create(); random.GetBytes(bytes); return bytes; }
        internal static byte[] Hmac(byte[] key, byte[] data) { using var hmac = new HMACSHA256(key); return hmac.ComputeHash(data); }
        internal static byte[] Sha256(byte[] data) { using var sha = SHA256.Create(); return sha.ComputeHash(data); }

        /// <summary>RFC 5869. The first half is one HMAC, which <c>DeriveKeyFromHmac</c> already is for a shared secret.</summary>
        internal static byte[] Hkdf(byte[] secret, byte[] salt, byte[] info, int length) => Expand(Hmac(salt.Length > 0 ? salt : new byte[32], secret), info, length);

        internal static byte[] Expand(byte[] first, byte[] info, int length)
        {
            var all = new MemoryStream(); var block = Array.Empty<byte>();
            for (byte n = 1; all.Length < length; n++)
            {
                var next = new MemoryStream(); next.Raw(block); next.Raw(info); next.WriteByte(n);
                all.Raw(block = Hmac(first, next.ToArray()));
            }
            return SyncBytes.Cut(all.ToArray(), 0, length);
        }

        /// <summary>The head, a random IV, the encrypted data and the HMAC, which covers <paramref name="also"/> and all of it.</summary>
        internal static byte[] Lock(byte[] key, byte[] also, byte[] head, byte[] plain)
        {
            using var aes = Aes.Create();
            aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = SyncBytes.Cut(key, 0, KeySize); aes.IV = Random(16);
            using var encrypt = aes.CreateEncryptor();
            var to = new MemoryStream();
            to.Raw(head); to.Raw(aes.IV); to.Raw(encrypt.TransformFinalBlock(plain, 0, plain.Length));
            to.Raw(Tag(key, also, to.ToArray(), (int)to.Length));
            return to.ToArray();
        }

        /// <summary>Null for anything that wasn't locked with this key. The HMAC is checked before anything is decrypted.</summary>
        internal static byte[]? Unlock(byte[] key, byte[] also, int head, byte[] locked)
        {
            int length = locked.Length - head - 16 - 32;
            if (length < 16 || length % 16 != 0 || !SyncBytes.SameSecretly(Tag(key, also, locked, locked.Length - 32), locked, locked.Length - 32)) return null;
            using var aes = Aes.Create();
            aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = SyncBytes.Cut(key, 0, KeySize); aes.IV = SyncBytes.Cut(locked, head, 16);
            using var decrypt = aes.CreateDecryptor();
            // The HMAC says that somebody with the key made it, and not that it was made right.
            try { return decrypt.TransformFinalBlock(locked, head + 16, length); } catch (CryptographicException) { return null; }
        }

        /// <summary>Zeros, so that with AES's own last byte the encrypted part is a full number of KB and says little about its content.</summary>
        internal static void Fill(MemoryStream to) { do to.WriteByte(0); while (to.Length % 1024 != 1023); }
        internal static bool Filled(SyncReader from) => from.Raw(from.Left).All(b => b == 0);

        private static byte[] Tag(byte[] key, byte[] also, byte[] data, int length)
        {
            using var hmac = new HMACSHA256(SyncBytes.Cut(key, KeySize, KeySize));
            hmac.TransformBlock(also, 0, also.Length, null, 0);
            hmac.TransformFinalBlock(data, 0, length);
            return hmac.Hash!;
        }

        internal static byte[] MakePair()
        {
            using var key = ECDsa.Create();
            key.GenerateKey(ECCurve.NamedCurves.nistP256);
            var p = key.ExportParameters(true);
            var to = new MemoryStream(); to.Raw(p.D!); to.Raw(p.Q.X!); to.Raw(p.Q.Y!);
            return to.Length == PairSize ? to.ToArray() : throw new CryptographicException("A P-256 key has 32 bytes for each number.");
        }
        internal static byte[] PublicOf(byte[] pair) => SyncBytes.Cut(pair, KeySize, PublicSize);
        private static ECParameters Private(byte[] pair) { var p = Public(PublicOf(pair)); p.D = SyncBytes.Cut(pair, 0, KeySize); return p; }
        private static ECParameters Public(byte[] key) => new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = SyncBytes.Cut(key, 0, 32), Y = SyncBytes.Cut(key, 32, 32) } };

        internal static byte[] Sign(byte[] pair, byte[] data)
        {
            using var key = ECDsa.Create(); key.ImportParameters(Private(pair));
            return key.SignData(data, HashAlgorithmName.SHA256);
        }

        internal static bool Signed(byte[] by, byte[] data, byte[] signature)
        {
            try { using var key = ECDsa.Create(); key.ImportParameters(Public(by)); return key.VerifyData(data, signature, HashAlgorithmName.SHA256); }
            catch (Exception e) when (NotAKey(e)) { return false; }
        }

        /// <summary>HKDF's first half over the secret that two key pairs share, or null if the other key isn't one.</summary>
        internal static byte[]? Shared(byte[] pair, byte[] with, byte[] salt)
        {
            try
            {
                using var mine = ECDiffieHellman.Create(); mine.ImportParameters(Private(pair));
                using var theirs = ECDiffieHellman.Create(); theirs.ImportParameters(Public(with));
                using var key = theirs.PublicKey;
                return mine.DeriveKeyFromHmac(key, HashAlgorithmName.SHA256, salt);
            }
            catch (Exception e) when (NotAKey(e)) { return null; }
        }

        // .NET Framework says that a point isn't on the curve with PlatformNotSupportedException, the others with CryptographicException.
        private static bool NotAKey(Exception e) => e is CryptographicException || e is PlatformNotSupportedException || e is ArgumentException;
    }

    /// <summary>A device as the others know it: the key it signs with and the key it receives with.</summary>
    public sealed class DevicePublic
    {
        internal DevicePublic(byte[] sign, byte[] receive) { Sign = sign; Receive = receive; Id = SyncId.From(SyncCrypto.Sha256(sign)); }
        internal byte[] Sign { get; }
        internal byte[] Receive { get; }
        /// <summary>The device number, which comes from its signing key, so nobody can take another device's.</summary>
        public SyncId Id { get; }

        public byte[] ToBytes() => Sign.Concat(Receive).ToArray();
        public static DevicePublic Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length != 2 * SyncCrypto.PublicSize) throw SyncReader.Damaged();
            var device = new DevicePublic(SyncBytes.Cut(bytes, 0, 64), SyncBytes.Cut(bytes, 64, 64));
            byte[] test = SyncCrypto.MakePair(), salt = new byte[32];   // Windows wants a salt that isn't empty
            return SyncCrypto.Shared(test, device.Sign, salt) != null && SyncCrypto.Shared(test, device.Receive, salt) != null ? device : throw SyncReader.Damaged();
        }
    }

    /// <summary>This device's own two key pairs. They never leave it.</summary>
    public sealed class DeviceKeys
    {
        private DeviceKeys(byte[] sign, byte[] receive) { Signing = sign; Receiving = receive; Public = new DevicePublic(SyncCrypto.PublicOf(sign), SyncCrypto.PublicOf(receive)); }
        internal byte[] Signing { get; }
        internal byte[] Receiving { get; }
        public DevicePublic Public { get; }
        public SyncId Id => Public.Id;

        public static DeviceKeys Make() => new DeviceKeys(SyncCrypto.MakePair(), SyncCrypto.MakePair());
        /// <summary>For the place where the system keeps secrets, and nowhere else.</summary>
        public byte[] ToBytes() => Signing.Concat(Receiving).ToArray();
        public static DeviceKeys Read(byte[] bytes) => bytes?.Length == 2 * SyncCrypto.PairSize ? new DeviceKeys(SyncBytes.Cut(bytes, 0, 96), SyncBytes.Cut(bytes, 96, 96)) : throw SyncReader.Damaged();
    }

    /// <summary>Why something that arrived was left out. It says nothing about what was in it.</summary>
    public enum SyncRefusal
    {
        None,
        /// <summary>A newer version of the app wrote it.</summary>
        Newer,
        /// <summary>This device doesn't have that sync key yet.</summary>
        NoKey,
        /// <summary>Changed, cut, swapped or never real.</summary>
        Damaged,
        /// <summary>Signed by a device that isn't on the list, or not anymore.</summary>
        UnknownDevice,
        /// <summary>A device list with others missing before it.</summary>
        NotNext,
        /// <summary>The device list that this device has already, or an older one.</summary>
        Known,
        /// <summary>A device list that was made at the same time as the one this device has. Only one of them counts.</summary>
        Fork,
        /// <summary>A recovery code that has to wait longer, because it was made without the old one.</summary>
        TooEarly,
        /// <summary>An item with a count that nobody ever gets to.</summary>
        TooFar,
    }

    /// <summary>
    /// The keys of one synced calendar or notepad, and everything that is done with them. Apps never make numbers, keys or
    /// encrypted data themselves, so no kind of item can leave a device readable by mistake.
    /// </summary>
    public sealed class SyncKeys
    {
        /// <summary>A file is cut into parts of this size, so an encrypted part stays under 4 MB.</summary>
        public const int FilePart = 4 * 1024 * 1024 - 1024;
        private const int Head = 5;
        private readonly Dictionary<int, byte[]> _keys;
        private readonly Dictionary<string, byte[]> _made = new Dictionary<string, byte[]>();
        private readonly byte[] _copy, _numbers;

        public SyncKeys(SyncId copy, IDictionary<int, byte[]> keys)
        {
            if (keys == null || !keys.ContainsKey(1) || keys.Any(k => k.Key < 1 || k.Value?.Length != SyncCrypto.KeySize)) throw new ArgumentException("Sync keys have 32 bytes and start with number 1.");
            Copy = copy; _copy = copy.ToBytes(); _keys = new Dictionary<int, byte[]>(keys); Newest = _keys.Keys.Max();
            _numbers = SyncCrypto.Hkdf(_keys[1], _copy, SyncBytes.Utf8.GetBytes("killer-sync 1 numbers"), 32);
        }

        public static SyncKeys Make() => new SyncKeys(SyncId.From(SyncCrypto.Random(SyncId.Size)), new Dictionary<int, byte[]> { [1] = SyncCrypto.Random(SyncCrypto.KeySize) });
        public SyncKeys With(int number, byte[] key) => new SyncKeys(Copy, new Dictionary<int, byte[]>(_keys) { [number] = key });
        /// <summary>Without the newer ones, for a device that goes back to an older list. Another one with the same number can follow then.</summary>
        internal SyncKeys UpTo(int newest) => newest >= Newest ? this : new SyncKeys(Copy, _keys.Where(k => k.Key <= newest).ToDictionary(k => k.Key, k => k.Value));
        /// <summary>One more key, after a device was removed.</summary>
        public SyncKeys WithNewKey() => With(Newest + 1, SyncCrypto.Random(SyncCrypto.KeySize));

        public SyncId Copy { get; }
        public int Newest { get; }
        internal IDictionary<int, byte[]> All => _keys;

        /// <summary>The only name that a server, a folder or a network ever sees of an item.</summary>
        public byte[] NumberOf(ItemName name) => Number(name.Kind, name.Id.ToBytes());
        /// <summary>The same for a picture, a drawing or a recording.</summary>
        public byte[] NumberOfFile(byte[] sha256) => sha256?.Length == 32 ? Number("file", sha256) : throw new ArgumentException("A file is known by its SHA-256.");
        /// <summary>A device, for a server that has to know which one it lets in, and for the name of its own files in a folder.</summary>
        public byte[] NumberOfDevice(SyncId device) => Number("killer-sync device", device.ToBytes());
        /// <summary>This calendar or notepad itself, where one server or folder holds several.</summary>
        public byte[] NumberOfCopy => Number("killer-sync copy", _copy);
        private byte[] Number(string kind, byte[] id) { var to = new MemoryStream(); to.Text(kind); to.Raw(id); return SyncCrypto.Hmac(_numbers, to.ToArray()); }

        // ---- items ----

        public byte[] Seal(SyncItem item, DeviceKeys author) => SealUnder(NumberOf(item.Name), item, author);
        internal byte[] SealUnder(byte[] number, SyncItem item, DeviceKeys author) => Seal(number, item, author.Id, author);
        internal byte[] SealAs(SyncItem item, SyncId author, DeviceKeys signer) => Seal(NumberOf(item.Name), item, author, signer);

        private byte[] Seal(byte[] number, SyncItem item, SyncId author, DeviceKeys signer)
        {
            return SealSigned("item", number, item.ToBytes(), author, signer);
        }

        // ---- when an item is, for a phone that's locked (SyncTimes.cs) ----

        /// <summary>What <see cref="SealWithTimes"/> adds at the least, and also for an item that has no times.</summary>
        internal const int LeastTimes = 1077;
        /// <summary>A series with about 2,500 skipped dates. Its times are left out from there on, or it wouldn't fit into one call.</summary>
        internal const int MostTimes = 64 * 1024;
        internal const string Times = "times";

        /// <summary>The same state for somebody who may only know when it is. The names of the other parts would say too much, because a category's has its ID in it.</summary>
        internal SyncItem TimesOf(SyncItem item, Func<string, bool> isTime) => item.Only(isTime, part =>
        {
            lock (_hidden) { if (!_hidden.TryGetValue(part, out string? name)) { if (_hidden.Count > 5000) _hidden.Clear(); _hidden[part] = name = SyncBytes.ToHex(SyncBytes.Cut(Number("part", SyncBytes.Utf8.GetBytes(part)), 0, 8)); } return name; }
        });
        private readonly Dictionary<string, string> _hidden = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The item, and when it is under a key of its own.</summary>
        /// <param name="isTime">Null for one that has no times. Then random bytes stand there, so that nobody can tell the two apart.</param>
        internal byte[] SealWithTimes(SyncItem item, DeviceKeys author, Func<string, bool>? isTime)
        {
            byte[] number = NumberOf(item.Name); var to = new MemoryStream(); to.WriteByte(Both); to.Bytes(Seal(number, item, author.Id, author));
            if (isTime != null && TimesOf(item, isTime).ToBytes() is { Length: <= MostTimes } times) to.Raw(SealSigned(Times, number, times, author.Id, author));
            else { to.Raw(HeadOf(Newest)); to.Raw(SyncCrypto.Random(LeastTimes - Head)); }
            return to.ToArray();
        }
        private const byte Both = 2;

        /// <summary>One of the two, for whoever has the key for it.</summary>
        internal static SyncRefusal Take(byte[] sealedItem, bool times, out byte[] bytes)
        {
            bytes = sealedItem; if (sealedItem == null || sealedItem.Length == 0 || sealedItem[0] != Both) return !times ? SyncRefusal.None : sealedItem?.Length > 0 && sealedItem[0] > Both ? SyncRefusal.Newer : SyncRefusal.Damaged;
            try { var from = new SyncReader(sealedItem); from.One(); bytes = from.Bytes(); if (times) bytes = from.Raw(from.Left); return SyncRefusal.None; }
            catch (SyncFormatException) { return SyncRefusal.Damaged; }
        }

        /// <summary>What a locked phone gets instead of the sync keys. Nothing else can be opened with these.</summary>
        internal IReadOnlyDictionary<int, byte[]> TimesKeys => _keys.Keys.ToDictionary(k => k, k => Key("killer-sync 1 " + Times, k));

        private byte[] SealSigned(string what, byte[] number, byte[] bytes, SyncId author, DeviceKeys signer) => SealSigned(what, number, bytes, author, signer, Newest);
        private byte[] SealSigned(string what, byte[] number, byte[] bytes, SyncId author, DeviceKeys signer, int under)
        {
            var to = new MemoryStream();
            to.Raw(author.ToBytes()); to.Raw(SyncCrypto.Sign(signer.Signing, Signed(_copy, what, number, under, author, bytes))); to.Bytes(bytes);
            SyncCrypto.Fill(to);
            return SyncCrypto.Lock(Key("killer-sync 1 " + what, under), Also("killer-sync 1 " + what, number), HeadOf(under), to.ToArray());
        }

        /// <summary>Opens what came under a number. Null and a reason if anything about it isn't right.</summary>
        /// <param name="devices">The signing device's keys, or null if it isn't on the list, or not anymore.</param>
        public SyncRefusal Open(byte[] number, byte[] sealedItem, Func<SyncId, DevicePublic?> devices, out SyncItem? item)
        {
            var refusal = Open(number, sealedItem, devices, out item, out _);
            if (refusal != SyncRefusal.None) item = null;
            return refusal;
        }

        /// <summary>The same for the book, which also gets what an unknown device sent, only to tell whether something in it is new.</summary>
        internal SyncRefusal Open(byte[] number, byte[] sealedItem, Func<SyncId, DevicePublic?> devices, out SyncItem? item, out SyncId author)
        {
            SyncItem? read = null; item = null; author = default;
            var refusal = Take(sealedItem, false, out byte[] bytes);
            if (refusal == SyncRefusal.None) refusal = OpenSigned("item", number, bytes, devices, b => { read = SyncItem.Read(b); return SyncBytes.Compare(NumberOf(read.Name), number) == 0; }, out author);
            item = read;
            return refusal;
        }

        /// <summary>Tells two devices whether they have the same state, and nobody else anything.</summary>
        internal byte[] StateOf(SyncItem item) { var to = new MemoryStream(); to.Text("state"); to.Raw(item.ToBytes()); return SyncCrypto.Hmac(_numbers, to.ToArray()); }

        // The list's own number is inside, because a device that is behind has to find out that it is.
        internal byte[] SealList(SyncList list, DeviceKeys author) => SealSigned("list", Array.Empty<byte>(), list.ToBytes(), author.Id, author);
        /// <param name="list">Also there when the refusal is an unknown device, only to tell whether it's one this device has.</param>
        internal SyncRefusal OpenList(byte[] sealedList, Func<SyncId, DevicePublic?> devices, out SyncList? list, out SyncId author)
        {
            SyncList? read = null;
            var refusal = OpenSigned("list", Array.Empty<byte>(), sealedList, devices, bytes => { read = SyncList.Read(bytes); return true; }, out author);
            list = read;
            return refusal;
        }

        /// <summary>What a device says in a folder about its own files there. The folder it's for is signed too.</summary>
        internal byte[] SealPage(string page, string device, byte[] bytes, DeviceKeys author) => SealSigned("page " + page, SyncBytes.Utf8.GetBytes(device), bytes, author.Id, author);
        internal SyncRefusal OpenPage(string page, string device, byte[] sealedPage, Func<SyncId, DevicePublic?> devices, Func<byte[], bool> read, out SyncId author) =>
            OpenSigned("page " + page, SyncBytes.Utf8.GetBytes(device), sealedPage, devices, read, out author);

        /// <summary>
        /// Which device list that device knew. Under the first key, which everybody has, so a device that hasn't heard of a newer
        /// key yet can still check who says so. A removed device can read it too, and it says nothing but a number.
        /// </summary>
        internal byte[] SealClaim(string page, string device, byte[] bytes, DeviceKeys author) => SealSigned("claim " + page, SyncBytes.Utf8.GetBytes(device), bytes, author.Id, author, 1);
        internal SyncRefusal OpenClaim(string page, string device, byte[] sealedClaim, Func<SyncId, DevicePublic?> devices, Func<byte[], bool> read, out SyncId author) =>
            OpenSigned("claim " + page, SyncBytes.Utf8.GetBytes(device), sealedClaim, devices, read, out author);

        private SyncRefusal OpenSigned(string what, byte[] number, byte[] sealedBytes, Func<SyncId, DevicePublic?> devices, Func<byte[], bool> read, out SyncId author) =>
            OpenSigned(_copy, k => _keys.ContainsKey(k) ? Key("killer-sync 1 " + what, k) : null, what, number, sealedBytes, d => devices(d) is { } device && device.Id.Equals(d) ? device.Sign : null, read, out author);

        /// <summary>For whoever has only the keys for this one purpose.</summary>
        /// <param name="signs">The key that a device signs with, or null for one that nobody knows.</param>
        internal static SyncRefusal OpenSigned(byte[] copy, Func<int, byte[]?> keys, string what, byte[] number, byte[] sealedBytes, Func<SyncId, byte[]?> signs, Func<byte[], bool> read, out SyncId author)
        {
            author = default;
            if (sealedBytes == null || sealedBytes.Length < Head || sealedBytes[0] == 0) return SyncRefusal.Damaged;
            if (sealedBytes[0] != 1) return SyncRefusal.Newer;
            int which = KeyOf(sealedBytes);
            if (keys(which) is not { } key) return SyncRefusal.NoKey;
            if (SyncCrypto.Unlock(key, Also(copy, "killer-sync 1 " + what, number), Head, sealedBytes) is not { } plain) return SyncRefusal.Damaged;
            try
            {
                var from = new SyncReader(plain);
                author = from.Id(); byte[] signature = from.Raw(64), bytes = from.Bytes();
                if (!SyncCrypto.Filled(from)) return SyncRefusal.Damaged;
                byte[]? sign = signs(author);
                if (sign != null && !SyncCrypto.Signed(sign, Signed(copy, what, number, which, author, bytes), signature) || !read(bytes)) return SyncRefusal.Damaged;
                return sign != null ? SyncRefusal.None : SyncRefusal.UnknownDevice;
            }
            catch (SyncFormatException e) { return e.Newer ? SyncRefusal.Newer : SyncRefusal.Damaged; }
        }

        private static byte[] Signed(byte[] copy, string what, byte[] number, int key, SyncId author, byte[] item)
        {
            var to = new MemoryStream();
            to.Text("killer-sync 1 signed " + what); to.Raw(copy); to.Raw(number); to.Four(key); to.Raw(author.ToBytes()); to.Bytes(item);
            return to.ToArray();
        }

        // ---- files ----

        public static int PartsOf(long length) => length < 0 ? throw new ArgumentOutOfRangeException(nameof(length)) : checked((int)Math.Max(1, (length + FilePart - 1) / FilePart));

        public byte[] SealFile(byte[] sha256, int part, int parts, byte[] data) => data == null || data.Length > FilePart ? throw new ArgumentException("A part this long doesn't fit.")
            : SyncCrypto.Lock(Key("killer-sync 1 file", Newest), Also("killer-sync 1 file", NumberOfFile(sha256), part, parts), HeadOf(Newest), data);

        /// <summary>Null if the part isn't right. The whole file still has to have its SHA-256 before it's used.</summary>
        public byte[]? OpenFile(byte[] sha256, int part, int parts, byte[] sealedPart) => sealedPart != null && sealedPart.Length >= Head && sealedPart[0] == 1 && _keys.ContainsKey(KeyOf(sealedPart))
            ? SyncCrypto.Unlock(Key("killer-sync 1 file", KeyOf(sealedPart)), Also("killer-sync 1 file", NumberOfFile(sha256), part, parts), Head, sealedPart) : null;

        // ---- a sync key for one device ----

        /// <summary>A sync key that only this device can open.</summary>
        public byte[] WrapFor(int key, DevicePublic device)
        {
            byte[] once = SyncCrypto.MakePair(), head = HeadOf(key).Concat(SyncCrypto.PublicOf(once)).ToArray();
            byte[] shared = SyncCrypto.Shared(once, device.Receive, _copy) ?? throw new ArgumentException("That isn't a device's key.");
            return SyncCrypto.Lock(WrapKey(shared, SyncCrypto.PublicOf(once), device, key), Also("killer-sync 1 key", Array.Empty<byte>()), head, _keys[key]);
        }

        public byte[]? Unwrap(int key, byte[] wrapped, DeviceKeys device) => Unwrap(Copy, key, wrapped, device);

        /// <summary>For a device that has no sync key at all yet.</summary>
        public static byte[]? Unwrap(SyncId copy, int key, byte[] wrapped, DeviceKeys device)
        {
            if (wrapped == null || wrapped.Length < Head + 64 || wrapped[0] != 1 || KeyOf(wrapped) != key) return null;
            byte[] once = SyncBytes.Cut(wrapped, Head, 64);
            if (SyncCrypto.Shared(device.Receiving, once, copy.ToBytes()) is not { } shared) return null;
            return SyncCrypto.Unlock(WrapKey(shared, once, device.Public, key), Also(copy.ToBytes(), "killer-sync 1 key", Array.Empty<byte>()), Head + 64, wrapped) is { Length: SyncCrypto.KeySize } found ? found : null;
        }

        private static byte[] WrapKey(byte[] shared, byte[] once, DevicePublic device, int key)
        {
            var info = new MemoryStream(); info.Text("killer-sync 1 key"); info.Raw(once); info.Raw(device.Receive); info.Four(key);
            return SyncCrypto.Expand(shared, info.ToArray(), 64);
        }

        // ---- shared by all of them ----

        private byte[] Key(string purpose, int number)
        {
            lock (_made)
            {
                if (!_made.TryGetValue(purpose + number, out var key)) _made[purpose + number] = key = SyncCrypto.Hkdf(_keys[number], _copy, SyncBytes.Utf8.GetBytes(purpose), 64);
                return key;
            }
        }
        private byte[] Also(string purpose, byte[] number, params int[] more) => Also(_copy, purpose, number, more);
        private static byte[] Also(byte[] copy, string purpose, byte[] number, params int[] more)
        {
            var to = new MemoryStream(); to.Text(purpose); to.Raw(copy); to.Raw(number);
            foreach (int n in more) to.Four(n);
            return to.ToArray();
        }
        private static byte[] HeadOf(int key) { var to = new MemoryStream(); to.WriteByte(1); to.Four(key); return to.ToArray(); }
        private static int KeyOf(byte[] data) => data[1] << 24 | data[2] << 16 | data[3] << 8 | data[4];
    }
}
