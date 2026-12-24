using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace KillerFamily.Sync
{
    /// <summary>Something arrived that isn't the sync format. The message never says what was inside.</summary>
    public sealed class SyncFormatException : Exception
    {
        internal SyncFormatException(string message, bool newer = false) : base(message) => Newer = newer;
        /// <summary>A newer version of the app wrote it, so this one asks for an update.</summary>
        public bool Newer { get; }
    }

    /// <summary>The 16 bytes that name an item or a device, in the order they are written. As text they are 32 lowercase hex characters.</summary>
    public readonly struct SyncId : IEquatable<SyncId>, IComparable<SyncId>
    {
        public const int Size = 16;
        private readonly ulong _high, _low;
        private SyncId(ulong high, ulong low) { _high = high; _low = low; }

        public static SyncId From(byte[] bytes, int at = 0)
        {
            if (bytes == null || at < 0 || bytes.Length - at < Size) throw new ArgumentException("An ID has 16 bytes.");
            ulong high = 0, low = 0;
            for (int i = 0; i < 8; i++) { high = high << 8 | bytes[at + i]; low = low << 8 | bytes[at + 8 + i]; }
            return new SyncId(high, low);
        }

        public static SyncId Parse(string hex)
        {
            byte[]? bytes = hex != null && hex.Length == 2 * Size ? SyncBytes.FromHex(hex) : null;
            return bytes != null ? From(bytes) : throw new ArgumentException("An ID has 32 lowercase hex characters.");
        }

        public byte[] ToBytes()
        {
            var bytes = new byte[Size];
            for (int i = 0; i < 8; i++) { bytes[i] = (byte)(_high >> (56 - 8 * i)); bytes[8 + i] = (byte)(_low >> (56 - 8 * i)); }
            return bytes;
        }

        public int CompareTo(SyncId other) => _high != other._high ? _high.CompareTo(other._high) : _low.CompareTo(other._low);
        public bool Equals(SyncId other) => _high == other._high && _low == other._low;
        public override bool Equals(object? other) => other is SyncId id && Equals(id);
        public override int GetHashCode() => (_high ^ _low).GetHashCode();
        public override string ToString() => SyncBytes.ToHex(ToBytes());
    }

    /// <summary>Numbers, bytes and text as the format writes them, and the comparisons it sorts by.</summary>
    internal static class SyncBytes
    {
        // Text that isn't text is refused instead of being replaced by question marks.
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static void Number(this MemoryStream to, long number)
        {
            if (number < 0) throw new ArgumentOutOfRangeException(nameof(number));
            for (; number > 127; number >>= 7) to.WriteByte((byte)(number & 127 | 128));
            to.WriteByte((byte)number);
        }
        internal static void Raw(this MemoryStream to, byte[] bytes) => to.Write(bytes, 0, bytes.Length);
        internal static void Bytes(this MemoryStream to, byte[] bytes) { to.Number(bytes.Length); to.Raw(bytes); }
        internal static void Text(this MemoryStream to, string text) => to.Bytes(Utf8.GetBytes(text));
        /// <summary>A number in 4 bytes, highest first.</summary>
        internal static void Four(this MemoryStream to, int number) { for (int i = 24; i >= 0; i -= 8) to.WriteByte((byte)(number >> i)); }

        internal static int Compare(byte[] a, byte[] b)
        {
            for (int i = 0; i < a.Length && i < b.Length; i++) if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
            return a.Length.CompareTo(b.Length);
        }

        /// <summary>Takes the same time wherever the difference is.</summary>
        internal static bool SameSecretly(byte[] a, byte[] b, int at)
        {
            if (b.Length - at != a.Length) return false;
            int different = 0;
            for (int i = 0; i < a.Length; i++) different |= a[i] ^ b[at + i];
            return different == 0;
        }

        internal static byte[] Cut(byte[] bytes, int at, int length) { var part = new byte[length]; Buffer.BlockCopy(bytes, at, part, 0, length); return part; }

        internal static string ToHex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) text.Append("0123456789abcdef"[b >> 4]).Append("0123456789abcdef"[b & 15]);
            return text.ToString();
        }

        internal static byte[]? FromHex(string hex)
        {
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < hex.Length; i++)
            {
                int digit = "0123456789abcdef".IndexOf(hex[i]);
                if (digit < 0 || hex.Length % 2 != 0) return null;
                bytes[i / 2] = (byte)(bytes[i / 2] << 4 | digit);
            }
            return bytes;
        }

        /// <summary>Names sort by their bytes, so all systems sort them alike.</summary>
        internal sealed class ByName : IComparer<string>
        {
            internal static readonly ByName Order = new ByName();
            public int Compare(string? a, string? b) => a == null || b == null ? string.CompareOrdinal(a, b) : SyncBytes.Compare(Utf8.GetBytes(a), Utf8.GetBytes(b));
        }
    }

    /// <summary>Reads what <see cref="SyncBytes"/> wrote. Anything else ends in a <see cref="SyncFormatException"/>.</summary>
    internal sealed class SyncReader
    {
        private readonly byte[] _all;
        private int _at;
        internal SyncReader(byte[] all) => _all = all ?? throw new ArgumentNullException(nameof(all));

        internal static SyncFormatException Damaged() => new SyncFormatException("The synced data is damaged.");
        internal int Left => _all.Length - _at;

        internal byte One() => _at < _all.Length ? _all[_at++] : throw Damaged();

        internal long Number()
        {
            long number = 0;
            for (int shift = 0; shift < 63; shift += 7)
            {
                byte b = One();
                number |= (long)(b & 127) << shift;
                if (b < 128) return b == 0 && shift > 0 ? throw Damaged() : number;
            }
            throw Damaged();
        }

        /// <summary>How many of something follow, of which each takes at least this many bytes. So a damaged number can't ask for gigabytes.</summary>
        internal int Many(int each) { long n = Number(); return n <= Left / each ? (int)n : throw Damaged(); }

        internal byte[] Raw(int length)
        {
            if (length < 0 || length > Left) throw Damaged();
            _at += length;
            return SyncBytes.Cut(_all, _at - length, length);
        }
        internal byte[] Bytes() => Raw(Many(1));
        internal SyncId Id() => SyncId.From(Raw(SyncId.Size));
        internal int Four() { int n = 0; for (int i = 0; i < 4; i++) n = n << 8 | One(); return n; }

        internal string Text()
        {
            byte[] bytes = Bytes();
            try { return SyncBytes.Utf8.GetString(bytes); }
            catch (ArgumentException) { throw Damaged(); }   // without the original, which names the bytes
        }
    }
}
