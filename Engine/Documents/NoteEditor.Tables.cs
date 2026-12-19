using System.Xml.Linq;
using KillerNotes.Services;

namespace KillerNotes.Documents
{
    // Tables. New cells look like the one beside them, so a styled table stays styled.
    internal sealed partial class NoteEditor
    {
        /// <summary>Puts an empty table under the line the caret is on, outside any list or table that
        /// line is in, with the caret in its first cell.</summary>
        /// <param name="look">How the table looks, when that is not a plain grid.</param>
        /// <param name="shade">The color of its header.</param>
        internal bool InsertTable(int rows, int columns, string gridColor = "#FF808080", TableAppearance? look = null, string? shade = null)
        {
            if (rows < 1 || columns < 1) return false;
            var cell = NoteNode.Create(NodeKind.TableCell, NoteNode.Paragraph())
                .With("BorderThickness", "0,0,1,1").With("BorderBrush", gridColor).With("Padding", "6,3,6,3");
            var row = NoteNode.Create(NodeKind.TableRow, [.. Enumerable.Repeat(cell, columns)]);
            var table = NoteNode.Create(NodeKind.Table, NoteNode.Create(NodeKind.TableRowGroup, [.. Enumerable.Repeat(row, rows)]))
                .With("CellSpacing", "0").With("Margin", "0,6,0,6").With("BorderThickness", "1,1,0,0").With("BorderBrush", gridColor);
            if (look != null) table = NoteTableStyle.Apply(table, look, gridColor, shade);
            int at = Blocks[Caret.Block].Path[0] + 1;
            var blocks = _note.Children.ToList();
            blocks.Insert(at, table);
            return CommitTable(_note.WithChildren(blocks), [at], 1);
        }

        internal bool InsertRow(bool below)
        {
            if (Cell() is not { } c) return false;
            int[] at = [.. c.Path.Take(c.Depth)];
            if (below) at[c.Depth - 2]++;
            return CommitTable(EditTable(c, table =>
            {
                var row = NoteTree.At(table, InTable(c), 2);
                var fresh = row.WithChildren([.. row.Children.Select(cell => EmptyLike(cell))]);
                return NoteTree.Replace(table, InTable(c), 2, below ? [row, fresh] : [fresh, row]);
            }), at, c.Depth);
        }

        internal bool InsertColumn(bool after)
        {
            if (Cell() is not { } c) return false;
            int at = c.Path[c.Depth - 1] + (after ? 1 : 0);
            var note = EditTable(c, table => ChangeColumns(ChangeRows(table, row =>
            {
                var cells = row.Children.ToList();
                int index = Math.Min(at, cells.Count);
                cells.Insert(index, EmptyLike(cells[Math.Min(index, cells.Count - 1)]));
                return row.WithChildren(cells);
            }), columns =>
            {
                // A column dragged to a width has its neighbor match it. Star and automatic ones share out the rest.
                int index = Math.Min(at, columns.Count);
                string? width = (string?)columns[Math.Min(index, columns.Count - 1)].Attribute("Width");
                var fresh = new XElement(columns[0].Name);
                if (width != null && !width.EndsWith("*", StringComparison.Ordinal)) fresh.SetAttributeValue("Width", width);
                if (index < columns.Count) columns[index].AddBeforeSelf(fresh); else columns[columns.Count - 1].AddAfterSelf(fresh);
            }));
            int[] cell = [.. c.Path.Take(c.Depth)];
            cell[c.Depth - 1] = at;
            return CommitTable(note, cell, c.Depth);
        }

        /// <summary>Deletes the row the caret is in, and the table with its last row.</summary>
        internal bool DeleteRow()
        {
            if (Cell() is not { } c) return false;
            var table = NoteTree.At(_note, c.Path, c.Depth - 3);
            if (table.Children.Sum(g => g.Children.Count) <= 1) return DeleteTable();
            int[] at = [.. c.Path.Take(c.Depth)];
            var group = NoteTree.At(_note, c.Path, c.Depth - 2);
            if (at[c.Depth - 2] == group.Children.Count - 1 && at[c.Depth - 2] > 0) at[c.Depth - 2]--;
            return CommitTable(EditTable(c, t => NoteTree.Replace(t, InTable(c), 2)), at, c.Depth);
        }

