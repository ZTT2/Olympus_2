using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Testing.Suites;

public static class PageDemoData
{
    public static Dictionary<string, string?> Fill(SuitePage page)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var table in page.Tables)
        {
            var count = table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels?.Count ?? 0 : table.Rows.Start ?? 3;
            for (var row = 1; row <= count; row++)
                foreach (var column in table.Columns)
                {
                    if (column.Kind == PageColumn.Calculated || !PageGrid.HasCell(table, column, row) || PageGrid.IsFixed(table, column.Id, row)) continue;
                    var demo = At(column.Demo, row);
                    // An explicit demo series falls back to the generated series after its last row.
                    var value = demo ?? (column.Demo is null || column.Kind != PageColumn.Reading
                        ? PageGrid.ValueText(table, column, row) ?? (table.Rows.Mode == PageRows.Fixed ? null : At(column.Defaults, row)) : null);
                    value ??= column.Kind switch
                    {
                        PageColumn.Choice => column.Items is { Count: > 0 } items ? items[(row - 1) % items.Count] : null,
                        PageColumn.Text => "Sample " + row.ToString(CultureInfo.InvariantCulture),
                        _ => Math.Round(10 * (1 + 0.05 * row), 1).ToString(CultureInfo.InvariantCulture)
                    };
                    if (!string.IsNullOrEmpty(value)) values[PageKeys.TableCell(page.Id, table.Id, column.Id, row)] = value;
                }
        }
        foreach (var cell in page.Cells)
            if (cell.Kind != PageColumn.Calculated)
                values[PageKeys.Cell(page.Id, cell.Id)] = (cell.Demo ?? 10).ToString(CultureInfo.InvariantCulture);
        return values;
    }

    internal static string? At(List<JsonNode?>? values, int row) =>
        values is not null && row <= values.Count ? values[row - 1]?.ToString() : null;
}
