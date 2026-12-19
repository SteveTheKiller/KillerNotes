using System;
using System.Globalization;
using System.Linq;
using KillerNotes.Documents;

namespace KillerNotes.Services
{
    /// <summary>What a piece of a stored note's text shows through the elements around it, for the code that writes
    /// a note in another format.</summary>
    internal readonly record struct TextLook(int Weight, bool Italic, double Size, string Font, string Ink)
    {
        private const int BoldWeight = 700;

        /// <summary>The look where nothing is set. WPF's text is black until something says otherwise.</summary>
        internal static readonly TextLook Plain = new(400, false, Headings.DefaultBase, "", "#FF000000");

        internal bool Bold => Weight >= BoldWeight;

        internal TextLook In(NoteNode node) => new(
            NoteFormat.Own(node, "FontWeight") is { } weight ? WeightOf(weight) : Weight,
            NoteFormat.Own(node, "FontStyle") is { } style ? style != "Normal" : Italic,
            Number(node["FontSize"]) ?? Size, node["FontFamily"] ?? Font, node["Foreground"] ?? Ink);

        private static int WeightOf(string weight) => weight switch
        {
            "Thin" => 100,
            "ExtraLight" or "UltraLight" => 200,
            "Light" => 300,
            "Medium" => 500,
            "SemiBold" or "DemiBold" => 600,
            "Bold" => BoldWeight,
            "ExtraBold" or "UltraBold" => 800,
            "Black" or "Heavy" => 900,
            "ExtraBlack" or "UltraBlack" => 950,
            _ => int.TryParse(weight, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 400,
        };

        internal static double? Number(string? value) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;

        /// <summary>One side of a thickness, which is written as one number, two or four: left, top, right, bottom.</summary>
        internal static double Side(string? thickness, int side)
        {
            string[] sides = [.. (thickness ?? "").Split(',', ' ').Where(s => s.Length > 0)];
            return sides.Length == 0 ? 0 : Number(sides[side % sides.Length]) ?? 0;
        }

        internal static bool IsCode(string? font) => font?.IndexOf("Consolas", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The picture an element shows, or null when it is not there to show one.</summary>
        internal static NoteNode? PictureIn(NoteNode holder) =>
            holder.Kind == NodeKind.Image ? holder
            : holder.Kind is NodeKind.InlineUIContainer or NodeKind.BlockUIContainer ? holder.Children.FirstOrDefault(n => n.Kind == NodeKind.Image) : null;
    }
}
