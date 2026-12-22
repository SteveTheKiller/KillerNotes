namespace KillerNotes.Documents
{
    // Rows and cells pasted from a web page, a spreadsheet or plain text (TableGrid.cs).
    internal sealed partial class NoteEditor
    {
        /// <summary>Puts a copied grid into the note as one undo step: from the caret's cell on when it is in a
        /// table, which grows to hold it, and as a new table otherwise.</summary>
        /// <param name="look">How a new table looks, when that is not a plain grid.</param>
        internal bool PasteGrid(IReadOnlyList<string[]> grid, string gridColor = "#FF808080", Services.TableAppearance? look = null, string? shade = null)
        {
            if (IsReadOnly || grid.Count == 0 || grid.Max(r => r.Length) is not (> 0 and var width)) return false;
            Group(() =>
            {
                if (CellBlock is { } cells) MoveTo(new(Enumerable.Range(0, Blocks.Count).First(i => InCellBlock(cells, i)), 0));
                else if (NoteTree.DepthOf(_note, Blocks[Start.Block].Path, NodeKind.TableCell) >= 3) MoveTo(Start);
                else
                {
                    DeleteSelection();
                    // An empty line takes the table in its place above it.
                    var line = Blocks[Caret.Block];
                    bool above = line.Path.Length == 1 && line.IsParagraph && line.Length == 0, last = line.Path[0] == _note.Children.Count - 1;
                    if (!InsertTable(grid.Count, width, gridColor, look, shade)) return;
                    if (above)
                    {
                        int at = line.Path[0];
                        var blocks = _note.Children.ToList();
                        (blocks[at], blocks[at + 1]) = (blocks[at + 1], blocks[at]);
                        if (last) blocks.RemoveRange(at + 2, blocks.Count - at - 2);   // the line a table at the end gets under it
                        CommitTable(_note.WithChildren(blocks), [at], 1);
                    }
                }
                FillCells(grid, width);
            });
            return true;
        }

        private void FillCells(IReadOnlyList<string[]> grid, int width)
        {
            if (Cell() is not { } c) return;
            int group = c.Path[c.Depth - 3], top = c.Path[c.Depth - 2];
            int left = NoteTableStyle.FirstColumns(NoteTree.At(_note, c.Path, c.Depth - 3))[group][top][c.Path[c.Depth - 1]];
            var note = EditTable(c, table => Filled(table, grid, width, group, top, left));

            // The caret goes behind the last of what was pasted.
            int[] end = [.. c.Path.Take(c.Depth)];
            int bottom = top + grid.Count - 1, right = left + Math.Max(1, grid[grid.Count - 1].Length) - 1;
            var placed = NoteTableStyle.FirstColumns(NoteTree.At(note, c.Path, c.Depth - 3))[group][bottom];
            (end[c.Depth - 2], end[c.Depth - 1]) = (bottom, Math.Max(0, Array.FindLastIndex(placed, column => column <= right)));
            if (!CommitTable(note, end, c.Depth)) return;
            int last = Caret.Block;
            while (last + 1 < Blocks.Count && NoteTree.SameCell(_note, Blocks[Caret.Block], Blocks[last + 1])) last++;
            MoveTo(new(last, int.MaxValue));
        }

        private static NoteNode Filled(NoteNode table, IReadOnlyList<string[]> grid, int width, int group, int top, int left)
        {
            var any = table.Children.SelectMany(g => g.Children).SelectMany(r => r.Children).First();
            int columns = NoteTableStyle.ColumnCount(table), extra = left + width - columns;
            if (extra > 0)
            {
                // A row that cells from above cover whole has none of its own.
                table = ChangeRows(table, row => row.WithChildren([.. row.Children, .. Enumerable.Repeat(EmptyLike(row.Children.LastOrDefault() ?? any), extra)]));
                columns += extra;
                table = ChangeColumns(table, all =>
                {
                    var last = all[all.Count - 1];
                    for (int i = 0; i < extra; i++) last.AddAfterSelf(new System.Xml.Linq.XElement(last));
                });
            }

            // Each row's cells by the column they are in. A span past the last row ends there, so that it doesn't
            // grow with the table.
            var rows = table.Children[group].Children.ToList();
            var firsts = NoteTableStyle.FirstColumns(table)[group];
            int before = rows.Count;
            var cells = rows.Select((row, r) => row.Children.Select((cell, c) => (Column: firsts[r][c],
                Cell: NoteTableStyle.RowSpan(cell) > before - r ? NoteTableStyle.WithRowSpan(cell, before - r) : cell))
                .ToDictionary(c => c.Column, c => c.Cell)).ToList();
            while (rows.Count < top + grid.Count)
            {
                rows.Add(rows[rows.Count - 1]);
                cells.Add(Enumerable.Range(0, columns).ToDictionary(c => c,
                    c => EmptyLike(cells[before - 1].TryGetValue(c, out var over) ? over : cells[before - 1].Values.FirstOrDefault() ?? any)));
            }

            // Every pasted cell needs one of its own, so a merged cell under more than one of them, or one that only
            // reaches in from outside, comes apart.
            bool Pasted(int r, int c) => r >= top && r < top + grid.Count && c >= left && c < left + grid[r - top].Length;
            for (int r = 0; r < before; r++)
                foreach (var (column, cell) in cells[r].Select(c => (c.Key, c.Value)).ToList())
                {
                    int down = NoteTableStyle.RowSpan(cell), across = NoteTableStyle.Span(cell);
                    if (down * across == 1) continue;
                    var covered = Enumerable.Range(r, down).SelectMany(y => Enumerable.Range(column, across).Select(x => (Row: y, Column: x))).ToList();
                    int under = covered.Count(c => Pasted(c.Row, c.Column));
                    if (under == 0 || (under == 1 && Pasted(r, column))) continue;
                    cells[r][column] = cell.With("RowSpan", null).With("ColumnSpan", null);
                    foreach (var (y, x) in covered)
                        if (!cells[y].ContainsKey(x)) cells[y][x] = EmptyLike(cell);
                }

            var held = new Dictionary<int, int>();   // by column, the rows a cell above still covers
            for (int r = 0; r < rows.Count; r++)
            {
                var row = cells[r];
                if (r >= top && r < top + grid.Count)
                    for (int i = 0; i < grid[r - top].Length; i++)
                        row[left + i] = WithText(row.TryGetValue(left + i, out var old) ? old : EmptyLike(row.Values.LastOrDefault() ?? any), grid[r - top][i]);
                // A short row gets the cells it lacks before its last one, which would move over otherwise.
                int end = row.Count == 0 ? 0 : row.Keys.Max();
                for (int c = 0; c < end; c++)
                {
                    if (held.TryGetValue(c, out int down) && down > 0) continue;
                    if (row.TryGetValue(c, out var here)) c += NoteTableStyle.Span(here) - 1;
                    else row[c] = EmptyLike(row.Values.FirstOrDefault() ?? any);
                }
                foreach (int c in held.Keys.ToList()) held[c]--;
                foreach (var c in row)
                    for (int x = 0; x < NoteTableStyle.Span(c.Value); x++)
                        held[c.Key + x] = Math.Max(held.TryGetValue(c.Key + x, out int now) ? now : 0, NoteTableStyle.RowSpan(c.Value) - 1);
                rows[r] = rows[r].WithChildren([.. row.OrderBy(c => c.Key).Select(c => c.Value)]);
            }
            var groups = table.Children.ToList();
            groups[group] = groups[group].WithChildren(rows);
            return table.WithChildren(groups);
        }

        /// <summary>A cell with other text, a line of the note for each line of it, in the look of the old text.</summary>
        private static NoteNode WithText(NoteNode cell, string text)
        {
            var line = EmptyLike(cell).Children[0];
            var run = NoteInlines.Runs(line).FirstOrDefault() ?? NoteNode.Run("");
            return cell.WithChildren([.. text.Split('\n').Select(t => line.WithChildren([run.WithText(t)]))]);
        }
    }
}
