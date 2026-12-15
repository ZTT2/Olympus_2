using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Lists;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// Fill down and fill series in a Data Entry table (QOL Q51): Ctrl+D and the fill handle of the focused cell, and Ctrl+D on a block.
public partial class InputPageViewModel
{
    /// <summary>
    /// Fills the cells of <paramref name="column"/> from row <paramref name="fromRow"/> + 1 to <paramref name="toRow"/> from the cells
    /// above them (<see cref="FillSeries.Continue"/>): one value copies, two or more numbers with a constant step continue.
    /// Never writes a calculated, fixed or missing cell, or on a read-only page; it is one undo step. Returns the cells written.
    /// </summary>
    public int FillColumn(PageTable table, PageColumn column, int fromRow, int toRow) =>
        Apply(PlanFill(table, column, fromRow, toRow));

    /// <summary>
    /// Ctrl+D on a block (rows <paramref name="firstRow"/> to <paramref name="lastRow"/>, from 1, of the given columns): each column
    /// gets the cell above the block copied down it (or continued as a series); with no row above, the block's first row is copied down.
    /// One undo step for the whole block.
    /// </summary>
    public int FillBlock(PageTable table, IEnumerable<PageColumn> columns, int firstRow, int lastRow)
    {
        var plan = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            var (from, to) = firstRow > 1 ? (firstRow - 1, lastRow) : (firstRow, lastRow);
            foreach (var (key, value) in PlanFill(table, column, from, to)) plan[key] = value;
        }

        return Apply(plan);
    }

    private Dictionary<string, string> PlanFill(PageTable table, PageColumn column, int fromRow, int toRow)
    {
        var plan = new Dictionary<string, string>(StringComparer.Ordinal);
        if (IsReadOnly || column.Kind == PageColumn.Calculated || toRow <= fromRow || fromRow < 1) return plan;
        var max = Math.Min(toRow, PageRowRule.MaxRows(table));
        string? Stored(int row) => _values.GetValueOrDefault(PageKeys.TableCell(Definition.Id, table.Id, column.Id, row));
        var values = FillSeries.Continue(Enumerable.Range(1, fromRow).Select(Stored).ToList(), max - fromRow);
        for (var i = 0; i < values.Count; i++)
        {
            var key = PageKeys.TableCell(Definition.Id, table.Id, column.Id, fromRow + 1 + i);
            // KnownKey leaves out calculated, fixed and missing cells.
            if (!KnownKey(key) || column.Kind == PageColumn.Choice && !column.Items!.Contains(values[i], StringComparer.Ordinal)) continue;
            if (column.Kind == PageColumn.Text && values[i].Length > 1000) continue;
            plan[key] = values[i];
        }

        return plan;
    }

    private int Apply(Dictionary<string, string> plan)
    {
        if (IsReadOnly || plan.Count == 0) return 0;
        _undo = new(_values, StringComparer.Ordinal);
        UndoRecorded?.Invoke(UndoLocal);
        var updated = new Dictionary<string, string?>(_values, StringComparer.Ordinal);
        foreach (var (key, value) in plan) updated[key] = value;
        _values = updated;
        foreach (var key in plan.Keys) StoreRowDefaults(key);
        Refresh();
        foreach (var key in plan.Keys)
            if (_cells.TryGetValue(key, out var cell)) { cell.Draft = null; cell.Ambiguous = false; }
        Toast = plan.Count == 1 ? "Filled 1 cell" : $"Filled {plan.Count} cells";
        Changed?.Invoke();
        return plan.Count;
    }
}
