using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KillerFamily.Sync
{
    /// <summary>
    /// Makes a QR code (ISO/IEC 18004) for a pairing link or a recovery code, so none of them ever has to go to a website or a
    /// foreign library for that. Only what these need: up to 106 plain characters, and up to 15% of it may be dirty. Paper gets
    /// that one. A screen gets <see cref="Style"/>, which holds less and stays readable with an icon in its middle.
    /// </summary>
    public static class SyncQr
    {
        /// <summary>For each size: how many bytes are for repairs and how many for data in one block, and how many blocks there are (level M).</summary>
        private static readonly (int Repair, int Data, int Blocks)[] Sizes = { (10, 16, 1), (16, 28, 1), (26, 44, 1), (18, 32, 2), (24, 43, 2), (16, 27, 4) };
        /// <summary>The same for the styled one, which always has size 6 and the most repairs there are (level H).</summary>
        private static readonly (int Repair, int Data, int Blocks) Strong = (28, 15, 4);
        /// <summary>What fits into 5.5 bits each instead of 8.</summary>
        private const string Capitals = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        private const int Free = 4;

        /// <returns>
        /// By row and column, true for black. Whoever draws it leaves four empty places on each side, and draws it black on white in
        /// every theme, because some cameras can't read it otherwise.
        /// </returns>
        public static bool[,] Make(string text)
        {
            // The one where the fewest places look like something else counts.
            return Enumerable.Range(0, 8).Select(mask => Make(text, mask)).OrderBy(Trouble).First();
        }

        /// <summary>
        /// The same as one outline to fill, which WPF, Avalonia and a web page all read. No lines run between two black squares,
        /// so none can shine through on a screen where a square isn't a whole number of pixels.
        /// </summary>
        /// <returns>The outline, one unit for each square, and how many units the white square under it has on a side.</returns>
        public static (string Path, int Size) Draw(string text)
        {
            var dark = Make(text); var path = new StringBuilder();
            foreach (var around in Outlines(dark))
            {
                path.Append('M').Append(around[0].X + Free).Append(',').Append(around[0].Y + Free);
                for (int i = 1; i < around.Count; i++)
                {
                    bool across = around[i].Y == around[i - 1].Y, on = around[(i + 1) % around.Count].Y == around[i].Y; if (across != on) path.Append(across ? 'H' : 'V').Append((across ? around[i].X : around[i].Y) + Free);
                }
                path.Append('z');
            }
            return (path.ToString(), dark.GetLength(0) + 2 * Free);
        }

        /// <summary>Every corner of every square on the way around the black squares, clockwise.</summary>
        private static List<List<(int X, int Y)>> Outlines(bool[,] dark)
        {
            int size = dark.GetLength(0); bool At(int r, int c) => r >= 0 && c >= 0 && r < size && c < size && dark[r, c]; var all = new List<List<(int X, int Y)>>();
            // Where two only touch at a corner, two lines start at the same point.
            var lines = new Dictionary<(int X, int Y), List<(int X, int Y)>>(); void Line(int x, int y, int toX, int toY) { if (!lines.TryGetValue((x, y), out var from)) lines[(x, y)] = from = new List<(int, int)>(); from.Add((toX, toY)); }
            for (int r = 0; r < size; r++) for (int c = 0; c < size; c++)
            {
                if (!At(r, c)) continue;
                if (!At(r - 1, c)) Line(c, r, c + 1, r); if (!At(r, c + 1)) Line(c + 1, r, c + 1, r + 1);
                if (!At(r + 1, c)) Line(c + 1, r + 1, c, r + 1); if (!At(r, c - 1)) Line(c, r + 1, c, r);
            }
            while (lines.Count > 0)
            {
                // The highest one, and of those the one on the left, is always a corner.
                var start = lines.Keys.OrderBy(p => p.Y).ThenBy(p => p.X).First(); var at = start; var around = new List<(int X, int Y)>(); all.Add(around);
                do { around.Add(at); var from = lines[at]; at = from[from.Count - 1]; from.RemoveAt(from.Count - 1); if (from.Count == 0) lines.Remove(around[around.Count - 1]); } while (at != start);
            }
            return all;
        }

        // ---- the one on the screen ----

        /// <summary>How many squares the styled code's card has on a side, with the four empty ones, and how many of them in the middle are for the app's icon.</summary>
        public const int StyledSize = 49, IconSize = 11;
        /// <summary>What it's drawn with on the white card. A camera needs it dark in every theme.</summary>
        public const string StyledInk = "#24231C";

        /// <summary>
        /// A code that looks cut by hand, for up to 58 plain characters, or more if they end in capitals and digits. Its middle is
        /// empty: more than twice as much as is missing there can be repaired. The same text is always cut the same way.
        /// </summary>
        /// <returns>The outline to fill, one unit for each square.</returns>
        public static string Style(string text)
        {
            var dark = Enumerable.Range(0, 8).Select(mask => Make(text, mask, true)).OrderBy(Trouble).First(); int size = dark.GetLength(0), middle = (size - IconSize) / 2; var eyes = new[] { (X: 0, Y: 0), (X: size - 7, Y: 0), (X: 0, Y: size - 7) };
            void Empty(int x, int y, int side) { for (int r = y; r < y + side; r++) for (int c = x; c < x + side; c++) dark[r, c] = false; }
            Empty(middle, middle, IconSize); foreach (var eye in eyes) Empty(eye.X, eye.Y, 7);

            uint state = 2166136261; foreach (char c in text) state = unchecked((state ^ c) * 16777619);
            double Wander() { unchecked { state += 0x6D2B79F5; uint t = (state ^ state >> 15) * (1 | state); t = t + (t ^ t >> 7) * (61 | t) ^ t; return ((t ^ t >> 14) / 4294967296.0 * 2 - 1) * 0.09; } }
            var path = new StringBuilder("F1"); void Shape(IEnumerable<(double X, double Y)> points) => path.Append('M').Append(string.Join("L", points.Select(p => Number(p.X + Free) + "," + Number(p.Y + Free)))).Append('z');

            // Corners wander, and squares that touch share theirs, so no light comes through between them.
            var off = new (double X, double Y)[size + 1, size + 1]; for (int r = 0; r <= size; r++) for (int c = 0; c <= size; c++) off[r, c] = (Wander(), Wander());
            foreach (var around in Outlines(dark)) Shape(around.Select(p => (p.X + off[p.Y, p.X].X, p.Y + off[p.Y, p.X].Y)));
            foreach (var eye in eyes)
                foreach (var (inset, parts) in new[] { (0, 5), (1, 4), (2, 3) })
                {
                    // Around the other way, the one in between cuts a hole.
                    double x = eye.X + inset, y = eye.Y + inset, side = 7 - 2 * inset; var points = new List<(double X, double Y)>();
                    foreach (var (fromX, fromY, wayX, wayY) in new[] { (x, y, 1, 0), (x + side, y, 0, 1), (x + side, y + side, -1, 0), (x, y + side, 0, -1) })
                        for (int i = 0; i < parts; i++) points.Add((fromX + wayX * side * i / parts + (wayX == 0 || i == 0 ? Wander() : 0), fromY + wayY * side * i / parts + (wayY == 0 || i == 0 ? Wander() : 0)));
                    if (inset == 1) points.Reverse(); Shape(points);
                }
            return path.ToString();
        }
        private static string Number(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Four strokes of the family's marker around the card, to fill with the accent under it. In pixels, for a card that is 245
        /// wide with its corner at 0,0. They reach up to 21 past it at the left, 23 at the right, and 20 above and below.
        /// </summary>
        public const string Frame = "F1" +
            "M-14.3,-10.1L4.7,-10.4L23.6,-9.9L42.6,-10.4L61.5,-10.8L80.4,-11L99.4,-10.8L118.3,-10.2L137.3,-11L156.2,-10.8L175.1,-11.2L194.1,-10.5L213,-11.2L232,-11.1L250.9,-11L250.9,8.2L232,8.7L213,8.4L194.1,8.5" +
            "L175.1,8.9L156.2,8.4L137.3,8.3L118.3,8.6L99.4,8.7L80.4,9.1L61.5,9L42.6,9.3L23.6,9.2L4.7,9.6L-14.3,9.1zM-13.3,-7.3L-15.2,-7.3L-16.8,-7.9L-17.8,-8.7L-16.8,-9.6L-15.2,-10.2L-13.3,-10.2zM-13.3,-4.6" +
            "L-15.2,-4.6L-20,-5.2L-21,-6L-20,-6.8L-15.2,-7.5L-13.3,-7.5zM-13.3,-1.8L-15.2,-1.8L-16.1,-2.5L-17.1,-3.3L-16.1,-4.1L-15.2,-4.7L-13.3,-4.7zM-13.3,0.9L-15.2,0.9L-19,0.3L-20,-0.5L-19,-1.3L-15.2,-2" +
            "L-13.3,-2zM-13.3,3.7L-15.2,3.7L-15.4,3L-16.4,2.2L-15.4,1.4L-15.2,0.8L-13.3,0.7zM-13.3,6.4L-15.2,6.4L-17.3,5.8L-18.3,5L-17.3,4.2L-15.2,3.5L-13.3,3.5zM-13.3,9.1L-14.9,9.1L-14.6,8.5L-15.6,7.7L-14.6,6.9" +
            "L-14.9,6.2L-13.3,6.2zM249.9,-11.1L253,-11.1L254.1,-10.5L255.1,-9.7L254.1,-8.9L253,-8.2L249.9,-8.2zM249.9,-8.4L253.3,-8.4L260.3,-7.7L261.3,-6.9L260.3,-6.1L253.3,-5.5L249.9,-5.5zM249.9,-5.6L253.3,-5.6" +
            "L255.6,-5L256.6,-4.2L255.6,-3.4L253.3,-2.7L249.9,-2.7zM249.9,-2.9L253.3,-2.9L264.4,-2.3L265.4,-1.5L264.4,-0.7L253.3,0L249.9,0zM249.9,-0.1L253.3,-0.1L259.1,0.5L260.1,1.3L259.1,2.1L253.3,2.8" +
            "L249.9,2.8zM249.9,2.6L253.3,2.6L266.3,3.2L267.3,4L266.3,4.8L253.3,5.5L249.9,5.5zM249.9,5.3L253.3,5.3L260.5,6L261.5,6.8L260.5,7.6L253.3,8.2L249.9,8.3zM152.7,-10.7L155.7,-11.2L243.7,-11.5L246.7,-11.1" +
            "L243.7,-10.6L155.7,-10.3zM32.6,-12.1L35.6,-12.6L112.2,-12.9L115.2,-12.4L112.2,-12L35.6,-11.7zM50.1,-10.4L53.1,-10.9L103.9,-11L106.9,-10.6L103.9,-10.1L53.1,-10zM156.1,8.5L159.1,8.1L247.9,7.8L250.9,8.2" +
            "L247.9,8.7L159.1,9zM44.6,10.7L47.6,10.3L172.3,9.8L175.3,10.3L172.3,10.7L47.6,11z" +
            "M-13.3,236.8L5.7,236.2L24.6,236.8L43.6,236.4L62.5,236.3L81.4,236.6L100.4,236.1L119.3,236.1L138.3,235.9L157.2,236.5L176.1,236.6L195.1,236.3L214,235.8L233,235.5L251.9,236.1L251.9,255.2L233,255.3" +
            "L214,255.2L195.1,255.8L176.1,255.7L157.2,256L138.3,256L119.3,255.5L100.4,255.3L81.4,256.1L62.5,256.2L43.6,255.5L24.6,255.9L5.7,255.8L-13.3,256zM-12.3,239.3L-14.2,239.3L-15.4,238.7L-16.4,238" +
            "L-15.4,237.3L-14.2,236.7L-12.3,236.7zM-12.3,241.7L-14.2,241.7L-14.9,241.1L-15.9,240.4L-14.9,239.7L-14.2,239.1L-12.3,239.1zM-12.3,244.1L-14.2,244.1L-17.6,243.5L-18.6,242.8L-17.6,242.1L-14.2,241.5" +
            "L-12.3,241.5zM-12.3,246.4L-14.2,246.5L-16.6,245.9L-17.6,245.2L-16.6,244.5L-14.2,243.9L-12.3,243.9zM-12.3,248.8L-14.2,248.9L-18.5,248.3L-19.5,247.6L-18.5,246.9L-14.2,246.3L-12.3,246.3zM-12.3,251.2" +
            "L-14.2,251.3L-15.2,250.7L-16.2,250L-15.2,249.3L-14.2,248.7L-12.3,248.7zM-12.3,253.6L-14.2,253.7L-17.1,253.1L-18.1,252.4L-17.1,251.7L-14.2,251.1L-12.3,251.1zM-12.3,256L-14.1,256L-13.9,255.5" +
            "L-14.9,254.8L-13.9,254.1L-14.1,253.5L-12.3,253.5zM250.9,236L253.4,236L253.8,236.7L254.8,237.6L253.8,238.6L253.4,239.3L250.9,239.4zM250.9,239.2L253.9,239.2L259,239.9L260,240.8L259,241.8L253.9,242.5" +
            "L250.9,242.5zM250.9,242.4L253.9,242.3L257.3,243.1L258.3,244L257.3,245L253.9,245.7L250.9,245.7zM250.9,245.6L253.9,245.5L264.1,246.3L265.1,247.2L264.1,248.1L253.9,248.9L250.9,248.9zM250.9,248.8" +
            "L253.9,248.7L257.2,249.5L258.2,250.4L257.2,251.4L253.9,252.1L250.9,252.1zM250.9,252L253.9,251.9L265.3,252.7L266.3,253.6L265.3,254.5L253.9,255.3L250.9,255.3zM115.1,255.7L118.1,255.2L203.3,255" +
            "L206.3,255.4L203.3,255.9L118.1,256.1zM169.1,257.3L172.1,256.9L248.9,256.7L251.9,257.1L248.9,257.6L172.1,257.8zM46.2,255.9L49.2,255.4L132.2,255.2L135.2,255.6L132.2,256.1L49.2,256.3z" +
            "M-11.7,256.3L-11.5,237.7L-11.8,219.2L-10.9,200.7L-10.9,182.2L-11,163.7L-10.6,145.2L-10.7,126.7L-10.4,108.2L-10.8,89.7L-9.9,71.1L-10.4,52.6L-10.4,34.1L-9.6,15.6L-9.6,-2.9L9.6,-2.9L9.9,15.6L9.5,34.1" +
            "L9,52.6L9,71.1L9.1,89.7L8.8,108.2L8.2,126.7L8.2,145.2L8.1,163.7L8,182.2L8.1,200.7L8.1,219.2L7.9,237.7L7.5,256.3zM-9.2,255.3L-9.2,257.2L-9.8,258.4L-10.5,259.4L-11.2,258.4L-11.8,257.2" +
            "L-11.7,255.3zM-6.8,255.3L-6.8,257.2L-7.4,257.4L-8.1,258.4L-8.8,257.4L-9.4,257.2L-9.3,255.3zM-4.4,255.3L-4.4,257.2L-5,259.5L-5.7,260.5L-6.4,259.5L-7,257.2L-6.9,255.3zM-2,255.3L-2,257.2L-2.6,258" +
            "L-3.3,259L-4,258L-4.6,257.2L-4.5,255.3zM0.4,255.3L0.4,257.2L-0.2,260.6L-0.9,261.6L-1.6,260.6L-2.2,257.2L-2.2,255.3zM2.8,255.3L2.8,257.2L2.2,258.4L1.5,259.4L0.8,258.4L0.2,257.2L0.2,255.3zM5.2,255.3" +
            "L5.2,257.2L4.6,262.6L3.8,263.6L3.2,262.6L2.6,257.2L2.6,255.3zM7.6,255.3L7.6,257.2L7,258.5L6.3,259.5L5.6,258.5L5,257.2L5,255.3zM-9.7,-1.9L-9.6,-4.4L-9.1,-4.8L-8.5,-5.8L-7.9,-4.8L-7.4,-4.4" +
            "L-7.4,-1.9zM-7.5,-1.9L-7.5,-4.8L-7,-9.7L-6.3,-10.7L-5.7,-9.7L-5.2,-4.8L-5.3,-1.9zM-5.4,-1.9L-5.4,-4.8L-4.8,-7.3L-4.2,-8.3L-3.6,-7.3L-3.1,-4.8L-3.1,-1.9zM-3.3,-1.9L-3.2,-4.8L-2.7,-11.2L-2.1,-12.2" +
            "L-1.4,-11.2L-1,-4.8L-1,-1.9zM-1.1,-1.9L-1.1,-4.8L-0.6,-7L0,-8L0.7,-7L1.1,-4.8L1.1,-1.9zM1,-1.9L1,-4.8L1.6,-15.4L2.2,-16.4L2.9,-15.4L3.3,-4.8L3.3,-1.9zM3.1,-1.9L3.2,-4.8L3.7,-9.5L4.3,-10.5L4.9,-9.5" +
            "L5.4,-4.8L5.4,-1.9zM5.3,-1.9L5.3,-4.8L5.9,-16.3L6.5,-17.3L7.1,-16.3L7.5,-4.8L7.5,-1.9zM7.4,-1.9L7.4,-4.8L8,-9.3L8.6,-10.3L9.2,-9.3L9.7,-4.8L9.7,-1.9zM-10.9,158.5L-11.4,155.5L-10.9,95L-10.4,92L-10,95" +
            "L-10.5,155.5zM-12.9,179.3L-13,176.3L-12.9,124.2L-12.4,121.2L-12,124.2L-12.4,176.3zM-10.3,84.5L-10.8,81.5L-10.1,0.1L-9.6,-2.9L-9.2,0.1L-9.9,81.5z" +
            "M237.1,258.3L237.2,239.6L236.9,221L237.1,202.3L237,183.6L236,165L236.5,146.3L235.9,127.7L236.4,109L236.3,90.4L236.3,71.7L235.9,53.1L235.7,34.4L235.5,15.8L235.8,-2.9L255,-2.9L255.2,15.8L255.6,34.4" +
            "L255,53.1L255.5,71.7L255.8,90.4L255.5,109L255.3,127.7L255.8,146.3L256.3,165L256.1,183.6L256.4,202.3L255.9,221L255.8,239.6L256.2,258.3zM239.5,257.3L239.5,259L239,258.7L238.3,259.7L237.6,258.7L237,259" +
            "L237,257.3zM241.9,257.3L241.9,259.2L241.4,260.9L240.7,261.9L240,260.9L239.4,259.2L239.4,257.3zM244.3,257.3L244.3,259.2L243.8,259L243.1,260L242.4,259L241.8,259.2L241.8,257.3zM246.7,257.3L246.7,259.2" +
            "L246.2,262.5L245.5,263.5L244.8,262.5L244.2,259.2L244.2,257.3zM249.1,257.3L249.1,259.2L248.6,260L247.9,261L247.2,260L246.6,259.2L246.6,257.3zM251.5,257.3L251.5,259.2L251,263.2L250.3,264.2L249.6,263.2" +
            "L249,259.2L249,257.3zM253.9,257.3L253.9,259.2L253.4,260.9L252.7,261.9L252,260.9L251.4,259.2L251.4,257.3zM256.3,257.3L256.3,259.2L255.8,263.7L255.1,264.7L254.4,263.7L253.8,259.2" +
            "L253.8,257.3zM235.7,-1.9L235.7,-4.7L236.2,-9.2L236.8,-10.2L237.5,-9.2L238,-4.7L238,-1.9zM237.9,-1.9L237.9,-4.7L238.3,-17.4L238.9,-18.4L239.6,-17.4L240.1,-4.7L240.1,-1.9zM240,-1.9L240,-4.7L240.5,-10" +
            "L241.1,-11L241.7,-10L242.3,-4.7L242.3,-1.9zM242.1,-1.9L242.1,-4.7L242.6,-14.1L243.2,-15.1L243.8,-14.1L244.4,-4.7L244.4,-1.9zM244.3,-1.9L244.3,-4.7L244.8,-6.5L245.4,-7.5L246,-6.5L246.5,-4.7" +
            "L246.5,-1.9zM246.4,-1.9L246.4,-4.7L246.9,-11.6L247.5,-12.6L248.1,-11.6L248.7,-4.7L248.7,-1.9zM248.5,-1.9L248.5,-4.7L249,-5.6L249.6,-6.6L250.3,-5.6L250.8,-4.7L250.8,-1.9zM250.7,-1.9L250.7,-4.7" +
            "L251.1,-8.6L251.8,-9.6L252.4,-8.6L252.9,-4.7L252.9,-1.9zM252.8,-1.9L252.8,-4.2L253.3,-4.6L253.9,-5.6L254.5,-4.6L255.1,-4.2L255.1,-1.9zM236.8,206.9L236.3,203.9L235.9,120.3L236.3,117.3L236.8,120.3" +
            "L237.2,203.9zM256.1,215.6L255.6,212.6L255.4,163.8L255.8,160.8L256.3,163.8L256.5,212.6zM257.3,91L256.8,88L256.6,44.9L257.1,41.9L257.5,44.9L257.7,88zM255.7,139.5L255.3,136.5L254.7,20.8L255.1,17.8" +
            "L255.6,20.8L256.2,136.5z";

        internal static bool[,] Make(string text, int mask, bool strong = false)
        {
            if (text.Any(c => c > 126)) throw new ArgumentException("Only plain letters, numbers and signs.");
            byte[]? packed = strong ? Packed(text, Strong.Data * Strong.Blocks) : null; int version = strong ? packed == null ? 0 : 6 : Array.FindIndex(Sizes, s => s.Data * s.Blocks - 2 >= text.Length) + 1; if (version == 0) throw new ArgumentException("That's too long for a QR code.");
            int size = 17 + 4 * version; var dark = new bool[size, size]; var taken = new bool[size, size];
            void Set(int row, int column, bool on) { dark[row, column] = on; taken[row, column] = true; }

            for (int i = 0; i < size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            foreach (var (top, left) in new[] { (3, 3), (3, size - 4), (size - 4, 3) })
                for (int r = -4; r <= 4; r++) for (int c = -4; c <= 4; c++)
                    if (top + r >= 0 && top + r < size && left + c >= 0 && left + c < size) Set(top + r, left + c, Math.Max(Math.Abs(r), Math.Abs(c)) is not (2 or 4));
            if (version > 1) for (int r = -2; r <= 2; r++) for (int c = -2; c <= 2; c++) Set(size - 7 + r, size - 7 + c, Math.Max(Math.Abs(r), Math.Abs(c)) != 1);

            // Which mask it is, twice, with bits that repair it. Level M is 00 and H is 10.
            int level = (strong ? 2 << 3 : 0) | mask, rest = level; for (int i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * 0x537;
            int says = (level << 10 | rest) ^ 0x5412;
            for (int i = 0; i < 15; i++)
            {
                bool on = (says >> i & 1) != 0;
                if (i < 8) { Set(i < 6 ? i : i + 1, 8, on); Set(8, size - 1 - i, on); } else { Set(8, i == 8 ? 7 : 14 - i, on); Set(size - 15 + i, 8, on); }
            }
            Set(size - 8, 8, true);

            // From the bottom right in pairs of columns, up and down in turns.
            byte[] bytes = packed != null ? Repaired(packed, Strong) : Bytes(text, Sizes[version - 1]); int bit = 0; bool up = true;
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

        /// <summary>The text with its length, filled up, and what repairs it.</summary>
        private static byte[] Bytes(string text, (int Repair, int Data, int Blocks) size)
        {
            var data = new byte[size.Data * size.Blocks]; int at = 0;
            void Half(int value) { data[at / 2] |= (byte)(at % 2 == 0 ? value << 4 : value); at++; }
            Half(4); Half(text.Length >> 4); Half(text.Length & 15); foreach (char c in text) { Half(c >> 4); Half(c & 15); }
            Half(0); for (int i = at / 2, n = 0; i < data.Length; i++, n++) data[i] = n % 2 == 0 ? (byte)0xEC : (byte)0x11;
            return Repaired(data, size);
        }

        /// <summary>The same with the capitals and digits at the end packed tighter, which is what every code of ours ends in.</summary>
        /// <returns>Null if it doesn't fit.</returns>
        private static byte[]? Packed(string text, int room)
        {
            int plain = text.Length; while (plain > 0 && Capitals.IndexOf(text[plain - 1]) >= 0) plain--;
            var bits = new List<bool>(); void Put(int value, int count) { while (count-- > 0) bits.Add((value >> count & 1) != 0); }
            if (plain > 0) { Put(4, 4); Put(plain, 8); for (int i = 0; i < plain; i++) Put(text[i], 8); }
            if (plain < text.Length) { Put(2, 4); Put(text.Length - plain, 9); } for (int i = plain; i < text.Length; i += 2) if (i + 1 < text.Length) Put(Capitals.IndexOf(text[i]) * 45 + Capitals.IndexOf(text[i + 1]), 11); else Put(Capitals.IndexOf(text[i]), 6);
            if (bits.Count > room * 8) return null;
            Put(0, Math.Min(4, room * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false);
            var data = new byte[room]; for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i / 8] |= (byte)(128 >> i % 8);
            for (int i = bits.Count / 8, n = 0; i < room; i++, n++) data[i] = n % 2 == 0 ? (byte)0xEC : (byte)0x11;
            return data;
        }

        /// <summary>All blocks take turns, so a spot of dirt hits each of them only a little.</summary>
        private static byte[] Repaired(byte[] data, (int Repair, int Data, int Blocks) size)
        {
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
