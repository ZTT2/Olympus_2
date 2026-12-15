using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>
/// A block of cells picked with a click, Shift+click or a drag (QOL Q4, Q51): the rectangle between two cells, the cells that count and
/// their figures. One class for every list and table that has block selection (Data Entry tables, the Performance and QC lists), so the
/// rectangle, the rows copied and the statistics are the same everywhere. Rows and columns count from 0 in the order shown.
/// </summary>
public readonly record struct CellBlock(int Row1, int Column1, int Row2, int Column2)
{
    /// <summary>The block between two cells (either way round); a single cell when both are the same.</summary>
    public static CellBlock Between((int Row, int Column) a, (int Row, int Column) b) =>
        new(Math.Min(a.Row, b.Row), Math.Min(a.Column, b.Column), Math.Max(a.Row, b.Row), Math.Max(a.Column, b.Column));

    public int RowCount => Row2 - Row1 + 1;
    public int ColumnCount => Column2 - Column1 + 1;
    public int CellCount => RowCount * ColumnCount;

    /// <summary>More than one cell: a single cell is a click, not a block.</summary>
    public bool IsBlock => CellCount > 1;

    public bool Contains(int row, int column) => row >= Row1 && row <= Row2 && column >= Column1 && column <= Column2;

    public IEnumerable<(int Row, int Column)> Cells()
    {
        var block = this;
        return Enumerable.Range(Row1, RowCount).SelectMany(r => Enumerable.Range(block.Column1, block.ColumnCount).Select(c => (r, c)));
    }

    /// <summary>The cell texts, a list per row (null text as empty): what Copy puts on the clipboard.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows(Func<int, int, string?> cell)
    {
        var block = this;
        return Enumerable.Range(Row1, RowCount).Select(r => (IReadOnlyList<string>)Enumerable.Range(block.Column1, block.ColumnCount).Select(c => cell(r, c) ?? string.Empty).ToList()).ToList();
    }

    /// <summary>
    /// The figures of the numbers among the block's cells (text that is not a number is ignored, a calculated cell counts like any
    /// other); null for fewer than two numbers.
    /// </summary>
    public ListStatistics? Statistics(Func<int, int, string?> cell) => ListStatistics.Of(Cells().Select(p => cell(p.Row, p.Column)));
}
