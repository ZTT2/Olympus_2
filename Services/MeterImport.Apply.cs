using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services;

public static partial class MeterImport
{
    public static TableImportPlan ApplyToTable(TableImportResult result, PageTable table, TableCells current)
    {
        var notes = new List<string>(); var dropped = 0;
        var planned = new Dictionary<(int Row, string Column), PlannedChange>();
        var byLabel = !current.IsOpen && (result.Mapping.MatchRowsByLabel || result.Mapping.Columns.Any(c => c.ColumnId == RowLabelColumn));
        var maximum = current.IsOpen ? table.Rows.MaxRows ?? 50 : table.Rows.Labels?.Count ?? current.RowCount;
        for (var i = 0; i < result.Rows.Count; i++)
        {
            var source = result.Rows[i];
            var row = current.IsOpen ? current.HighestStoredRow + i + 1 : i + 1;
            if (byLabel)
            {
                row = table.Rows.Labels?.FindIndex(label => PageClipboard.Normalize(label) == PageClipboard.Normalize(source.Label ?? "")) + 1 ?? 0;
                if (row == 0) { dropped++; notes.Add($"Line {source.FileLine}: row label '{source.Label}' was not found"); continue; }
            }
            if (row > maximum) { dropped++; continue; }
            foreach (var (columnId, cell) in source.Cells)
            {
                var column = table.Columns.FirstOrDefault(c => c.Id == columnId && c.Kind != PageColumn.Calculated);
                if (column is null) continue;
                // A converted reading carries its exact text (MeasurementUnits); otherwise the number's round-trip text.
                var value = cell.Text ?? cell.Number?.ToString("R", CultureInfo.InvariantCulture);
                if (string.IsNullOrEmpty(value)) continue;
                var stored = current.Stored(row, columnId);
                var defaultValue = current.Default(row, columnId);
                var old = string.IsNullOrEmpty(stored) ? defaultValue : stored;
                if (SameCellValue(column, old, value)) { planned.Remove((row, columnId)); continue; }
                var isDefault = string.IsNullOrEmpty(stored) && !string.IsNullOrEmpty(defaultValue) && !current.RowUsed(row);
                planned[(row, columnId)] = new(row, table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels![row - 1] : row.ToString(CultureInfo.CurrentCulture),
                    columnId, old, value, isDefault, string.IsNullOrEmpty(old) || isDefault) { Ambiguous = cell.Ambiguous };
            }
        }
        if (dropped > 0) notes.Add($"{dropped} rows were dropped");
        var changes = planned.Values.ToList();
        return new(changes, changes.Count(c => !c.IsListed), changes.Count(c => c.IsListed && c.Ticked), dropped, notes);
    }
    private static bool SameCellValue(PageColumn column, string? old, string value) => column.Kind == PageColumn.Reading
        ? ReadingKeys.ParseNumber(old) is { } number && ReadingKeys.ParseNumber(value) == number
        : string.Equals(old, value, StringComparison.Ordinal);

    public static TableImportApplication Apply(TableImportPlan plan, IReadOnlySet<int> tickedLines)
    {
        var writes = new List<CellWrite>(); var left = 0;
        for (var i = 0; i < plan.Changes.Count; i++)
        {
            var change = plan.Changes[i];
            if (change.IsListed && !tickedLines.Contains(i)) { left++; continue; }
            writes.Add(new(change.Row, change.ColumnId, change.New) { Ambiguous = change.Ambiguous });
        }
        return new(writes, left);
    }
}