        /// <summary>Deletes the column the caret is in, and the table with its last column.</summary>
        internal bool DeleteColumn()
        {
            if (Cell() is not { } c) return false;
            var table = NoteTree.At(_note, c.Path, c.Depth - 3);
            if (table.Children.SelectMany(g => g.Children).Max(r => r.Children.Count) <= 1) return DeleteTable();
            int at = c.Path[c.Depth - 1];
            var note = EditTable(c, t => ChangeColumns(ChangeRows(t, row => at < row.Children.Count && row.Children.Count > 1
                ? row.WithChildren([.. row.Children.Where((_, i) => i != at)]) : row),
                columns => { if (at < columns.Count && columns.Count > 1) columns[at].Remove(); }));
            int[] cell = [.. c.Path.Take(c.Depth)];
            int left = NoteTree.At(_note, c.Path, c.Depth - 1).Children.Count - 1;
            cell[c.Depth - 1] = Math.Max(0, Math.Min(at, left - 1));
            return CommitTable(note, cell, c.Depth);
        }

        internal bool DeleteTable()
        {
            if (Cell() is not { } c) return false;
            return CommitTable(ReplaceAt(c.Path, c.Depth - 3), [.. c.Path.Take(c.Depth - 3)], c.Depth - 3);
        }

        // ---- Its look ----

        /// <summary>The innermost table around the caret, or null.</summary>
        internal NoteNode? CaretTable => Cell() is { } c ? NoteTree.At(_note, c.Path, c.Depth - 3) : null;

        /// <summary>The column the caret is in. Only right inside a table.</summary>
        internal int CaretColumn => Cell() is { } c ? c.Path[c.Depth - 1] : 0;

        /// <summary>What the note would be with another table in the place of the one around the caret. It has to have
        /// the same cells.</summary>
        internal NoteNode WithCaretTable(NoteNode table) => Cell() is { } c ? ReplaceAt(c.Path, c.Depth - 3, table) : _note;

        /// <summary>Puts a table with the same cells in the place of the one around the caret.</summary>
        internal bool SetCaretTable(NoteNode table) =>
            CaretTable is { } old && !NoteTableStyle.Same(old, table) && Commit(WithCaretTable(table), Caret);

        // A table with a header keeps one through a change of its rows and columns.
        private NoteNode EditTable((int[] Path, int Depth) c, Func<NoteNode, NoteNode> edit) =>
            ReplaceAt(c.Path, c.Depth - 3, NoteTableStyle.Edited(NoteTree.At(_note, c.Path, c.Depth - 3), edit));

        private static int[] InTable((int[] Path, int Depth) c) => [.. c.Path.Skip(c.Depth - 3)];

        // The innermost cell around the caret: the path of its line, and how deep in it the cell is.
        private (int[] Path, int Depth)? Cell()
        {
            var path = Blocks[Caret.Block].Path;
            int depth = NoteTree.DepthOf(_note, path, NodeKind.TableCell);
            return depth < 3 ? null : (path, depth);
        }

        private static NoteNode EmptyLike(NoteNode cell)
        {
            // The new line keeps the formatting of the old one, so typing in a bold header stays bold.
            var line = cell.Children.FirstOrDefault(b => b.Kind == NodeKind.Paragraph) ?? NoteNode.Paragraph();
            var run = NoteInlines.Runs(line).FirstOrDefault();
            return cell.With("ColumnSpan", null).With("RowSpan", null)
                .WithChildren([line.WithChildren(run == null ? [] : [run.WithText("")])]);
        }

        private static NoteNode ChangeRows(NoteNode table, Func<NoteNode, NoteNode> change) =>
            table.WithChildren([.. table.Children.Select(group => group.WithChildren([.. group.Children.Select(change)]))]);

        private static NoteNode ChangeColumns(NoteNode table, Action<List<XElement>> change)
        {
            if (table.Property("Columns") is not { } raw) return table;
            var copy = new XElement(raw.Element);
            var columns = copy.Elements().ToList();
            if (columns.Count == 0) return table;
            change(columns);
            return table.WithProperty(raw, new RawXaml(copy, raw.Pictures));
        }

        private bool CommitTable(NoteNode note, int[] caretAt, int depth)
        {
            note = WithLineAtEnd(note);
            return Commit(note, new(NoteTree.FirstBlock(NoteTree.BlocksOf(note), caretAt, depth), 0));
        }

        /// <summary>A note that ends in a table has nowhere to type below it, so it gets a line there.</summary>
        internal static NoteNode WithLineAtEnd(NoteNode note) =>
            note.Children.LastOrDefault()?.Kind == NodeKind.Table ? note.WithChildren([.. note.Children, NoteNode.Paragraph()]) : note;
    }
}
