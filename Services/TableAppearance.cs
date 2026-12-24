using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace KillerNotes.Services
{
    // TableAppearance itself is in the engine, and so is the same work on the engine's own notes (NoteTableStyle.cs).
    internal static partial class TableStyle
    {
        internal static void ApplyAppearance(Table table, TableAppearance appearance)
        {
            double thickness = appearance.Lines == TableLines.Thick ? 2 : appearance.Thickness;
            var (outer, inner) = Borders(appearance.Lines == TableLines.Thick ? TableLines.Grid : appearance.Lines);
            table.BorderThickness = Scale(outer, thickness);
            foreach (TableCell cell in Cells(table)) cell.BorderThickness = Scale(inner, thickness);
            ApplySpacing(table, appearance.Spacing);
            ApplyPattern(table, appearance.Pattern);
            ApplyHeaders(table, appearance.HeaderRow, appearance.HeaderColumn);
        }

        internal static TableAppearance ReadAppearance(Table table)
        {
            var rows = table.RowGroups.SelectMany(g => g.Rows).ToArray();
            TableCell? first = rows.FirstOrDefault()?.Cells.FirstOrDefault();
            Thickness outer = table.BorderThickness;
            Thickness inner = first?.BorderThickness ?? new Thickness(0);
            double thickness = Math.Max(MaxEdge(outer), MaxEdge(inner));
            var lines = outer == new Thickness(0) && inner == new Thickness(0) ? TableLines.None
                : outer.Left > 0 && outer.Top > 0 && outer.Right > 0 && outer.Bottom > 0 && inner == new Thickness(0) ? TableLines.Outline
                : outer.Left == 0 && outer.Top > 0 && inner.Right == 0 && inner.Bottom > 0 ? TableLines.Rows
                : TableLines.Grid;
            return new TableAppearance { Pattern = ReadPattern(table.BorderBrush), Lines = lines,
                Thickness = thickness > 0 ? thickness : 1, Spacing = ReadSpacing(table),
                HeaderRow = rows.Length > 0 && HasHeaderFormat(rows[0]),
                HeaderColumn = rows.Length > 0 && rows.All(r => r.Cells.Count > 0 && HasHeaderFormat(r.Cells[0])) };
        }

        private static Thickness Scale(Thickness value, double scale) =>
            new(value.Left * scale, value.Top * scale, value.Right * scale, value.Bottom * scale);

        private static double MaxEdge(Thickness value) => Math.Max(Math.Max(value.Left, value.Top), Math.Max(value.Right, value.Bottom));

        // This native drawing survives note serialization and identifies owned header shading.
        // Ordinary bold, colored rows keep their chosen backgrounds when a note is reopened.
        private static bool HasHeaderFormat(TextElement element) =>
            element.FontWeight == FontWeights.Bold && element.Background is DrawingBrush {
                Viewbox: { X: 0, Y: 0, Width: 17, Height: 19 }, ViewboxUnits: BrushMappingMode.Absolute,
                Drawing: GeometryDrawing { Geometry: RectangleGeometry { Rect: { X: 0, Y: 0, Width: 17, Height: 19 } } } };

        // Parsed once per thread, then cloned: each cell needs its own unfrozen brush for the
        // theme reference to resolve against, but parsing the markup for every cell on every
        // preview change, structural edit and note load was the slow part. Per thread, because an
        // unfrozen brush belongs to the thread that made it and the vault export renders notes
        // on a thread of its own.
        [ThreadStatic] private static Brush? _headerBrush;
        [ThreadStatic] private static Brush?[]? _patternBrushes;

        private static Brush HeaderBrush() => (_headerBrush ??= ParseHeaderBrush()).Clone();

        private static Brush ParseHeaderBrush() => (Brush)XamlReader.Parse(@"<DrawingBrush
            xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
            Viewbox='0,0,17,19' ViewboxUnits='Absolute' Stretch='Fill'>
            <DrawingBrush.Drawing><GeometryDrawing Brush='{DynamicResource TableHeaderBrush}'>
            <GeometryDrawing.Geometry><RectangleGeometry Rect='0,0,17,19'/></GeometryDrawing.Geometry>
            </GeometryDrawing></DrawingBrush.Drawing></DrawingBrush>");

        private static void ApplyHeaders(Table table, bool headerRow, bool headerColumn)
        {
            TableAppearance before = ReadAppearance(table);
            var rows = table.RowGroups.SelectMany(g => g.Rows).ToArray();
            if (rows.Length == 0) return;
            if (headerRow)
            {
                rows[0].FontWeight = FontWeights.Bold;
                rows[0].Background = HeaderBrush();
            }
            else if (before.HeaderRow)
            {
                rows[0].ClearValue(TextElement.FontWeightProperty);
                rows[0].ClearValue(TextElement.BackgroundProperty);
            }
            foreach (TableRow row in rows)
            {
                if (row.Cells.Count == 0) continue;
                TableCell cell = row.Cells[0];
                if (headerColumn)
                {
                    cell.FontWeight = FontWeights.Bold;
                    cell.Background = HeaderBrush();
                }
                else if (before.HeaderColumn)
                {
                    cell.ClearValue(TextElement.FontWeightProperty);
                    cell.ClearValue(TextElement.BackgroundProperty);
                }
            }
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Cells.Count; c++)
                    if ((headerRow && r == 0) || (headerColumn && c == 0))
                    {
                        TableCell cell = rows[r].Cells[c];
                        if (cell.ReadLocalValue(TextElement.FontWeightProperty) != DependencyProperty.UnsetValue &&
                            cell.FontWeight != FontWeights.Bold)
                            cell.ClearValue(TextElement.FontWeightProperty);
                        for (TextPointer? at = cell.ContentStart; at != null && at.CompareTo(cell.ContentEnd) < 0;
                             at = at.GetNextContextPosition(LogicalDirection.Forward))
                            if (at.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart &&
                                at.GetAdjacentElement(LogicalDirection.Forward) is TextElement element &&
                                element.ReadLocalValue(TextElement.FontWeightProperty) != DependencyProperty.UnsetValue &&
                                element.FontWeight != FontWeights.Bold)
                                element.ClearValue(TextElement.FontWeightProperty);
                    }
            // The note editor styles every Paragraph as Normal, and a style setter outranks the
            // weight a header row or cell passes down, so header paragraphs carry Bold themselves.
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Cells.Count; c++)
                {
                    bool header = (headerRow && r == 0) || (headerColumn && c == 0);
                    bool wasHeader = (before.HeaderRow && r == 0) || (before.HeaderColumn && c == 0);
                    if (header || wasHeader) SetHeaderParagraphWeight(rows[r].Cells[c], header);
                }
        }

        private static void SetHeaderParagraphWeight(TableCell cell, bool header)
        {
            foreach (Paragraph paragraph in Lines(cell))
                if (header) paragraph.FontWeight = FontWeights.Bold;
                else if (paragraph.ReadLocalValue(TextElement.FontWeightProperty) is FontWeight weight && weight == FontWeights.Bold)
                    paragraph.ClearValue(TextElement.FontWeightProperty);
        }

        private static IEnumerable<Paragraph> Lines(TableCell cell)
        {
            for (TextPointer? at = cell.ContentStart; at != null && at.CompareTo(cell.ContentEnd) < 0;
                 at = at.GetNextContextPosition(LogicalDirection.Forward))
                if (at.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart &&
                    at.GetAdjacentElement(LogicalDirection.Forward) is Paragraph paragraph)
                    yield return paragraph;
        }

        internal static void RestoreGridBrushes(Table table)
        {
            TableAppearance appearance = ReadAppearance(table);
            ApplyPattern(table, ReadPattern(table.BorderBrush));
            if (appearance.HeaderRow || appearance.HeaderColumn)
                ApplyHeaders(table, appearance.HeaderRow, appearance.HeaderColumn);
            BoldLines(table);
        }

        /// <summary>A header from markdown or a web page is bold on its cells only. The editor's style for a Paragraph
        /// outranks that, and WPF's writers leave a line's weight out when its cell has the same. So the weight goes
        /// from the cell to its lines. A line with a weight of its own keeps it.</summary>
        internal static void BoldLines(Table table)
        {
            foreach (TableCell cell in Cells(table))
            {
                if (cell.ReadLocalValue(TextElement.FontWeightProperty) is not FontWeight weight || weight != FontWeights.Bold || HasHeaderFormat(cell)) continue;
                foreach (Paragraph line in Lines(cell))
                    if (line.ReadLocalValue(TextElement.FontWeightProperty) == DependencyProperty.UnsetValue) line.FontWeight = FontWeights.Bold;
                cell.ClearValue(TextElement.FontWeightProperty);
            }
        }

        private static TableLinePattern ReadPattern(Brush brush)
        {
            if (brush is not DrawingBrush { TileMode: TileMode.Tile, ViewportUnits: BrushMappingMode.Absolute,
                Drawing: DrawingGroup group } drawing || group.Children.Count != 2) return TableLinePattern.Solid;
            return drawing.Viewport.Width == 8 && drawing.Viewport.Height == 8 ? TableLinePattern.Dashed
                : drawing.Viewport.Width == 2 && drawing.Viewport.Height == 2 ? TableLinePattern.Dotted
                : TableLinePattern.Solid;
        }

        private static Brush PatternBrush(TableLinePattern pattern) =>
            ((_patternBrushes ??= new Brush?[3])[(int)pattern] ??= ParsePatternBrush(pattern)).Clone();

        private static Brush ParsePatternBrush(TableLinePattern pattern)
        {
            // A native tiled brush survives rich-note serialization without custom metadata.
            // Alternating squares give either edge direction the same repeating dash and gap.
            int run = pattern == TableLinePattern.Dotted ? 1 : 4;
            int period = run * 2;
            string markup = FormattableString.Invariant($@"<DrawingBrush xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                TileMode='Tile' Viewport='0,0,{period},{period}' ViewportUnits='Absolute' Viewbox='0,0,{period},{period}' ViewboxUnits='Absolute'>
                <DrawingBrush.Drawing><DrawingGroup>
                <GeometryDrawing Brush='{{DynamicResource TextBrush}}' Geometry='M0,0 H{run} V{run} H0 Z'/>
                <GeometryDrawing Brush='{{DynamicResource TextBrush}}' Geometry='M{run},{run} H{period} V{period} H{run} Z'/>
                </DrawingGroup></DrawingBrush.Drawing></DrawingBrush>");
            return (Brush)XamlReader.Parse(markup);
        }

        private static void ApplyPattern(Table table, TableLinePattern pattern)
        {
            if (pattern == TableLinePattern.Solid)
                table.SetResourceReference(Table.BorderBrushProperty, "TextBrush");
            else table.BorderBrush = PatternBrush(pattern);
            foreach (TableCell cell in Cells(table))
                if (pattern == TableLinePattern.Solid)
                    cell.SetResourceReference(TableCell.BorderBrushProperty, "TextBrush");
                else cell.BorderBrush = PatternBrush(pattern);
        }
    }
}
