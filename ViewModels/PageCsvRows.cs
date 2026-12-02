using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Builds the string rows of the input page CSV export "as shown" (E§5.7). Plain strings only: no quoting and
/// no apostrophe here, <see cref="CsvWriter.Field"/> does both. The first row is the header row.
/// </summary>
public static class PageCsvRows
{
    /// <summary>Header row, then the rows the table displays (<see cref="PageTableViewModel.Rows"/>, E§5.4).</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Table(PageTableViewModel table)
    {
        var fixedRows = table.Definition.Rows.Mode == PageRows.Fixed;
        var rows = new List<IReadOnlyList<string>>();
        var header = new List<string>();
        if (fixedRows) header.Add(table.RowLabel);
        header.AddRange(table.Columns.Select(c => Heading(c.Label ?? c.Id, c.Unit)));
        rows.Add(header);
        foreach (var row in table.Rows)
        {
            var line = new List<string>();
            if (fixedRows) line.Add(row.Label);
            for (var i = 0; i < row.Cells.Count; i++) line.Add(Shown(row.Cells[i], table.Columns[i].Decimals));
            rows.Add(line);
        }
        return rows;
    }

    /// <summary>Header row (Cell, Value), then one row per page cell.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> PageCells(InputPageViewModel page)
    {
        var rows = new List<IReadOnlyList<string>> { new[] { "Cell", "Value" } };
        for (var i = 0; i < page.Cells.Count; i++)
            rows.Add(new[] { Heading(page.Cells[i].Label, page.Definition.Cells[i].Unit), Shown(page.Cells[i], page.Definition.Cells[i].Decimals) });
        return rows;
    }

    private static string Heading(string label, string? unit) => string.IsNullOrWhiteSpace(unit) ? label : label + " (" + unit + ")";

    // A calculated cell reuses the display text of PageCellViewModel (number, Yes / No or error code); only the
    // decimal separator is changed, because that text is written with the current culture.
    private static string Shown(PageCellViewModel cell, int? decimals)
    {
        var text = cell.Text ?? string.Empty;
        if (!cell.IsCalculated || text.Length == 0) return text;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var number)) return text;
        var places = Math.Clamp(decimals ?? 2, 0, 6);
        return number.ToString("F" + places.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }
}
