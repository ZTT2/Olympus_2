using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Lists;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// Fill down and fill series in a Data Entry table (QOL Q51): Ctrl+D and the fill handle of the focused cell.
public partial class InputPageViewModel
{
    /// <summary>
    /// Fills the cells of <paramref name="column"/> from row <paramref name="fromRow"/> + 1 to <paramref name="toRow"/> from the cells
    /// above them (<see cref="FillSeries.Continue"/>): one value copies, two or more numbers with a constant step continue.
    /// Never writes a calculated, fixed or missing cell, or on a read-only page; it is one undo step. Returns the cells written.
    /// </summary>
    public int FillColumn(PageTable table, PageColumn column, int fromRow, int toRow)
    {
        if (IsReadOnly || column.Kind == PageColumn.Calculated || toRow <= fromRow || fromRow < 1) return 0;
        var max = Math.Min(toRow, PageRowRule.MaxRows(table));
        string? Stored(int row) => _values.GetValueOrDefault(PageKeys.TableCell(Definition.Id, table.Id, column.Id, row));
        var source = Enumerable.Range(1, fromRow).Select(Stored).ToList();
        var values = FillSeries.Continue(source, max - fromRow);
        if (values.Count == 0) return 0;

        var updated = new Dictionary<string, string?>(_values, StringComparer.Ordinal);
        var written = new List<string>();
        for (var i = 0; i < values.Count; i++)
        {
            var row = fromRow + 1 + i;
            var key = PageKeys.TableCell(Definition.Id, table.Id, column.Id, row);
            // KnownKey leaves out calculated, fixed and missing cells.
            if (!KnownKey(key) || column.Kind == PageColumn.Choice && !column.Items!.Contains(values[i], StringComparer.Ordinal)) continue;
            if (column.Kind == PageColumn.Text && values[i].Length > 1000) continue;
            updated[key] = values[i];
            written.Add(key);
        }

        if (written.Count == 0) return 0;
        _undo = new(_values, StringComparer.Ordinal);
        UndoRecorded?.Invoke(UndoLocal);
        _values = updated;
        foreach (var key in written) StoreRowDefaults(key);
        Refresh();
        foreach (var key in written)
            if (_cells.TryGetValue(key, out var cell)) { cell.Draft = null; cell.Ambiguous = false; }
        Toast = written.Count == 1 ? "Filled 1 cell" : $"Filled {written.Count} cells";
        Changed?.Invoke();
        return written.Count;
    }
}
