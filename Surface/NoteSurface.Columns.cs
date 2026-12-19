using KillerNotes.Documents;

namespace KillerNotes.Surface
{
    // How wide the columns of a table have to be for their text.
    internal sealed partial class NoteSurface
    {
        /// <summary>The width of the page between its margins.</summary>
        internal double PageRoom => Math.Max(40, Paper - Left - Right);

        /// <summary>For each column of the table around the caret, the width at which none of its lines wrap.</summary>
        /// <param name="table">That table, perhaps in another look.</param>
        internal double[] FitColumns(NoteNode table)
        {
            // What is around the table passes its font down to it.
            var look = Look.Plain.Inside(_shown);
            var path = Editor.Blocks[Editor.Caret.Block].Path;
            int depth = NoteTree.DepthOf(Editor.Note, path, NodeKind.TableCell) - 3;
            for (int i = 1; i < depth; i++) look = look.Inside(NoteTree.At(Editor.Note, path, i));
            look = look.Inside(table);

            var widths = new double[NoteTableStyle.ColumnCount(table)];
            foreach (var group in table.Children)
                foreach (var row in group.Children)
                    for (int i = 0; i < row.Children.Count && i < widths.Length; i++)
                    {
                        var cell = row.Children[i];
                        double width = Widest(cell, look.Inside(group).Inside(row).Inside(cell)) + Beside(cell) + 4;
                        widths[i] = Math.Max(widths[i], Math.Min(NoteTableStyle.MaxColumn, Math.Ceiling(width)));
                    }
            return [.. widths.Select(w => Math.Max(NoteTableStyle.MinColumn, w))];
        }

        private double Widest(NoteNode node, CharacterLook look)
        {
            double width = 0;
            foreach (var child in node.Children)
            {
                var margin = CharacterLook.Sides(child["Margin"]);
                var inside = look.Inside(child);
                double content = child.Kind switch
                {
                    NodeKind.Paragraph => new ParagraphLayout(child.With("TextAlignment", null), look, Look, NoteTableStyle.MaxColumn).Longest,
                    NodeKind.List => BlockLayout.ListIndent + child.Children.Select(item => Widest(item, inside.Inside(item))).DefaultIfEmpty(0).Max(),
                    NodeKind.Table => child.Children.SelectMany(g => g.Children).Select(row => row.Children.Sum(cell => Widest(cell, inside.Inside(row).Inside(cell)) + Beside(cell)))
                        .DefaultIfEmpty(0).Max(),
                    _ when NoteTree.Holds(child.Kind) => Widest(child, inside),
                    _ => new NoteImage(child, NoteTableStyle.MaxColumn, Look).Size.Width,
                };
                width = Math.Max(width, content + margin.Left + margin.Right + Beside(child));
            }
            return width;
        }

        private static double Beside(NoteNode node)
        {
            var (edge, padding) = (CharacterLook.Sides(node["BorderThickness"]), CharacterLook.Sides(node["Padding"]));
            return edge.Left + edge.Right + padding.Left + padding.Right;
        }
    }
}
