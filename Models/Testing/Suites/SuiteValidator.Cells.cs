using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

public static partial class SuiteValidator
{
    /// <summary>
    /// Schema 6 checks of one page table (S422): the rows a column has cells in (<see cref="PageColumn.InRows"/>), the cells' own settings
    /// (<see cref="PageTableCell"/>) and a calculated column that reads a column its row has no cell in.
    /// </summary>
    private static void AddCellChecks(Action<string, string> problem, string name, PageTable table, bool fixedRows, int count)
    {
        foreach (var column in table.Columns.Where(c => c.InRows is not null))
        {
            var rows = column.InRows!;
            if (!fixedRows) problem("S422", name + ", column '" + column.Id + "': only a table with fixed rows can leave rows without a cell.");
            else if (rows.Count == 0 || rows.Any(r => r < 1 || r > count) || rows.Distinct().Count() != rows.Count)
                problem("S422", name + ", column '" + column.Id + "': inRows must list row positions from 1 to " + count + ", each once.");
        }
        if (table.Cells is { Count: > 0 } cells)
        {
            if (!fixedRows) problem("S422", name + ": only a table with fixed rows can have cell settings.");
            var seen = new HashSet<(string, int)>();
            foreach (var cell in cells)
            {
                var cname = name + ", cell '" + cell.Id + "'";
                var column = table.Columns.FirstOrDefault(c => SameId(c.Id, cell.Column));
                if (column is null) { problem("S422", cname + ": names missing column '" + cell.Column + "'."); continue; }
                if (cell.Row < 1 || cell.Row > count || !PageGrid.HasCell(table, column, cell.Row)) { problem("S422", cname + ": row " + cell.Row + " has no cell in column '" + column.Id + "'."); continue; }
                if (!seen.Add((column.Id.ToLowerInvariant(), cell.Row))) problem("S422", cname + ": the cell already has settings.");
                var numeric = column.Kind is PageColumn.Reading or PageColumn.Calculated;
                if (cell.Source is not (null or PageTableCell.Entry or PageTableCell.Fixed)) problem("S422", cname + ": source must be entry or fixed.");
                if (cell.IsFixed && column.Kind == PageColumn.Calculated) problem("S422", cname + ": a calculated cell cannot have a fixed value.");
                if (cell.IsFixed && cell.Value is null) problem("S422", cname + ": a fixed cell needs a value.");
                if (cell.Value is { } value)
                {
                    if (column.Kind == PageColumn.Calculated) problem("S422", cname + ": a calculated cell cannot have a value.");
                    else if (numeric && value.GetValueKind() != JsonValueKind.Number) problem("S422", cname + ": the value must be a number.");
                    else if (!numeric && value.GetValueKind() != JsonValueKind.String) problem("S422", cname + ": the value must be text.");
                    else if (column.Kind == PageColumn.Choice && !(column.Items?.Any(i => i.Norm() == value.ToString().Norm()) ?? false)) problem("S422", cname + ": the value is not a choice item.");
                    else if (column.Kind == PageColumn.Text && value.ToString().Length > 1000) problem("S422", cname + ": text exceeds 1,000 characters.");
                }
                if (!numeric && (cell.Unit is not null || cell.Decimals is not null || cell.Tolerance is not null)) problem("S422", cname + ": unit, decimals and tolerance need a reading or calculated column.");
                if (cell.Decimals is < 0 or > 6) problem("S422", cname + ": decimals must be 0 to 6.");
                if (cell.Tolerance is { } tolerance)
                {
                    var ofOk = tolerance.Of is null || table.Columns.Any(c => SameId(c.Id, tolerance.Of) && c.Kind is PageColumn.Reading or PageColumn.Calculated && PageGrid.HasCell(table, c, cell.Row));
                    if (tolerance.Within is null && tolerance.Min is null && tolerance.Max is null || tolerance.Within is <= 0 || tolerance.Within is not null && tolerance.Of is null
                        || !ofOk || tolerance.Min is { } min && tolerance.Max is { } max && min > max)
                        problem("S422", cname + ": the tolerance needs a positive ± value with a number column of the same row, or a minimum and maximum in order.");
                }
            }
        }
        if (!fixedRows || table.Columns.All(c => c.InRows is null)) return;
        // A calculated column reads the same row's cells: each column it names must have a cell in every row the calculated column has one in.
        foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Calculated && !string.IsNullOrWhiteSpace(c.Formula)))
        {
            if (FormulaParser.Parse(column.Formula, false, true).Root is not { } root) continue;
            foreach (var read in FormulaWalker.InputIds(root).Distinct(StringComparer.Ordinal))
                if (table.Columns.FirstOrDefault(c => c.Id == read) is { } source)
                    foreach (var row in Enumerable.Range(1, count).Where(r => PageGrid.HasCell(table, column, r) && !PageGrid.HasCell(table, source, r)))
                        problem("S422", name + ", column '" + column.Id + "': reads '" + source.Id + "', which has no cell in row " + row + ".");
        }
    }
}
