using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KillerNotes.Services
{
    /// <summary>
    /// The merged cells of one table while its HTML is read, for NoteHtml and HtmlConvert. A page may say a cell is
    /// wider or taller than its table (colspan=100 for "all of it"), where a browser stops at the table's edge. A note
    /// would grow the columns instead, so the spans are settled once the whole table is known.
    /// </summary>
    internal sealed class HtmlSpans<TCell>
    {
        private const int MostColumns = 1000, MostRows = 65534;   // what a browser takes at most

        private sealed class Placed(TCell cell, int row, int column, int across, int down)
        {
            internal readonly TCell Cell = cell;
            internal readonly int Row = row, Column = column, Across = across;
            internal int Down = down;
        }

        private readonly List<Placed> _spanning = [];
        private readonly Dictionary<int, int> _reach = [];   // by column, the first row a cell above doesn't reach
        private readonly List<int> _filled = [0];            // how many of the rows before each one have cells
        private int _section, _column, _columns;
        private bool _hasCells;

        private int Row => _filled.Count - 1;

        /// <summary>A row starts.</summary>
        internal void NextRow()
        {
            _filled.Add(_filled[^1] + (_hasCells ? 1 : 0));
            _hasCells = false;
            _column = 0;
        }

        /// <summary>A cell of the row that started last, with its colspan and rowspan as the page has them.</summary>
        internal void Add(TCell cell, string? colspan, string? rowspan)
        {
            _hasCells = true;
            while (_reach.TryGetValue(_column, out int end) && end > Row) _column++;
            int across = Math.Max(1, Math.Min(MostColumns, Number(colspan)));
            int down = Number(rowspan) is > 0 and < MostRows and var rows ? rows : MostRows;   // 0 is all that are left
            if (across > 1 || down > 1) _spanning.Add(new Placed(cell, Row, _column, across, down));
            _columns = Math.Max(_columns, _column + 1);
            if (down > 1)
                for (int c = _column; c < _column + across; c++)
                    _reach[c] = Math.Max(Row + down, _reach.TryGetValue(c, out int held) ? held : 0);
            _column += across;
        }

        /// <summary>A head, a body or a foot starts or the table ends: no cell reaches out of its own. A row without
        /// cells is not in the note, so it isn't counted.</summary>
        internal void EndSection()
        {
            NextRow();
            foreach (var cell in _spanning.Skip(_section))
                cell.Down = _filled[Math.Min(Row, cell.Row + cell.Down)] - _filled[cell.Row];
            _section = _spanning.Count;
            _reach.Clear();
        }

        /// <summary>The table has been read: gives every merged cell the columns and rows it covers.</summary>
        internal void Settle(Action<TCell, int, int> span)
        {
            EndSection();
            foreach (var cell in _spanning) span(cell.Cell, Math.Min(cell.Across, _columns - cell.Column), cell.Down);
        }

        // As a browser reads it: the digits it starts with, and 1 without any.
        private static int Number(string? value)
        {
            string digits = new((value ?? "").TrimStart().TakeWhile(c => c is >= '0' and <= '9').ToArray());
            return digits.Length == 0 ? 1 : int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : int.MaxValue;
        }
    }
}
