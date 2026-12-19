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
                if (NoteTree.DepthOf(_note, Blocks[Start.Block].Path, NodeKind.TableCell) >= 3) MoveTo(Start);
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
            int group = c.Path[c.Depth - 3], top = c.Path[c.Depth - 2], left = c.Path[c.Depth - 1];
            var note = EditTable(c, table => Filled(table, grid, width, group, top, left));

            // The caret goes behind the last of what was pasted.
            int[] end = [.. c.Path.Take(c.Depth)];
            (end[c.Depth - 2], end[c.Depth - 1]) = (top + grid.Count - 1, left + grid[grid.Count - 1].Length - 1);
            if (!CommitTable(note, end, c.Depth)) return;
            int last = Caret.Block;
            while (last + 1 < Blocks.Count && NoteTree.SameCell(_note, Blocks[Caret.Block], Blocks[last + 1])) last++;
            MoveTo(new(last, int.MaxValue));
        }

        private static NoteNode Filled(NoteNode table, IReadOnlyList<string[]> grid, int width, int group, int top, int left)
        {
            int columns = table.Children.SelectMany(g => g.Children).Max(r => r.Children.Count), extra = left + width - columns;
            if (extra > 0)
            {
                table = ChangeRows(table, row => row.WithChildren([.. row.Children, .. Enumerable.Repeat(EmptyLike(row.Children[row.Children.Count - 1]), extra)]));
                table = ChangeColumns(table, all =>
                {
                    var last = all[all.Count - 1];
                    for (int i = 0; i < extra; i++) last.AddAfterSelf(new System.Xml.Linq.XElement(last));
                });
            }

            var rows = table.Children[group].Children.ToList();
            while (rows.Count < top + grid.Count) rows.Add(rows[rows.Count - 1].WithChildren([.. rows[rows.Count - 1].Children.Select(EmptyLike)]));
            for (int r = 0; r < grid.Count; r++)
            {
                var cells = rows[top + r].Children.ToList();
                while (cells.Count < left + grid[r].Length) cells.Add(EmptyLike(cells[cells.Count - 1]));
                for (int i = 0; i < grid[r].Length; i++) cells[left + i] = WithText(cells[left + i], grid[r][i]);
                rows[top + r] = rows[top + r].WithChildren(cells);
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
