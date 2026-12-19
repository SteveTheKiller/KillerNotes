using System.Globalization;

namespace KillerNotes.Services
{
    internal enum TableLines { Grid, Thick, Rows, Outline, None }

    internal enum TableSpacing { Compact, Normal, Roomy }

    internal enum TableLinePattern { Solid, Dotted, Dashed }

    /// <summary>The look the table style dialog gives a table, and the one new tables get.</summary>
    internal sealed class TableAppearance
    {
        internal TableLinePattern Pattern { get; set; }
        internal TableLines Lines { get; set; } = TableLines.Grid;
        internal double Thickness { get; set; } = 1;
        internal TableSpacing Spacing { get; set; } = TableSpacing.Normal;
        internal bool HeaderRow { get; set; }
        internal bool HeaderColumn { get; set; }
        internal string ToSetting() => string.Join("|", "1", Lines.ToString(), Pattern.ToString(),
            Thickness.ToString("R", CultureInfo.InvariantCulture), Spacing.ToString(), HeaderRow ? "1" : "0", HeaderColumn ? "1" : "0");

        internal static TableAppearance FromSetting(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return new();
            string[] fields = value!.Split('|');
            if (fields.Length != 7 || fields[0] != "1" ||
                !Enum.TryParse(fields[1], out TableLines lines) || !Enum.IsDefined(typeof(TableLines), lines) ||
                !Enum.TryParse(fields[2], out TableLinePattern pattern) || !Enum.IsDefined(typeof(TableLinePattern), pattern) ||
                !double.TryParse(fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double thickness) ||
                double.IsNaN(thickness) || double.IsInfinity(thickness) || thickness <= 0 || thickness > 8 ||
                !Enum.TryParse(fields[4], out TableSpacing spacing) || !Enum.IsDefined(typeof(TableSpacing), spacing) ||
                (fields[5] != "0" && fields[5] != "1") || (fields[6] != "0" && fields[6] != "1")) return new();
            return new TableAppearance { Lines = lines, Pattern = pattern, Thickness = thickness, Spacing = spacing,
                HeaderRow = fields[5] == "1", HeaderColumn = fields[6] == "1" };
        }
    }

    internal enum TableSizingMode { Keep, FitPage, FitContent, ColumnWidth }

    internal sealed class TableSizing
    {
        internal TableSizingMode Mode { get; set; }
        internal int Column { get; set; }
        internal double Width { get; set; }
    }
}
