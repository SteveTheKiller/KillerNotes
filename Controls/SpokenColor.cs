using System;
using System.Windows;
using System.Windows.Media;

namespace KillerNotes.Controls
{
    /// <summary>
    /// The name a screen reader speaks for a color swatch: its color family from the Str_Swatch_ words,
    /// then its hex digits, such as "Red, DD504B". A bare "#DD504B" is read out one symbol at a time
    /// (#22), and the digits still tell two reds apart.
    /// </summary>
    public static class SpokenColor
    {
        public static string Name(Color c) => Family(c) + ", " + $"{c.R:X2}{c.G:X2}{c.B:X2}";

        /// <summary>The color family's localized word.</summary>
        public static string Family(Color c)
        {
            string key = FamilyKey(c);
            return Application.Current?.TryFindResource("Str_Swatch_" + key) as string ?? key;
        }

        /// <summary>The Str_Swatch_ suffix for a color, from its hue, saturation and lightness.</summary>
        internal static string FamilyKey(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double light = (max + min) / 2, chroma = max - min;
            double sat = chroma == 0 ? 0 : chroma / (1 - Math.Abs(2 * light - 1));
            if (light < 0.1) return "Black";
            if (light > 0.94) return "White";
            if (sat < 0.15 || chroma < 0.08) return light < 0.18 ? "Black" : light > 0.88 ? "White" : "Gray";

            double hue = max == r ? 60 * (((g - b) / chroma + 6) % 6)
                : max == g ? 60 * ((b - r) / chroma + 2)
                : 60 * ((r - g) / chroma + 4);
            if (hue < 15 || hue >= 345) return light > 0.75 ? "Pink" : "Red";
            if (hue < 45) return "Orange";
            if (hue < 70) return "Yellow";
            if (hue < 165) return "Green";
            if (hue < 195) return "Teal";
            if (hue < 255) return "Blue";
            if (hue < 285) return "Purple";
            if (hue < 320) return "Magenta";
            return "Pink";
        }
    }
}
