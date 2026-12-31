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

        /// <summary>A stroke that has to move goes on until its letters have <see cref="Read"/>, and then it stands out by <see cref="Clear"/>.</summary>
        internal const double Read = 7, Clear = 2.5;

        private static readonly (byte R, byte G, byte B) Dark = (0x11, 0x11, 0x11), White = (255, 255, 255);

        internal static (byte R, byte G, byte B) Shade((byte R, byte G, byte B) own, IReadOnlyCollection<(byte R, byte G, byte B)> under)
        {
            if (under.All(ground => Tells(own, ground))) return own;
            // The nearest shade that stands out is enough where its letters are easy to read.
            var near = Shades(true).Zip(Shades(false), (lighter, darker) => new[] { lighter, darker }).SelectMany(both => both)
                .Where(shade => StandsOut(shade, Apart)).Take(1).ToArray();
            if (near.Length > 0 && Math.Max(Contrast(near[0], Dark), Contrast(near[0], White)) >= Read) return near[0];
            // Otherwise clearly darker with white letters on something bright, and clearly lighter with dark ones on something dark.
            bool lighter = under.Count(TakesDark) * 2 < under.Count;
            foreach (bool way in new[] { lighter, !lighter })
                foreach (double apart in new[] { Clear, Apart })
                    foreach (var shade in Shades(way))
                        if (Contrast(shade, way ? Dark : White) >= Read && StandsOut(shade, apart)) return shade;
            return near.Length > 0 ? near[0] : own;

            bool StandsOut((byte R, byte G, byte B) shade, double by) => under.All(ground => Contrast(shade, ground) >= by);
            IEnumerable<(byte R, byte G, byte B)> Shades(bool toLight) => Enumerable.Range(1, 63).Select(step => Lit(own, toLight, step * 4 / 255.0));
        }

        /// <summary>The same hue, that far on the way to white or black, and as strong as it was. Only what has next to no color,
        /// nearly white or black, doesn't get more of it.</summary>
        private static (byte R, byte G, byte B) Lit((byte R, byte G, byte B) own, bool toLight, double way)
        {
            double max = Math.Max(own.R, Math.Max(own.G, own.B)) / 255.0, min = Math.Min(own.R, Math.Min(own.G, own.B)) / 255.0;
            double chroma = max - min, light = (max + min) / 2;
            double strong = chroma == 0 ? 0 : Math.Min(chroma / (1 - Math.Abs(2 * light - 1)), 2 * chroma);
            double now = toLight ? light + (1 - light) * way : light * (1 - way), half = strong * Math.Min(now, 1 - now);
            // Each part keeps its place between the weakest and the strongest one, which is the hue.
            byte Part(byte from) => (byte)Math.Round(255 * (chroma == 0 ? now : now - half + (from / 255.0 - min) / chroma * 2 * half));
            return (Part(own.R), Part(own.G), Part(own.B));
        }

        internal static bool Tells((byte R, byte G, byte B) stroke, (byte R, byte G, byte B) ground)
        {
            if (Contrast(stroke, ground) >= Apart) return true;
            var (l1, a1, b1) = Lab(stroke);
            var (l2, a2, b2) = Lab(ground);
            return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2)) >= OtherColor;
        }

        /// <summary>Near black has more contrast on a color than white has.</summary>
        internal static bool TakesDark((byte R, byte G, byte B) ground) => Contrast(Dark, ground) >= Contrast(White, ground);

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
