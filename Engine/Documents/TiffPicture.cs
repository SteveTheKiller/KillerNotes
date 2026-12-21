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
            // What a broken file can make go wrong. Every size it states is checked before anything is made that big,
            // so running out of memory is not among them.
            try { return new Reader(file).Picture(); }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException or OverflowException
                or KeyNotFoundException or IOException) { return null; }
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
                if (width <= 0 || height <= 0 || (long)width * height > 40_000_000 || planar != 1) return null;
                foreach (uint bit in bits) if (bit != 8) return null;
                if (photometric is 0 or 1 or 3 ? samples is not (1 or 2) : photometric != 2 || samples is not (3 or 4)) return null;
                // Tiles, bits in reverse order, floating point predictor and samples that are not whole numbers: read
                // wrongly they would draw a wrong picture, so they are not read.
                if (tags.ContainsKey(322) || One(tags, 266, 1) != 1 || predictor is not (1 or 2)) return null;
                if (tags.TryGetValue(339, out var format) && Array.Exists(format, v => v != 1)) return null;
                if (!tags.TryGetValue(273, out var offsets) || offsets.Length == 0) return null;
                uint[] counts;
                if (tags.TryGetValue(279, out var c)) counts = c;
                else if (offsets.Length == 1 && offsets[0] <= f.Length) counts = [(uint)(f.Length - offsets[0])];
                else return null;
                if (counts.Length < offsets.Length) return null;

                int rowBytes = width * samples, size = rowBytes * height;
                var raw = new byte[size];
                int filled = 0;
                for (int i = 0; i < offsets.Length && filled < size; i++)
                {
                    if (offsets[i] > f.Length || counts[i] > f.Length - offsets[i]) return null;
                    var strip = new ArraySegment<byte>(f, (int)offsets[i], (int)counts[i]);
                    int room = size - filled;
                    int got = compression switch
                    {
                        1 => Copy(strip, raw, filled, room),
                        32773 => PackBits(strip, raw, filled, room),
                        5 => Lzw(strip, raw, filled, room),
                        8 or 32946 => Inflate(strip, raw, filled, room),
                        _ => -1,
                    };
                    if (got < 0) return null;
                    filled += got;
                }
                if (filled < size) return null;
                if (predictor == 2)
                    for (int y = 0; y < height; y++)
                        for (int x = samples; x < rowBytes; x++)
                            raw[y * rowBytes + x] += raw[y * rowBytes + x - samples];

                // A sample after the colors is see-through only when the file says so; otherwise it is padding.
                uint extraKind = tags.TryGetValue(338, out var extra) && extra.Length > 0 ? extra[0] : 0;
                bool associated = extraKind == 1, alpha = extraKind is 1 or 2;
                uint[]? map = null;
                if (photometric == 3 && (!tags.TryGetValue(320, out map) || map.Length < 768)) return null;
                var bgra = new byte[width * height * 4];
                for (int p = 0, s = 0; p < width * height; p++, s += samples)
                {
                    byte r, g, bl, a = 255;
                    switch (photometric)
                    {
                        case 2:
                            (r, g, bl) = (raw[s], raw[s + 1], raw[s + 2]);
                            if (samples == 4 && alpha) a = raw[s + 3];
                            break;
                        case 3:
                            int n = map!.Length / 3, k = raw[s];
                            (r, g, bl) = ((byte)(map[k] >> 8), (byte)(map[n + k] >> 8), (byte)(map[2 * n + k] >> 8));
                            if (samples == 2 && alpha) a = raw[s + 1];
                            break;
                        default:
                            r = g = bl = photometric == 0 ? (byte)(255 - raw[s]) : raw[s];
                            if (samples == 2 && alpha) a = raw[s + 1];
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
                    if (size == 0) continue;   // rationals and the like say nothing the pixels need
                    if ((long)size * n > f.Length) throw new InvalidDataException();   // more values than the file holds
                    long from = size * n <= 4 ? entry + 8 : U32(entry + 8);
                    var values = new uint[n];
                    for (int k = 0; k < n; k++)
                        values[k] = size == 1 ? f[from + k] : size == 2 ? (uint)U16(from + 2 * k) : U32(from + 4 * k);
                    tags[tag] = values;
                }
                return tags;
            }
        }

        // Each decoder writes one strip at "at" in the picture's bytes and stops when "room" is filled, whatever the
        // strip goes on to say, so no file unpacks to more than the picture it states. Each says how much it wrote.

        private static int Copy(ArraySegment<byte> strip, byte[] plain, int at, int room)
        {
            int n = Math.Min(strip.Count, room);
            Array.Copy(strip.Array!, strip.Offset, plain, at, n);
            return n;
        }

        private static int PackBits(ArraySegment<byte> strip, byte[] plain, int at, int room)
        {
            var packed = strip.Array!;
            int end = strip.Offset + strip.Count, written = 0;
            for (int i = strip.Offset; i < end && written < room;)
            {
                int n = (sbyte)packed[i++];
                if (n >= 0)
                {
                    int copy = Math.Min(Math.Min(n + 1, end - i), room - written);
                    Array.Copy(packed, i, plain, at + written, copy);
                    written += copy;
                    i += n + 1;
                }
                else if (n != -128 && i < end)
                {
                    for (int k = 0; k < 1 - n && written < room; k++) plain[at + written++] = packed[i];
                    i++;
                }
            }
            return written;
        }

        private static int Inflate(ArraySegment<byte> strip, byte[] plain, int at, int room)
        {
            // The zlib wrapper's two bytes come off, which DeflateStream does not read.
            if (strip.Count < 2) return -1;
            using var inflate = new DeflateStream(new MemoryStream(strip.Array!, strip.Offset + 2, strip.Count - 2), CompressionMode.Decompress);
            int written = 0, got;
            while (written < room && (got = inflate.Read(plain, at + written, room - written)) > 0) written += got;
            return written;
        }

        // TIFF's LZW: codes most significant bit first, 9 to 12 bits wide, one bit wider a code early.
        private static int Lzw(ArraySegment<byte> strip, byte[] plain, int at, int room)
        {
            const int Clear = 256, End = 257;
            var packed = strip.Array!;
            int written = 0;
            var table = new List<byte[]>(4096);
            void Reset()
            {
                table.Clear();
                for (int i = 0; i < 256; i++) table.Add([(byte)i]);
                table.Add([]);
                table.Add([]);
            }
            Reset();
            int width = 9;
            long bitPos = (long)strip.Offset * 8, bitEnd = ((long)strip.Offset + strip.Count) * 8;
            byte[]? previous = null;
            while (written < room)
            {
                if (bitPos + width > bitEnd) break;
                int code = 0;
                for (int k = 0; k < width; k++, bitPos++)
                    code = code << 1 | (packed[bitPos >> 3] >> (7 - (int)(bitPos & 7)) & 1);
                if (code == End) break;
                if (code == Clear) { Reset(); width = 9; previous = null; continue; }
                byte[] entry;
                if (code < table.Count) entry = table[code];
                else if (code == table.Count && previous != null) entry = [.. previous, previous[0]];
                else throw new InvalidDataException();
                int copy = Math.Min(entry.Length, room - written);
                Array.Copy(entry, 0, plain, at + written, copy);
                written += copy;
                if (previous != null && table.Count < 4096) table.Add([.. previous, entry[0]]);
                previous = entry;
                width = table.Count >= 2047 ? 12 : table.Count >= 1023 ? 11 : table.Count >= 511 ? 10 : 9;
            }
            return written;
        }
    }
}
