using System.Globalization;
using System.Xml.Linq;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    /// <summary>
    /// The look of a table in a note, in the form the Windows app stores it (Services/TableAppearance.cs). Dots and
    /// dashes are a brush of two squares, and the shade of a header is a brush whose size of 17 by 19 says that the
    /// app put it there and not the user.
    /// </summary>
    internal static class NoteTableStyle
    {
        private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

        internal const double MinColumn = 24, MaxColumn = 1000000;

        internal static bool IsColumnWidth(double width) => !double.IsNaN(width) && width > 0 && width <= MaxColumn;

        // ---- Reading ----

        internal static TableAppearance Read(NoteNode table)
        {
            var rows = Rows(table).ToList();
            var first = rows.FirstOrDefault()?.Children.FirstOrDefault();
            double[] outer = Edges(table["BorderThickness"]), inner = Edges(first?["BorderThickness"]), padding = Edges(first?["Padding"]);
            double thickness = Math.Max(outer.Max(), inner.Max());
            return new()
            {
                Pattern = Pattern(table),
                Lines = thickness == 0 ? TableLines.None
                    : outer.All(e => e > 0) && inner.All(e => e == 0) ? TableLines.Outline
                    : outer[0] == 0 && outer[1] > 0 && inner[2] == 0 && inner[3] > 0 ? TableLines.Rows : TableLines.Grid,
                Thickness = thickness > 0 ? thickness : 1,
                Spacing = padding.SequenceEqual(Edges(Padding(TableSpacing.Compact))) ? TableSpacing.Compact
                    : padding.SequenceEqual(Edges(Padding(TableSpacing.Roomy))) ? TableSpacing.Roomy : TableSpacing.Normal,
                HeaderRow = rows.Count > 0 && IsHeader(rows[0], table),
                HeaderColumn = rows.Count > 0 && rows.All(r => r.Children.Count > 0 && IsHeader(r.Children[0], r, table)),
            };
        }

        /// <summary>How the lines of a table or a cell are broken up.</summary>
        internal static TableLinePattern Pattern(NoteNode node)
        {
            var brush = node.Property("BorderBrush")?.Element.Element(Wpf + "DrawingBrush");
            if (brush == null || (string?)brush.Attribute("TileMode") != "Tile") return TableLinePattern.Solid;
            double[] tile = Edges((string?)brush.Attribute("Viewport"));
            return tile[2] == 8 && tile[3] == 8 ? TableLinePattern.Dashed : tile[2] == 2 && tile[3] == 2 ? TableLinePattern.Dotted : TableLinePattern.Solid;
        }

        /// <summary>The color of its lines as stored, or null when it has none.</summary>
        internal static string? LineColor(NoteNode node) => node["BorderBrush"] ?? Ink(node.Property("BorderBrush"));

        /// <summary>The shade of a header as stored, or null when the node does not have one.</summary>
        internal static string? Shade(NoteNode node) =>
            node.Property("Background") is { } ground && ground.Element.Element(Wpf + "DrawingBrush") is { } brush &&
            Edges((string?)brush.Attribute("Viewbox")).SequenceEqual([0d, 0, 17, 19]) ? Ink(ground) ?? FirstShade : null;

        // Ordinary bold rows with a color of their own are not headers.
        // WPF does not write a weight that the row or the table passes down.
        private static bool IsHeader(NoteNode node, params NoteNode[] around) =>
            around.Prepend(node).Select(n => n["FontWeight"]).FirstOrDefault(w => w != null) == "Bold" && Shade(node) != null;

        private static string? Ink(RawXaml? brush) =>
            (brush?.Element.Descendants(Wpf + "GeometryDrawing").FirstOrDefault()?.Attribute("Brush")
                ?? brush?.Element.Descendants(Wpf + "SolidColorBrush").FirstOrDefault()?.Attribute("Color"))?.Value;

        private static IEnumerable<NoteNode> Rows(NoteNode table) => table.Children.SelectMany(g => g.Children);

        /// <summary>The same number for every side, or one for each.</summary>
        private static double[] Edges(string? value)
        {
            double[] sides = [.. (value ?? "").Split(',').Select(s =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double side) && !double.IsNaN(side) ? side : 0)];
            return sides.Length switch { 1 => [sides[0], sides[0], sides[0], sides[0]], 2 => [sides[0], sides[1], sides[0], sides[1]], 4 => sides, _ => [0, 0, 0, 0] };
        }

        // ---- Changing ----

        private const string FirstLine = "#FF808080", FirstShade = "#FFD9D9D9";

        /// <summary>The table in another look. Colors that are not given stay as they are.</summary>
        internal static NoteNode Apply(NoteNode table, TableAppearance look, string? line = null, string? shade = null)
        {
            var before = Read(table);
            string ink = line ?? LineColor(table) ?? FirstLine;
            string ground = shade ?? table.Children.Concat(Rows(table)).Concat(Rows(table).SelectMany(r => r.Children)).Select(Shade).FirstOrDefault(s => s != null) ?? FirstShade;
            double thickness = look.Lines == TableLines.Thick ? 2 : look.Thickness;
            var (outer, inner) = look.Lines switch
            {
                TableLines.Rows => ("0,1,0,0", "0,0,0,1"),
                TableLines.Outline => ("1,1,1,1", "0,0,0,0"),
                TableLines.None => ("0,0,0,0", "0,0,0,0"),
                _ => ("1,1,0,0", "0,0,1,1"),
            };
            string Thick(string edges) => string.Join(",", Edges(edges).Select(e => Number(e * thickness)));
            (outer, inner) = (Thick(outer), Thick(inner));

            NoteNode Head(NoteNode node, bool isHeader, bool wasHeader) =>
                isHeader ? Shaded(node.With("FontWeight", "Bold"), ground) : wasHeader ? node.With("FontWeight", null).With("Background", null) : node;

            NoteNode Cell(NoteNode cell, int row, int column)
            {
                cell = Lined(cell.With("BorderThickness", inner).With("Padding", Padding(look.Spacing)), look.Pattern, ink);
                if (column == 0) cell = Head(cell, look.HeaderColumn, before.HeaderColumn);
                if ((look.HeaderRow && row == 0) || (look.HeaderColumn && column == 0)) return Bold(cell);
                return (before.HeaderRow && row == 0) || (before.HeaderColumn && column == 0)
                    ? Changed(cell, node => node.Kind == NodeKind.Paragraph && node["FontWeight"] == "Bold" ? node.With("FontWeight", null) : node) : cell;
            }

            int number = 0;
            NoteNode Row(NoteNode row)
            {
                int at = number++;
                row = row.WithChildren([.. row.Children.Select((cell, i) => Cell(cell, at, i))]);
                return at == 0 ? Head(row, look.HeaderRow, before.HeaderRow) : row;
            }

            return Lined(table.With("BorderThickness", outer), look.Pattern, ink)
                .WithChildren([.. table.Children.Select(group => group.WithChildren([.. group.Children.Select(Row)]))]);
        }

        // The Windows app gives each line a style, and that is stronger than the weight a cell passes down. So the
        // lines of a header are bold themselves, and nothing in them may say otherwise.
        private static NoteNode Bold(NoteNode cell) => Changed(cell["FontWeight"] is null or "Bold" ? cell : cell.With("FontWeight", null), node =>
            node.Kind == NodeKind.Paragraph ? node.With("FontWeight", "Bold") : node["FontWeight"] is null or "Bold" ? node : node.With("FontWeight", null));

        /// <summary>The node with a change made to everything in it.</summary>
        private static NoteNode Changed(NoteNode node, Func<NoteNode, NoteNode> change) =>
            node.Children.Count == 0 ? node : node.WithChildren([.. node.Children.Select(child => Changed(change(child), change))]);

        /// <summary>Adds or removes rows and columns. The header stays the first row or column, whichever one that is then.</summary>
        internal static NoteNode Edited(NoteNode table, Func<NoteNode, NoteNode> edit)
        {
            var look = Read(table);
            if (!look.HeaderRow && !look.HeaderColumn) return edit(table);
            var plain = new TableAppearance { Lines = look.Lines, Pattern = look.Pattern, Thickness = look.Thickness, Spacing = look.Spacing };
            string? shade = table.Children.SelectMany(g => g.Children).SelectMany(r => r.Children.Prepend(r)).Select(Shade).FirstOrDefault(s => s != null);
            return Apply(edit(Apply(table, plain)), look, shade: shade);
        }

        private static string Padding(TableSpacing spacing) => spacing switch { TableSpacing.Compact => "6,1,6,1", TableSpacing.Roomy => "6,8,6,8", _ => "6,3,6,3" };

        private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

        private static NoteNode Shaded(NoteNode node, string color) => node.WithProperty("Background", new RawXaml(new XElement(Wpf + (node.Kind + ".Background"),
            new XElement(Wpf + "DrawingBrush", new XAttribute("Viewbox", "0,0,17,19"), new XAttribute("ViewboxUnits", "Absolute"),
                new XElement(Wpf + "DrawingBrush.Drawing", new XElement(Wpf + "GeometryDrawing", new XAttribute("Brush", color),
                    new XElement(Wpf + "GeometryDrawing.Geometry", new XElement(Wpf + "RectangleGeometry", new XAttribute("Rect", "0,0,17,19")))))))));

        private static NoteNode Lined(NoteNode node, TableLinePattern pattern, string color)
        {
            if (pattern == TableLinePattern.Solid) return node.With("BorderBrush", color);
            int run = pattern == TableLinePattern.Dotted ? 1 : 4, period = run * 2;
            string tile = $"0,0,{period},{period}";
            XElement Square(string geometry) => new(Wpf + "GeometryDrawing", new XAttribute("Brush", color), new XAttribute("Geometry", geometry));
            return node.WithProperty("BorderBrush", new RawXaml(new XElement(Wpf + (node.Kind + ".BorderBrush"),
                new XElement(Wpf + "DrawingBrush", new XAttribute("TileMode", "Tile"),
                    new XAttribute("Viewport", tile), new XAttribute("ViewportUnits", "Absolute"), new XAttribute("Viewbox", tile), new XAttribute("ViewboxUnits", "Absolute"),
                    new XElement(Wpf + "DrawingBrush.Drawing", new XElement(Wpf + "DrawingGroup",
                        Square($"M0,0 L{run},0 {run},{run} 0,{run} Z"), Square($"M{run},{run} L{period},{run} {period},{period} {run},{period} Z")))))));
        }

        // ---- Columns ----

        // More than any real table has. A damaged note can ask for billions.
        private const int MostColumns = 1000;

        internal static int ColumnCount(NoteNode table)
        {
            var firsts = FirstColumns(table);
            int count = 0;
            for (int g = 0; g < table.Children.Count; g++)
                for (int r = 0; r < table.Children[g].Children.Count; r++)
                {
                    var cells = table.Children[g].Children[r].Children;
                    for (int c = 0; c < cells.Count; c++) count = Math.Max(count, firsts[g][r][c] + Span(cells[c]));
                }
            return Math.Min(MostColumns, count);
        }

        /// <summary>How many rows a cell covers, in its group.</summary>
        internal static int RowSpan(NoteNode cell) => int.TryParse(cell["RowSpan"], out int rows) ? Math.Max(1, Math.Min(1000, rows)) : 1;

        /// <summary>The cell, covering this many rows.</summary>
        internal static NoteNode WithRowSpan(NoteNode cell, int rows) =>
            cell.With("RowSpan", rows > 1 ? rows.ToString(CultureInfo.InvariantCulture) : null);

        /// <summary>The first column of every cell, by group, row and cell, as WPF places them: a cell that spans rows keeps
        /// its columns in the rows below it, within its group, and the cells there start after them. A node never changes,
        /// so each table's map is worked out once and shared: callers read it and never write to it.</summary>
        internal static int[][][] FirstColumns(NoteNode table) => Placed.GetValue(table, Place);

        // Painting a cell selection asks for a cell's column once per block on every frame.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NoteNode, int[][][]> Placed = new();

        private static int[][][] Place(NoteNode table)
        {
            var groups = new int[table.Children.Count][][];
            for (int g = 0; g < groups.Length; g++)
            {
                var rows = table.Children[g].Children;
                groups[g] = new int[rows.Count][];
                var held = new List<(int Column, int Span, int Left)>();
                for (int r = 0; r < rows.Count; r++)
                {
                    var cells = rows[r].Children;
                    var firsts = groups[g][r] = new int[cells.Count];
                    int column = 0;
                    for (int c = 0; c < cells.Count; c++)
                    {
                        // Past every held column this cell would start in, however the spans overlap.
                        for (bool moved = true; moved;)
                        {
                            moved = false;
                            foreach (var h in held)
                                if (column >= h.Column && column < h.Column + h.Span) { column = h.Column + h.Span; moved = true; }
                        }
                        firsts[c] = column;
                        int down = Math.Min(RowSpan(cells[c]), rows.Count - r);
                        if (down > 1) held.Add((column, Span(cells[c]), down));
                        column += Span(cells[c]);
                    }
                    held = [.. held.Select(h => (h.Column, h.Span, h.Left - 1)).Where(h => h.Item3 > 0)];
                }
            }
            return groups;
        }

        /// <summary>How many columns a cell covers.</summary>
        internal static int Span(NoteNode cell) => int.TryParse(cell["ColumnSpan"], out int span) ? Math.Max(1, Math.Min(MostColumns, span)) : 1;

        /// <summary>The width each column was given, and null for one that shares what is left.</summary>
        internal static double?[] Widths(NoteNode table)
        {
            var named = table.Property("Columns")?.Element.Elements().Select(c => (string?)c.Attribute("Width")).ToList() ?? [];
            return [.. Enumerable.Range(0, ColumnCount(table)).Select(i =>
                i < named.Count && double.TryParse(named[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) && IsColumnWidth(width) ? width : (double?)null)];
        }

        /// <summary>The table with a width for each column, or with columns that share the page evenly.</summary>
        internal static NoteNode WithWidths(NoteNode table, IReadOnlyList<double>? widths)
        {
            var old = table.Property("Columns");
            var columns = old?.Element.Elements().Select(c => new XElement(c)).ToList() ?? [];
            for (int i = columns.Count, count = ColumnCount(table); i < count; i++) columns.Add(new XElement(Wpf + "TableColumn"));
            for (int i = 0; i < columns.Count; i++)
                columns[i].SetAttributeValue("Width", widths == null ? "*" : i < widths.Count ? Number(widths[i]) : columns[i].Attribute("Width")?.Value);
            return table.WithProperty("Columns", new RawXaml(new XElement(Wpf + "Table.Columns", columns), old?.Pictures));
        }

        /// <summary>The table with one column at least this wide. The others stay as they are.</summary>
        internal static NoteNode Widened(NoteNode table, int column, double width)
        {
            if (!IsColumnWidth(width) || (Widths(table).ElementAtOrDefault(column) ?? 0) >= width) return table;
            var old = table.Property("Columns");
            var columns = old?.Element.Elements().Select(c => new XElement(c)).ToList() ?? [];
            while (columns.Count <= column) columns.Add(new XElement(Wpf + "TableColumn"));
            columns[column].SetAttributeValue("Width", Number(width));
            return table.WithProperty("Columns", new RawXaml(new XElement(Wpf + "Table.Columns", columns), old?.Pictures));
        }

        /// <summary>The table with one column set to a width. The others stop sharing and take what that leaves.</summary>
        /// <param name="available">How wide the page is.</param>
        internal static NoteNode WithColumnWidth(NoteNode table, int column, double width, double available)
        {
            var given = Widths(table);
            if (!IsColumnWidth(width) || double.IsNaN(available) || double.IsInfinity(available) || column < 0 || column >= given.Length) return table;
            int shared = given.Count(w => w == null);
            double share = shared == 0 ? MinColumn : Math.Max(MinColumn, (available - given.Sum(w => w ?? 0)) / shared);
            double[] widths = [.. given.Select(w => w ?? share)];
            widths[column] = Math.Max(MinColumn, width);
            if (shared > 0)
            {
                double left = Math.Max(MinColumn * (widths.Length - 1), available - widths[column]), others = widths.Sum() - widths[column];
                if (others > 0)
                    for (int i = 0; i < widths.Length; i++)
                        if (i != column) widths[i] = Math.Max(MinColumn, widths[i] * left / others);
            }
            return widths.All(IsColumnWidth) ? WithWidths(table, widths) : table;
        }

        /// <summary>Whether two nodes would be stored the same.</summary>
        internal static bool Same(NoteNode a, NoteNode b) => ReferenceEquals(a, b) ||
            a.Kind == b.Kind && a.Text == b.Text && ReferenceEquals(a.Picture, b.Picture) && ReferenceEquals(a.Raw, b.Raw) &&
            a.Attributes.Count == b.Attributes.Count && a.Attributes.All(one => b.Attributes.Any(other => other.Key == one.Key && other.Value == one.Value)) &&
            a.Properties.Count == b.Properties.Count && a.Properties.All(one => b.Properties.Any(other => XNode.DeepEquals(one.Element, other.Element))) &&
            a.Children.Count == b.Children.Count && a.Children.Zip(b.Children, Same).All(same => same);
    }
}
