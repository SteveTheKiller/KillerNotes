#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerNotes.Controls
{
    /// <summary>The color of the stroke behind a name, in plain numbers: the same for the windows and the phones. A stroke that is
    /// too close to what it lies on gets lighter or darker until it stands out, and its letters are near black or white.</summary>
    internal static class StrokeColor
    {
        /// <summary>What a stroke stands out with: this much contrast, or a clearly different color, such as yellow on gray.</summary>
        internal const double Apart = 1.5, OtherColor = 38;

        internal static (byte R, byte G, byte B) Shade((byte R, byte G, byte B) own, IReadOnlyCollection<(byte R, byte G, byte B)> under)
        {
            if (under.All(ground => Tells(own, ground))) return own;
            // The nearer of the two ways. Its own color stays in it, so it never goes all the way.
            for (int step = 4; step < 240; step += 4)
                foreach (byte end in new byte[] { 255, 0 })
                {
                    byte Toward(byte from) => (byte)Math.Round(from + (end - from) * step / 255.0);
                    var shade = (Toward(own.R), Toward(own.G), Toward(own.B));
                    if (under.All(ground => Contrast(shade, ground) >= Apart)) return shade;
                }
            return own;
        }

        internal static bool Tells((byte R, byte G, byte B) stroke, (byte R, byte G, byte B) ground)
        {
            if (Contrast(stroke, ground) >= Apart) return true;
            var (l1, a1, b1) = Lab(stroke);
            var (l2, a2, b2) = Lab(ground);
            return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2)) >= OtherColor;
        }

        /// <summary>Near black has more contrast on a color than white has.</summary>
        internal static bool TakesDark((byte R, byte G, byte B) ground) => Contrast((0x11, 0x11, 0x11), ground) >= Contrast((255, 255, 255), ground);

        /// <summary>The gray of a dark theme's buttons, for a theme whose own have no gray: as light as the kit's (SecondaryButton
        /// in Controls/ButtonColors.cs), and lighter where a surface of the theme asks for it.</summary>
        internal static (byte R, byte G, byte B) Gray(IEnumerable<(byte R, byte G, byte B)> surfaces)
        {
            double wanted = Math.Max(62, surfaces.Select(s => Lab(s).L).DefaultIfEmpty(0).Max() + 13.7);
            byte v = (byte)Enumerable.Range(0, 256).OrderBy(one => Math.Abs(Lab(((byte)one, (byte)one, (byte)one)).L - wanted)).First();
            return (v, v, v);
        }

        internal static double Contrast((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
        {
            double x = Light(a), y = Light(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }

        private static double One(byte v) { double n = v / 255.0; return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4); }
        private static double Light((byte R, byte G, byte B) c) => .2126 * One(c.R) + .7152 * One(c.G) + .0722 * One(c.B);

        private static (double L, double A, double B) Lab((byte R, byte G, byte B) c)
        {
            double r = One(c.R), g = One(c.G), b = One(c.B);
            static double F(double t) => t > .008856 ? Math.Pow(t, 1 / 3.0) : 7.787 * t + 16 / 116.0;
            double x = F((.4124 * r + .3576 * g + .1805 * b) / .95047), y = F(.2126 * r + .7152 * g + .0722 * b), z = F((.0193 * r + .1192 * g + .9505 * b) / 1.08883);
            return (116 * y - 16, 500 * (x - y), 200 * (y - z));
        }
    }
}
