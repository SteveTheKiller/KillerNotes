using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace KillerNotes.Documents
{
    /// <summary>
    /// Reads a TIFF picture into its pixels, where the platform has no TIFF reader of its own (Skia on Linux and Android).
    /// It takes what Windows and scanners write: strips of 8-bit samples, uncompressed or in PackBits, LZW or Deflate,
    /// with or without the horizontal predictor, in gray, a palette, RGB or RGB with see-through. Only the first picture
    /// of a file is read. Anything else gives null, and the caller shows the picture as it shows one it cannot read.
    /// </summary>
    internal static class TiffPicture
    {
        /// <summary>The first picture's size and its pixels as blue, green, red and alpha, not premultiplied.</summary>
        internal static (int Width, int Height, byte[] Bgra)? Read(byte[] file)
        {
            try { return new Reader(file).Picture(); }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException or OverflowException) { return null; }
        }

        private sealed class Reader(byte[] f)
        {
            private bool _big;

            private int U16(long at) => _big ? f[at] << 8 | f[at + 1] : f[at] | f[at + 1] << 8;
            private uint U32(long at) => _big
                ? (uint)(f[at] << 24 | f[at + 1] << 16 | f[at + 2] << 8 | f[at + 3])
                : (uint)(f[at] | f[at + 1] << 8 | f[at + 2] << 16 | f[at + 3] << 24);

            internal (int, int, byte[])? Picture()
            {
                if (f.Length < 8) return null;
                if (f[0] == 'I' && f[1] == 'I') _big = false;
                else if (f[0] == 'M' && f[1] == 'M') _big = true;
                else return null;
                if (U16(2) != 42) return null;
                var tags = Tags(U32(4));
                int width = (int)One(tags, 256), height = (int)One(tags, 257);
                int samples = (int)One(tags, 277, 1), compression = (int)One(tags, 259, 1), photometric = (int)One(tags, 262, 1);
                int predictor = (int)One(tags, 317, 1), planar = (int)One(tags, 284, 1);
                var bits = tags.TryGetValue(258, out var b) ? b : [1];
                if (width <= 0 || height <= 0 || (long)width * height > 100_000_000 || planar != 1) return null;
                foreach (uint bit in bits) if (bit != 8) return null;
                if (photometric is 0 or 1 or 3 ? samples is not (1 or 2) : photometric != 2 || samples is not (3 or 4)) return null;

                var offsets = tags[273];
                var counts = tags.TryGetValue(279, out var c) ? c : [(uint)(f.Length - offsets[0])];
                int rowBytes = width * samples;
                var data = new MemoryStream();
                for (int i = 0; i < offsets.Length; i++)
                {
                    var strip = new byte[counts[i]];
                    Array.Copy(f, offsets[i], strip, 0, strip.Length);
                    var plain = compression switch
                    {
                        1 => strip,
                        32773 => PackBits(strip),
                        5 => Lzw(strip),
                        8 or 32946 => Inflate(strip),
                        _ => null,
                    };
                    if (plain == null) return null;
                    data.Write(plain, 0, plain.Length);
                }
                var raw = data.ToArray();
                if (raw.Length < (long)rowBytes * height) return null;
                if (predictor == 2)
                    for (int y = 0; y < height; y++)
                        for (int x = samples; x < rowBytes; x++)
                            raw[y * rowBytes + x] += raw[y * rowBytes + x - samples];

                bool associated = tags.TryGetValue(338, out var extra) && extra[0] == 1;
                var map = photometric == 3 ? tags[320] : null;
                var bgra = new byte[width * height * 4];
                for (int p = 0, s = 0; p < width * height; p++, s += samples)
                {
                    byte r, g, bl, a = 255;
                    switch (photometric)
                    {
                        case 2:
                            (r, g, bl) = (raw[s], raw[s + 1], raw[s + 2]);
                            if (samples == 4) a = raw[s + 3];
                            break;
                        case 3:
                            int n = map!.Length / 3, k = raw[s];
                            (r, g, bl) = ((byte)(map[k] >> 8), (byte)(map[n + k] >> 8), (byte)(map[2 * n + k] >> 8));
                            if (samples == 2) a = raw[s + 1];
                            break;
                        default:
                            r = g = bl = photometric == 0 ? (byte)(255 - raw[s]) : raw[s];
                            if (samples == 2) a = raw[s + 1];
                            break;
                    }
                    if (associated && a is > 0 and < 255)
                        (r, g, bl) = (Straight(r, a), Straight(g, a), Straight(bl, a));
                    (bgra[p * 4], bgra[p * 4 + 1], bgra[p * 4 + 2], bgra[p * 4 + 3]) = (bl, g, r, a);
                }
                return (width, height, bgra);
            }

            private static byte Straight(byte value, byte alpha) => (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);

            private static uint One(Dictionary<int, uint[]> tags, int tag, uint otherwise = 0) =>
                tags.TryGetValue(tag, out var values) && values.Length > 0 ? values[0] : tag is 256 or 257 ? throw new InvalidDataException() : otherwise;

            private Dictionary<int, uint[]> Tags(uint at)
            {
                var tags = new Dictionary<int, uint[]>();
                int count = U16(at);
                for (int i = 0; i < count; i++)
                {
                    long entry = at + 2 + i * 12;
                    int tag = U16(entry), type = U16(entry + 2);
                    uint n = U32(entry + 4);
                    int size = type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 => 4, _ => 0 };
                    if (size == 0 || n > 1 << 24) continue;   // rationals and the like say nothing the pixels need
                    long from = size * n <= 4 ? entry + 8 : U32(entry + 8);
                    var values = new uint[n];
                    for (int k = 0; k < n; k++)
                        values[k] = size == 1 ? f[from + k] : size == 2 ? (uint)U16(from + 2 * k) : U32(from + 4 * k);
                    tags[tag] = values;
                }
                return tags;
            }
        }

        private static byte[] PackBits(byte[] packed)
        {
            var plain = new MemoryStream();
            for (int i = 0; i < packed.Length;)
            {
                int n = (sbyte)packed[i++];
                if (n >= 0) { plain.Write(packed, i, Math.Min(n + 1, packed.Length - i)); i += n + 1; }
                else if (n != -128 && i < packed.Length) { for (int k = 0; k < 1 - n; k++) plain.WriteByte(packed[i]); i++; }
            }
            return plain.ToArray();
        }

        private static byte[] Inflate(byte[] zlib)
        {
            // The zlib wrapper's two bytes come off, which DeflateStream does not read.
            using var inflate = new DeflateStream(new MemoryStream(zlib, 2, zlib.Length - 2), CompressionMode.Decompress);
            var plain = new MemoryStream();
            inflate.CopyTo(plain);
            return plain.ToArray();
        }

        // TIFF's LZW: codes most significant bit first, 9 to 12 bits wide, one bit wider a code early.
        private static byte[] Lzw(byte[] packed)
        {
            const int Clear = 256, End = 257;
            var plain = new MemoryStream();
            var table = new List<byte[]>(4096);
            void Reset()
            {
                table.Clear();
                for (int i = 0; i < 256; i++) table.Add([(byte)i]);
                table.Add([]);
                table.Add([]);
            }
            Reset();
            int width = 9, bitPos = 0;
            byte[]? previous = null;
            while (true)
            {
                if (bitPos + width > packed.Length * 8) break;
                int code = 0;
                for (int k = 0; k < width; k++, bitPos++)
                    code = code << 1 | (packed[bitPos >> 3] >> (7 - (bitPos & 7)) & 1);
                if (code == End) break;
                if (code == Clear) { Reset(); width = 9; previous = null; continue; }
                byte[] entry;
                if (code < table.Count) entry = table[code];
                else if (code == table.Count && previous != null) entry = [.. previous, previous[0]];
                else throw new InvalidDataException();
                plain.Write(entry, 0, entry.Length);
                if (previous != null && table.Count < 4096) table.Add([.. previous, entry[0]]);
                previous = entry;
                width = table.Count >= 2047 ? 12 : table.Count >= 1023 ? 11 : table.Count >= 511 ? 10 : 9;
            }
            return plain.ToArray();
        }
    }
}
