using System.IO.Compression;
using System.Text;

namespace KillerNotes.Services
{
    /// <summary>
    /// The gray picture that stands in a note for one that has not arrived from another device yet. A note with
    /// a picture missing does not open on any system, so something has to be there.
    ///
    /// It says in its pixels which picture it stands for: two grays nobody can tell apart are the bits. That way it
    /// is known again after Windows packed it afresh, also in a version that knows nothing of it. The ToolTip could not
    /// say it, because a drawing's or recording's own marker is there. And no two are alike, or Windows would store
    /// two missing pictures of one size as one.
    /// </summary>
    internal sealed record MissingPicture(string Hash, string Extension, int Width, int Height)
    {
        private const byte Zero = 0x80, One = 0x81;
        private const int LongestSide = 4096, Bits = (4 + 32 + 5 + 4 + 4 + 4) * 8;

        internal static bool CanName(string extension) => extension.Length is > 0 and <= 5 && extension.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9');

        // ---- Drawing ----

        /// <summary>A PNG in the shape of the missing picture. One larger than any screen is drawn smaller, and one with
        /// too few pixels for its name larger.</summary>
        internal byte[] Draw()
        {
            var (width, height) = Width > 0 && Height > 0 ? (Width, Height) : (160, 120);
            int longest = Math.Max(width, height);
            if (longest > LongestSide)
                (width, height) = ((int)Math.Max(1, (long)width * LongestSide / longest), (int)Math.Max(1, (long)height * LongestSide / longest));
            int times = 1;
            while (width * times * height * times < Bits) times++;
            (width, height) = (width * times, height * times);

            byte[] name = Name();
            int row = 1 + (width + 7) / 8;
            var rows = new byte[row * height];   // a byte for the filter, then a bit for each pixel
            for (int i = 0; i < Bits; i++)
                if ((name[i / 8] >> 7 - i % 8 & 1) != 0) rows[i / width * row + 1 + i % width / 8] |= (byte)(0x80 >> i % width % 8);

            var png = new MemoryStream();
            Write(png, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            Chunk(png, "IHDR", [.. Big((uint)width), .. Big((uint)height), 1, 3, 0, 0, 0]);
            Chunk(png, "PLTE", [Zero, Zero, Zero, One, One, One]);
            Chunk(png, "IDAT", Packed(rows));
            Chunk(png, "IEND", []);
            return png.ToArray();
        }

        private byte[] Name()
        {
            byte[] name = [.. "KNP1"u8.ToArray(), .. Enumerable.Range(0, 32).Select(i => Convert.ToByte(Hash.Substring(i * 2, 2), 16)),
                .. Encoding.ASCII.GetBytes(Extension.PadRight(5, '\0')), .. Big((uint)Width), .. Big((uint)Height)];
            return [.. name, .. Big(Crc(name))];
        }

        // The zlib form that PNG wants, which .NET Framework cannot write by itself.
        private static byte[] Packed(byte[] bytes)
        {
            var packed = new MemoryStream();
            Write(packed, [0x78, 0x9C]);
            using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) deflate.Write(bytes, 0, bytes.Length);
            uint a = 1, b = 0;
            foreach (byte x in bytes) { a = (a + x) % 65521; b = (b + a) % 65521; }
            Write(packed, Big(b << 16 | a));
            return packed.ToArray();
        }

        private static void Chunk(Stream png, string kind, byte[] data)
        {
            byte[] body = [.. Encoding.ASCII.GetBytes(kind), .. data];
            Write(png, Big((uint)data.Length));
            Write(png, body);
            Write(png, Big(Crc(body)));
        }

        private static void Write(Stream to, byte[] bytes) => to.Write(bytes, 0, bytes.Length);
        private static byte[] Big(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

        private static uint Crc(byte[] bytes)
        {
            uint crc = 0xFFFFFFFF;
            foreach (byte b in bytes)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
            }
            return ~crc;
        }

        // ---- Reading ----

        /// <summary>What the picture stands for, or null when it is a real one, and a gray one that somebody drew on is real.
        /// Of others no more than the first row is unpacked, so this can be asked of every picture.</summary>
        internal static MissingPicture? Read(byte[] picture)
        {
            if (picture is not [0x89, 0x50, 0x4E, 0x47, ..]) return null;
            try { return Bytes(picture, whole: false) is { } name && Named(name) is { } missing && Bytes(picture, whole: true) != null ? missing : null; }
            catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or InvalidDataException or IOException) { return null; }
        }

