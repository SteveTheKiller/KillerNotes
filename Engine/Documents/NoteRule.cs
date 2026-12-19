using System.Globalization;
using System.Xml.Linq;

namespace KillerNotes.Documents
{
    internal enum RulePattern { Solid, Dotted, Dashed }

    /// <summary>
    /// How a horizontal rule looks, in the form the Windows app stores it (Services/RuleAppearance.cs). WPF borders
    /// are always solid, so dots and dashes are a brush: a tile with an upright bar in it.
    /// </summary>
    internal sealed record NoteRule(RulePattern Pattern, double Thickness, string Color)
    {
        private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

        /// <summary>The rule KillerNotes has always drawn.</summary>
        internal static readonly NoteRule Default = new(RulePattern.Solid, 1, "#FF5A5A5A");

        // Dots are as long as the line is thick with an equal gap, dashes four times as long with a gap of twice that.
        /// <summary>How long a dot or a dash is.</summary>
        internal double Dash => Pattern == RulePattern.Dotted ? Thickness : Thickness * 4;

        /// <summary>How far it is from the start of one to the start of the next.</summary>
        internal double Period => Pattern == RulePattern.Dotted ? Thickness * 2 : Thickness * 6;

        internal NoteNode Create() => Apply(NoteNode.Paragraph().With("FontSize", "2").With("Margin", "0,8,0,8"));

        internal NoteNode Apply(NoteNode rule)
        {
            static string Number(double v) => v.ToString(CultureInfo.InvariantCulture);
            rule = rule.With("BorderThickness", "0,0,0," + Number(Thickness));
            if (Pattern == RulePattern.Solid) return rule.With("BorderBrush", Color);
            string tile = "0,0," + Number(Period) + ",1";
            return rule.WithProperty("BorderBrush", new RawXaml(new XElement(Wpf + "Paragraph.BorderBrush",
                new XElement(Wpf + "DrawingBrush",
                    new XAttribute("Viewport", tile), new XAttribute("ViewportUnits", "Absolute"),
                    new XAttribute("Viewbox", tile), new XAttribute("ViewboxUnits", "Absolute"), new XAttribute("TileMode", "Tile"),
                    new XElement(Wpf + "DrawingBrush.Drawing", new XElement(Wpf + "GeometryDrawing", new XAttribute("Brush", Color),
                        new XElement(Wpf + "GeometryDrawing.Geometry", new XElement(Wpf + "RectangleGeometry", new XAttribute("Rect", "0,0," + Number(Dash) + ",1")))))))));
        }

        internal static NoteRule Read(NoteNode rule)
        {
            string bottom = (rule["BorderThickness"] ?? "").Split(',').Last();
            double thickness = double.TryParse(bottom, NumberStyles.Float, CultureInfo.InvariantCulture, out double own) && own is 1 or 2 or 4 ? own : Default.Thickness;
            if (rule["BorderBrush"] is { } color) return new(RulePattern.Solid, thickness, color);
            if (rule.Property("BorderBrush")?.Element is not { } brush) return Default with { Thickness = thickness };

            string? ink = (brush.Descendants(Wpf + "GeometryDrawing").FirstOrDefault()?.Attribute("Brush")
                ?? brush.Descendants(Wpf + "SolidColorBrush").FirstOrDefault()?.Attribute("Color"))?.Value;
            string[] tile = (brush.Descendants(Wpf + "DrawingBrush").FirstOrDefault()?.Attribute("Viewport")?.Value ?? "").Split(',');
            double period = tile.Length == 4 && double.TryParse(tile[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double wide) ? wide : 0;
            var read = new NoteRule(RulePattern.Dotted, thickness, ink ?? Default.Color);
            if (period == read.Period) return read;
            read = read with { Pattern = RulePattern.Dashed };
            return period == read.Period ? read : read with { Pattern = RulePattern.Solid };
        }
    }
}
