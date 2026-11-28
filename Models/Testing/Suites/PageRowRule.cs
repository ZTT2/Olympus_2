using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The open-table display rule of E§5.4. Positions are one-based.</summary>
public static class PageRowRule
{
    /// <summary>The most rows a table can hold: the label count of a fixed table, else <c>maxRows</c> (50 when the definition leaves it out).</summary>
    public static int MaxRows(PageTable table) =>
        table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels?.Count ?? 0 : table.Rows.MaxRows ?? 50;

    public static int DisplayedRows(int start, int maxRows, int highestStoredPosition) =>
        Math.Min(maxRows, Math.Max(start, highestStoredPosition + 1));

    public static int HighestStoredPosition(IReadOnlyDictionary<string, string?> inputs, string page, PageTable table) =>
        inputs.Where(p => !string.IsNullOrEmpty(p.Value) && PageKeys.TryParse(p.Key, out var k) &&
            k.Page == page && k.Table == table.Id && table.Columns.Any(c => c.Id == k.Column && c.Kind != PageColumn.Calculated))
            .Select(p => { PageKeys.TryParse(p.Key, out var k); return k.Row ?? 0; }).DefaultIfEmpty(0).Max();

    public static int? NewRowPosition(int maxRows, int highestStoredPosition) =>
        highestStoredPosition < maxRows ? highestStoredPosition + 1 : null;
}