        private static MissingPicture? Named(byte[] name)
        {
            uint At(int i) => (uint)(name[i] << 24 | name[i + 1] << 16 | name[i + 2] << 8 | name[i + 3]);
            const int end = Bits / 8 - 4;
            if (At(0) != 0x4B4E5031 || At(end) != Crc([.. name.Take(end)])) return null;
            string extension = Encoding.ASCII.GetString(name, 36, 5).TrimEnd('\0');
            var hash = new StringBuilder(64);
            for (int i = 4; i < 36; i++) hash.Append(name[i].ToString("x2"));
            return CanName(extension) && At(41) <= int.MaxValue && At(45) <= int.MaxValue ? new(hash.ToString(), extension, (int)At(41), (int)At(45)) : null;
        }

        // The bits in the first pixels, in whatever way the file stores its colors. In the whole picture, every pixel after them has to be a 0.
        private static byte[]? Bytes(byte[] png, bool whole)
        {
            uint At(int i) => (uint)(png[i] << 24 | png[i + 1] << 16 | png[i + 2] << 8 | png[i + 3]);
            uint wide = At(16), high = At(20);
            int depth = png[24], kind = png[25];
            if (wide - 1 >= LongestSide || high - 1 >= LongestSide || wide * high < Bits || png[28] != 0) return null;
            int samples = kind switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => 0 };
            if (samples == 0 || kind != 3 && depth < 8) return null;

            byte[] palette = [];
            var packed = new MemoryStream();
            for (int at = 8; at + 12 <= png.Length && (whole || packed.Length < 100_000);)   // far more than the first rows can take
            {
                uint length = At(at), chunk = At(at + 4);
                if (length > png.Length - at - 12) return null;
                if (chunk == 0x504C5445) palette = [.. png.Skip(at + 8).Take((int)length)];
                else if (chunk == 0x49444154) packed.Write(png, at + 8, (int)length);
                at += 12 + (int)length;
            }

            int width = (int)wide, size = (width * samples * depth + 7) / 8, step = Math.Max(1, samples * depth / 8);
            packed.Position = 2;
            using var inflate = new DeflateStream(packed, CompressionMode.Decompress);
            var name = new byte[Bits / 8];
            byte[] above = new byte[size], row = new byte[size];
            for (int i = 0, last = whole ? width * (int)high : Bits; i < last; (above, row) = (row, above))
            {
                int filter = inflate.ReadByte();
                for (int got = 0, n; got < size; got += n)
                    if ((n = inflate.Read(row, got, size - got)) <= 0) return null;
                for (int x = 0; x < size; x++)
                {
                    int left = x < step ? 0 : row[x - step], up = above[x], corner = x < step ? 0 : above[x - step];
                    row[x] += (byte)(filter switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Nearest(left, up, corner), _ => throw new InvalidDataException("filter") });
                }
                for (int x = 0; x < width && i < last; x++, i++)
                {
                    // A palette has three colors for a pixel, and all others one or three, then perhaps how solid it is.
                    byte[] from = kind == 3 ? palette : row;
                    int first = kind == 3 ? 3 * (row[x * depth / 8] >> 8 - depth - x * depth % 8 & (1 << depth) - 1) : x * step, next = kind == 3 ? 1 : depth / 8;
                    int value = from[first];
                    if (value is not (Zero or One) || value == One && i >= Bits) return null;
                    if (kind is 2 or 3 or 6 && (from[first + next] != value || from[first + 2 * next] != value)) return null;
                    if (kind is 4 or 6 && from[first + (samples - 1) * next] != 255) return null;
                    if (value == One) name[i / 8] |= (byte)(0x80 >> i % 8);
                }
            }
            return name;
        }

        private static int Nearest(int left, int up, int corner)
        {
            int guess = left + up - corner, toLeft = Math.Abs(guess - left), toUp = Math.Abs(guess - up), toCorner = Math.Abs(guess - corner);
            return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
        }
    }
}
