namespace KillerNotes.Documents
{
    // A selection that starts in one cell of a table and ends in another takes the block of cells between them,
    // as a word processor's does, and not every cell that comes in between in reading order.
    internal sealed partial class NoteEditor
    {
        /// <summary>The table a selection from one of its cells to another lies in, by path and depth, and the rows
        /// and columns of the block it covers. Null when the selection does not go from cell to cell of one table.</summary>
        internal (int[] Path, int Depth, int Top, int Bottom, int Left, int Right)? CellBlock
        {
            get
            {
                if (!HasSelection) return null;
                var (a, b) = (Blocks[Anchor.Block].Path, Blocks[Caret.Block].Path);
                // The innermost table both ends are in, with each end in a different cell of it.
                for (int depth = Math.Min(a.Length, b.Length) - 1; depth >= 3; depth--)
                {
                    if (NoteTree.At(_note, a, depth).Kind != NodeKind.TableCell || NoteTree.At(_note, b, depth).Kind != NodeKind.TableCell) continue;
                    if (!a.Take(depth - 3).SequenceEqual(b.Take(depth - 3))) continue;
                    if (a.Take(depth).SequenceEqual(b.Take(depth))) return null;   // one cell, so the text in it
                    var table = NoteTree.At(_note, a, depth - 3);
                    var (from, to) = (Spot(table, a, depth), Spot(table, b, depth));
                    int top = Math.Min(from.Row, to.Row), bottom = Math.Max(from.Row, to.Row);
                    var (left, right) = Widened(table, top, bottom, Math.Min(from.Left, to.Left), Math.Max(from.Right, to.Right));
                    return (a, depth - 3, top, bottom, left, right);
                }
                return null;
            }
        }

