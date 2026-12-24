using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerFamily.Sync
{
    /// <summary>
    /// Makes a QR code (ISO/IEC 18004) for a pairing link or a recovery code, so none of them ever has to go to a website or a
    /// foreign library for that. Only what these need: up to 106 plain characters, and up to 15% of it may be dirty.
    /// </summary>
    public static class SyncQr
    {
        /// <summary>For each size: how many bytes are for repairs and how many for data in one block, and how many blocks there are (level M).</summary>
        private static readonly (int Repair, int Data, int Blocks)[] Sizes = { (10, 16, 1), (16, 28, 1), (26, 44, 1), (18, 32, 2), (24, 43, 2), (16, 27, 4) };

        /// <returns>
        /// By row and column, true for black. Whoever draws it leaves four empty places on each side, and draws it black on white in
        /// every theme, because some cameras can't read it otherwise.
        /// </returns>
        public static bool[,] Make(string text)
        {
            // The one where the fewest places look like something else counts.
            return Enumerable.Range(0, 8).Select(mask => Make(text, mask)).OrderBy(Trouble).First();
        }

        internal static bool[,] Make(string text, int mask)
        {
            if (text.Any(c => c > 126)) throw new ArgumentException("Only plain letters, numbers and signs.");
            int version = Array.FindIndex(Sizes, s => s.Data * s.Blocks - 2 >= text.Length) + 1; if (version == 0) throw new ArgumentException("That's too long for a QR code.");
            int size = 17 + 4 * version; var dark = new bool[size, size]; var taken = new bool[size, size];
            void Set(int row, int column, bool on) { dark[row, column] = on; taken[row, column] = true; }

            for (int i = 0; i < size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            foreach (var (top, left) in new[] { (3, 3), (3, size - 4), (size - 4, 3) })
                for (int r = -4; r <= 4; r++) for (int c = -4; c <= 4; c++)
                    if (top + r >= 0 && top + r < size && left + c >= 0 && left + c < size) Set(top + r, left + c, Math.Max(Math.Abs(r), Math.Abs(c)) is not (2 or 4));
            if (version > 1) for (int r = -2; r <= 2; r++) for (int c = -2; c <= 2; c++) Set(size - 7 + r, size - 7 + c, Math.Max(Math.Abs(r), Math.Abs(c)) != 1);

            // Which mask it is, twice, with bits that repair it. Level M is 00.
            int rest = mask; for (int i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * 0x537;
            int says = (mask << 10 | rest) ^ 0x5412;
            for (int i = 0; i < 15; i++)
            {
                bool on = (says >> i & 1) != 0;
                if (i < 8) { Set(i < 6 ? i : i + 1, 8, on); Set(8, size - 1 - i, on); } else { Set(8, i == 8 ? 7 : 14 - i, on); Set(size - 15 + i, 8, on); }
            }
            Set(size - 8, 8, true);

            // From the bottom right in pairs of columns, up and down in turns.
            byte[] bytes = Bytes(text, Sizes[version - 1]); int bit = 0; bool up = true;
            for (int right = size - 1; right > 0; right -= 2, up = !up)
            {
                if (right == 6) right--;
                for (int i = 0; i < size; i++) for (int column = right; column > right - 2; column--)
                {
                    int row = up ? size - 1 - i : i; if (taken[row, column]) continue;
                    dark[row, column] = (bit < bytes.Length * 8 && (bytes[bit / 8] >> (7 - bit % 8) & 1) != 0) ^ Masked(mask, row, column); bit++;
                }
            }
            return dark;
        }

        private static bool Masked(int mask, int r, int c) => mask switch
        {
            0 => (r + c) % 2 == 0, 1 => r % 2 == 0, 2 => c % 3 == 0, 3 => (r + c) % 3 == 0, 4 => (r / 2 + c / 3) % 2 == 0,
            5 => r * c % 2 + r * c % 3 == 0, 6 => (r * c % 2 + r * c % 3) % 2 == 0, _ => ((r + c) % 2 + r * c % 3) % 2 == 0,
        };

        /// <summary>The text with its length, filled up, and what repairs it. All blocks take turns, so a spot of dirt hits each of them only a little.</summary>
        private static byte[] Bytes(string text, (int Repair, int Data, int Blocks) size)
        {
            var data = new byte[size.Data * size.Blocks]; int at = 0;
            void Half(int value) { data[at / 2] |= (byte)(at % 2 == 0 ? value << 4 : value); at++; }
            Half(4); Half(text.Length >> 4); Half(text.Length & 15); foreach (char c in text) { Half(c >> 4); Half(c & 15); }
            Half(0); for (int i = at / 2, n = 0; i < data.Length; i++, n++) data[i] = n % 2 == 0 ? (byte)0xEC : (byte)0x11;

            var blocks = Enumerable.Range(0, size.Blocks).Select(b => data.Skip(b * size.Data).Take(size.Data).ToArray()).ToArray(); var repairs = blocks.Select(b => Repair(b, size.Repair)).ToArray();
            return Enumerable.Range(0, size.Data).SelectMany(i => blocks.Select(b => b[i])).Concat(Enumerable.Range(0, size.Repair).SelectMany(i => repairs.Select(r => r[i]))).ToArray();
        }

        /// <summary>Reed-Solomon: the rest after dividing by (x - 1)(x - 2)(x - 4) and so on, in the field with 256 elements.</summary>
        private static byte[] Repair(byte[] data, int length)
        {
            var by = new byte[length]; by[length - 1] = 1; byte root = 1;   // without the first factor, which is always 1
            for (int i = 0; i < length; i++, root = Times(root, 2)) for (int j = 0; j < length; j++) by[j] = (byte)(Times(by[j], root) ^ (j + 1 < length ? by[j + 1] : 0));
            var rest = new byte[length];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ rest[0]); Array.Copy(rest, 1, rest, 0, length - 1); rest[length - 1] = 0;
                for (int j = 0; j < length; j++) rest[j] ^= Times(by[j], factor);
            }
            return rest;
        }
        private static byte Times(byte a, byte b)
        {
            int product = 0; for (int i = 7; i >= 0; i--) product = product << 1 ^ (product >> 7) * 0x11D ^ (b >> i & 1) * a;
            return (byte)product;
        }

        /// <summary>The standard's points for what makes a code hard to read: long runs, blocks, what looks like a corner, and too much of one color.</summary>
        private static int Trouble(bool[,] dark)
        {
            int size = dark.GetLength(0), points = 0, on = 0;
            foreach (bool across in new[] { true, false })
                for (int i = 0; i < size; i++)
                {
                    bool At(int j) => j >= 0 && j < size && (across ? dark[i, j] : dark[j, i]);
                    for (int j = 0, run = 0; j < size; j++)
                    {
                        run = j > 0 && At(j) == At(j - 1) ? run + 1 : 1; points += run == 5 ? 3 : run > 5 ? 1 : 0;
                        bool Light(int from) => Enumerable.Range(from, 4).All(k => !At(k));
                        if (j + 7 <= size && At(j) && !At(j + 1) && At(j + 2) && At(j + 3) && At(j + 4) && !At(j + 5) && At(j + 6)) points += 40 * ((Light(j - 4) ? 1 : 0) + (Light(j + 7) ? 1 : 0));
                    }
                }
            for (int r = 0; r < size; r++) for (int c = 0; c < size; c++)
            {
                if (dark[r, c]) on++;
                if (r > 0 && c > 0 && dark[r, c] == dark[r - 1, c] && dark[r, c] == dark[r, c - 1] && dark[r, c] == dark[r - 1, c - 1]) points += 3;
            }
            return points + Math.Abs(on * 20 - size * size * 10) / (size * size) * 10;
        }
    }
}
