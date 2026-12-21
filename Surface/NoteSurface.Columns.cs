using Avalonia;
using Avalonia.Input;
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

        // ---- Dragging a column's wall ----

        private const double WallReach = 5;   // how near the mouse has to be to a wall to take it, as on Windows

        /// <summary>The column whose closing wall is under a point on the surface, with the first line of its cell
        /// there, the widths its table's columns have now and which way the table reads. Null where there is no wall, or one that a cell over two columns hides.</summary>
        internal (int Block, int Column, double Width, double[] Widths, bool Leftward)? ColumnWallAt(Point point)
        {
            CatchUp();
            double y = point.Y + _offset;
            if (_blocks.Count == 0 || y >= _tops[^1]) return null;
            int element = ElementAt(Math.Max(y, Top));
            var layout = Sure(element);
            var inside = new Point(point.X - TextLeft, y - _tops[element]);
            // On the text beside a wall, a click places the caret there instead.
            if (layout.Places.Any(p => p.Rect.Inflate(1).Contains(inside))) return null;
            // A column's wall is on the side its text ends: the right, or the left in a table that reads leftward.
            // The innermost cell comes first.
            foreach (var near in layout.Places.Where(p => p.Cell is { } cell && inside.Y >= cell.Y && inside.Y < cell.Bottom
                    && (Math.Abs(inside.X - cell.Right) <= WallReach || Math.Abs(inside.X - cell.X) <= WallReach))
                .OrderBy(p => p.Cell!.Value.Width * p.Cell.Value.Height))
                if (Wall(layout, _firsts[element] + near.Block, near.Cell!.Value, inside.X) is { } found) return found;
            return null;
        }

        private (int Block, int Column, double Width, double[] Widths, bool Leftward)? Wall(BlockLayout layout, int block, Rect wall, double x)
        {
            var path = Editor.Blocks[block].Path;
            int depth = NoteTree.DepthOf(Editor.Note, path, NodeKind.TableCell);
            if (depth < 3) return null;
            var row = NoteTree.At(Editor.Note, path, depth - 1);
            var cell = row.Children[path[depth - 1]];
            if (NoteTableStyle.Span(cell) != 1) return null;
            int column = NoteTableStyle.FirstColumns(NoteTree.At(Editor.Note, path, depth - 3))[path[depth - 3]][path[depth - 2]][path[depth - 1]];
            // The widths the columns have on screen, so that moving one wall leaves the others where they are.
            if (!layout.Tables.TryGetValue(NoteTree.At(Editor.Note, path, depth - 3), out var table) || column >= table.Widths.Length) return null;
            if (Math.Abs(x - (table.Leftward ? wall.X : wall.Right)) > WallReach) return null;
            return (block, column, wall.Width, table.Widths, table.Leftward);
        }

        private (int Column, double StartX, double StartWidth, double[] Widths, bool Leftward, NoteNode? Changed)? _wall;

        /// <summary>A press on a column's wall takes it. The caret goes into the column's cell, for the table it is in.</summary>
        private bool PressWall(PointerPressedEventArgs e)
        {
            if (!MovesPictures || IsReadOnly || ColumnWallAt(e.GetPosition(this)) is not { } wall) return false;
            Editor.MoveTo(new(wall.Block, 0));
            _followCaret = false;   // the wall stays under the mouse
            _wall = (wall.Column, e.GetPosition(this).X, wall.Width, [.. wall.Widths], wall.Leftward, null);
            e.Pointer.Capture(this);
            return true;
        }

        /// <summary>The table is shown with the column at its new width while the wall is held.</summary>
        private bool MoveWall(PointerEventArgs e)
        {
            if (_wall is not { } wall) return false;
            if (Editor.CaretTable is not { } table) return true;
            double width = Math.Max(NoteTableStyle.MinColumn, wall.StartWidth + (e.GetPosition(this).X - wall.StartX) * (wall.Leftward ? -1 : 1));
            if (wall.Changed != null && NoteTableStyle.Widths(wall.Changed)[wall.Column] == width) return true;   // nothing new to show
            var widths = (double[])wall.Widths.Clone();
            widths[wall.Column] = width;
            var changed = NoteTableStyle.WithWidths(table, widths);
            Show(WallCursor);   // an edit in the middle puts the text pointer back
            _wall = wall with { Changed = changed };
            Preview(Editor.WithCaretTable(changed));
            return true;
        }

        /// <summary>Letting go keeps the width, as one step to undo.</summary>
        private bool ReleaseWall(bool keep)
        {
            if (_wall is not { } wall) return false;
            _wall = null;
            Preview(null);
            if (keep && wall.Changed is { } changed) Editor.SetCaretTable(changed);
            return true;
        }

        private static readonly Cursor WallCursor = new(StandardCursorType.SizeWestEast);

        private static double Beside(NoteNode node)
        {
            var (edge, padding) = (CharacterLook.Sides(node["BorderThickness"]), CharacterLook.Sides(node["Padding"]));
            return edge.Left + edge.Right + padding.Left + padding.Right;
        }
    }
}