        /// <summary>The columns of a block, with room for every merged cell that reaches into it. A cell is taken whole or not
        /// at all, and the rows stay equally wide.</summary>
        private static (int Left, int Right) Widened(NoteNode table, int top, int bottom, int left, int right)
        {
            var firsts = NoteTableStyle.FirstColumns(table);
            var spans = new List<(int From, int To)>();
            int row = 0;
            for (int g = 0; g < table.Children.Count; g++)
                for (int r = 0; r < table.Children[g].Children.Count; r++, row++)
                {
                    if (row < top || row > bottom) continue;
                    var cells = table.Children[g].Children[r].Children;
                    for (int c = 0; c < cells.Count; c++)
                        if (NoteTableStyle.Span(cells[c]) is > 1 and int span) spans.Add((firsts[g][r][c], firsts[g][r][c] + span - 1));
                }
            // One merged cell can let the block reach the next one.
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var (from, to) in spans)
                    if (from <= right && to >= left && (from < left || to > right)) (left, right, grew) = (Math.Min(left, from), Math.Max(right, to), true);
            }
            return (left, right);
        }

        /// <summary>The blocks a command on the selected lines is for: those in the chosen cells, or else all from the first
        /// selected line to the last.</summary>
        internal IReadOnlyList<int> SelectedBlocks => CellBlock is { } cells ? BlocksIn(cells) : [.. Enumerable.Range(Start.Block, LastSelected - Start.Block + 1)];

        private List<int> BlocksIn((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) cells) =>
            [.. Enumerable.Range(0, Blocks.Count).Where(i => InCellBlock(cells, i))];

        /// <summary>The selected part of each block that has any. A chosen cell is taken whole, wherever in it the selection
        /// began or ended.</summary>
        private IEnumerable<(int Block, int From, int To)> SelectedParts()
        {
            if (CellBlock is { } cells) return BlocksIn(cells).Select(i => (i, 0, Blocks[i].Length));
            var (start, end) = (Start, End);
            return Enumerable.Range(start.Block, end.Block - start.Block + 1)
                .Select(i => (i, i == start.Block ? start.Offset : 0, i == end.Block ? end.Offset : Blocks[i].Length));
        }

        /// <summary>How many table cells there are around a block inside the chosen cell it is in.</summary>
        internal int CellsWithin((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) cells, int block)
        {
            var path = Blocks[block].Path;
            return Enumerable.Range(cells.Depth + 4, Math.Max(0, path.Length - cells.Depth - 4)).Count(depth => NoteTree.At(_note, path, depth).Kind == NodeKind.TableCell);
        }

        /// <summary>Whether a block of the note is in one of the cells of a block of cells.</summary>
        internal bool InCellBlock((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) cells, int block) =>
            Covers(_note, cells, Blocks[block].Path);

        private static bool Covers(NoteNode note, (int[] Path, int Depth, int Top, int Bottom, int Left, int Right) cells, int[] path)
        {
            int depth = cells.Depth + 3;
            if (path.Length <= depth - 1 || !path.Take(cells.Depth).SequenceEqual(cells.Path.Take(cells.Depth))) return false;
            var (row, left, right) = Spot(NoteTree.At(note, cells.Path, cells.Depth), path, depth);
            return row >= cells.Top && row <= cells.Bottom && right >= cells.Left && left <= cells.Right;
        }

        /// <summary>The row a cell is on, counted down the whole table, and the columns it covers.</summary>
        private static (int Row, int Left, int Right) Spot(NoteNode table, int[] path, int depth)
        {
            int group = path[depth - 3], row = path[depth - 2], cell = path[depth - 1];
            int above = table.Children.Take(group).Sum(g => g.Children.Count);
            var cells = table.Children[group].Children[row].Children;
            int left = NoteTableStyle.FirstColumns(table)[group][row][cell];
            return (above + row, left, left + NoteTableStyle.Span(cells[cell]) - 1);
        }

        /// <summary>A block of every cell is the table, which goes as a whole.</summary>
        private bool WholeTable((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) block)
        {
            var table = NoteTree.At(_note, block.Path, block.Depth);
            return block.Top == 0 && block.Bottom == table.Children.Sum(g => g.Children.Count) - 1
                && block.Left == 0 && block.Right == NoteTableStyle.ColumnCount(table) - 1;
        }

        /// <summary>Takes out the table a block of all its cells is in, from the start of its first cell to the end of its last.</summary>
        private bool DeleteTableOf((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) block, string? typing = null)
        {
            var inside = Enumerable.Range(0, Blocks.Count).Where(i => Blocks[i].Path.Length > block.Depth
                && Blocks[i].Path.Take(block.Depth).SequenceEqual(block.Path.Take(block.Depth))).ToList();
            return Delete(new(inside[0], 0), new(inside[^1], Blocks[inside[^1]].Length), typing);
        }

        /// <summary>Empties the cells of a block and leaves the rest of the table as it was.</summary>
        private bool DeleteCells((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) block, string? typing = null)
        {
            var table = NoteTree.At(_note, block.Path, block.Depth);
            var firsts = NoteTableStyle.FirstColumns(table);
            int row = 0;
            var groups = table.Children.Select((group, g) => group.WithChildren([.. group.Children.Select((line, r) =>
            {
                bool inside = row >= block.Top && row <= block.Bottom;
                row++;
                if (!inside) return line;
                return line.WithChildren([.. line.Children.Select((cell, c) =>
                {
                    int left = firsts[g][r][c];
                    return left <= block.Right && left + NoteTableStyle.Span(cell) - 1 >= block.Left ? Emptied(cell) : cell;
                })]);
            })])).ToList();
            // The caret goes to the first of the emptied cells, wherever the selection started.
            var note = ReplaceAt(block.Path, block.Depth, table.WithChildren(groups));
            var lines = NoteTree.BlocksOf(note);
            int first = Enumerable.Range(0, lines.Count).First(i => Covers(note, block, lines[i].Path));
            return Commit(note, new(first, 0), typing);
        }

        /// <summary>A cell with nothing in it but one line, which keeps the look of its first line so that typing in a
        /// bold header stays bold. Its spans stay, so the table keeps its shape. An empty cell is left as it is.</summary>
        private static NoteNode Emptied(NoteNode cell)
        {
            if (cell.Children is [{ Kind: NodeKind.Paragraph } only] && NoteInlines.Length(only) == 0) return cell;
            var line = cell.Children.FirstOrDefault(b => b.Kind == NodeKind.Paragraph) ?? NoteNode.Paragraph();
            var run = NoteInlines.Runs(line).FirstOrDefault();
            return cell.WithChildren([line.WithChildren(run == null ? [] : [run.WithText("")])]);
        }

        /// <summary>The cells of a block, as a table of their own.</summary>
        private NoteNode CopyCells((int[] Path, int Depth, int Top, int Bottom, int Left, int Right) block)
        {
            var table = NoteTree.At(_note, block.Path, block.Depth);
            var firsts = NoteTableStyle.FirstColumns(table);
            int row = 0;
            var groups = new List<NoteNode>();
            for (int g = 0; g < table.Children.Count; g++)
            {
                var group = table.Children[g];
                var rows = new List<NoteNode>();
                for (int r = 0; r < group.Children.Count; r++)
                {
                    var line = group.Children[r];
                    if (row >= block.Top && row <= block.Bottom)
                    {
                        var cells = new List<(int Column, NoteNode Cell)>();
                        for (int c = 0; c < line.Children.Count; c++)
                        {
                            var cell = line.Children[c];
                            int column = firsts[g][r][c], span = NoteTableStyle.Span(cell);
                            if (column > block.Right || column + span - 1 < block.Left) continue;
                            // A cell that spans rows ends with the rows taken.
                            int down = NoteTableStyle.RowSpan(cell), left = Math.Min(group.Children.Count - r, block.Bottom - row + 1);
                            cells.Add((column, down > left ? NoteTableStyle.WithRowSpan(cell, left) : cell));
                        }
                        // An empty cell stands in for one that reaches down from above the block, so the others keep their columns.
                        for (int up = 1; up <= r; up++)
                        {
                            if (row - up >= block.Top) continue;
                            var above = group.Children[r - up].Children;
                            for (int c = 0; c < above.Count; c++)
                            {
                                if (NoteTableStyle.RowSpan(above[c]) <= up) continue;
                                int column = firsts[g][r - up][c], end = Math.Min(block.Right, column + NoteTableStyle.Span(above[c]) - 1);
                                for (int at = Math.Max(block.Left, column); at <= end; at++) cells.Add((at, EmptyLike(above[c])));
                            }
                        }
                        rows.Add(line.WithChildren([.. cells.OrderBy(c => c.Column).Select(c => c.Cell)]));
                    }
                    row++;
                }
                if (rows.Count > 0) groups.Add(group.WithChildren(rows));
            }
            // The columns taken keep their own widths; where the table shares out its width, so does the copy.
            var widths = NoteTableStyle.Widths(table);
            bool sized = widths.Length > block.Right && widths.All(w => w != null);
            var copy = NoteTableStyle.WithWidths(table.WithChildren(groups),
                sized ? [.. widths.Skip(block.Left).Take(block.Right - block.Left + 1).Select(w => w!.Value)] : null);
            return _note.WithChildren([copy]);
        }
    }
}
