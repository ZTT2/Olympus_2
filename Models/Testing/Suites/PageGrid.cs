using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One cell of a page table row as the designer and the displays see it: its column and its own settings, if any.</summary>
public sealed record GridCell(PageTable Table, PageColumn Column, int Row, PageTableCell? Settings)
{
    /// <summary>The cell's name: its own label, else the column's label, else the column id.</summary>
    public string Label => Settings?.Label ?? Column.Label ?? Column.Id;

    /// <summary>The unit: the cell's own, else the column's.</summary>
    public string? Unit => Settings?.Unit ?? Column.Unit;

    /// <summary>The decimals: the cell's own, else the column's.</summary>
    public int? Decimals => Settings?.Decimals ?? Column.Decimals;

    /// <summary>True for a fixed value (set in the suite, never entered).</summary>
    public bool IsFixed => Settings?.IsFixed == true;

    /// <summary>The cell id, or null when the cell has no own settings (it is then addressed as table, column and row).</summary>
    public string? Id => Settings?.Id;

    /// <summary>The fixed value or the value an entry cell starts with, as text; null when none.</summary>
    public string? ValueText => PageGrid.ValueText(Table, Column, Row);

    /// <summary>The formula reference of the cell: <c>{data.page.table.column.n}</c>.</summary>
    public string Reference(string pageId) => "{data." + pageId + "." + Table.Id + "." + Column.Id + "." + Row.ToString(CultureInfo.InvariantCulture) + "}";
}

/// <summary>One row of a page table with the cells it has (a jagged row: a column without a cell in this row is left out).</summary>
public sealed record GridRow(PageTable Table, int Row, string Label, IReadOnlyList<GridCell> Cells);

/// <summary>
/// The jagged-row view of a page table (schema 6, architecture.md D308) and the edits the test designer makes through it. A table keeps
/// its shared column shape (kind, formula, unit, items), so row statistics, paste and meter import work as before; a column may have
/// cells in some fixed rows only (<see cref="PageColumn.InRows"/>), and a cell may have its own settings (<see cref="PageTableCell"/>).
/// Pure: no Avalonia, SQLite or GlobalConfig.
/// </summary>
public static class PageGrid
{
    private static readonly Regex IdPattern = new(@"^[A-Za-z][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant);

    /// <summary>True when the table has a cell in column <paramref name="column"/>, row <paramref name="row"/> (an open table always has).</summary>
    public static bool HasCell(PageTable table, PageColumn column, int row) =>
        table.Rows.Mode != PageRows.Fixed || column.InRows is null || column.InRows.Contains(row);

    /// <summary>True when the table has a cell in the column with this id in the row; false for an unknown column.</summary>
    public static bool HasCell(PageTable table, string column, int row) =>
        table.Columns.FirstOrDefault(c => c.Id == column) is { } c && HasCell(table, c, row);

    /// <summary>The own settings of the cell, or null.</summary>
    public static PageTableCell? Settings(PageTable table, string column, int row) =>
        table.Cells?.FirstOrDefault(c => c.Row == row && string.Equals(c.Column, column, StringComparison.Ordinal));

    /// <summary>True when the cell has a fixed value.</summary>
    public static bool IsFixed(PageTable table, string column, int row) => Settings(table, column, row)?.IsFixed == true;

    /// <summary>
    /// The value of a cell of a fixed-row table: its own value, else the column's default for the row; null for an open table, a
    /// missing cell or no value.
    /// </summary>
    public static JsonNode? Value(PageTable table, PageColumn column, int row)
    {
        if (table.Rows.Mode != PageRows.Fixed || !HasCell(table, column, row)) return null;
        if (Settings(table, column.Id, row)?.Value is { } own) return own;
        return column.Defaults is { } defaults && row >= 1 && row <= defaults.Count ? defaults[row - 1] : null;
    }

    /// <summary>The value of <see cref="Value"/> as text (a number in invariant form).</summary>
    public static string? ValueText(PageTable table, PageColumn column, int row) => Value(table, column, row)?.ToString();

    /// <summary>The value text of the cell in the column with this id; null for an unknown column.</summary>
    public static string? ValueText(PageTable table, string column, int row) =>
        table.Columns.FirstOrDefault(c => c.Id == column) is { } c ? ValueText(table, c, row) : null;

    /// <summary>The row label: the fixed label, else the position.</summary>
    public static string RowLabel(PageTable table, int row) =>
        table.Rows.Mode == PageRows.Fixed && table.Rows.Labels is { } labels && row <= labels.Count ? labels[row - 1] : row.ToString(CultureInfo.InvariantCulture);

    /// <summary>The rows the designer draws: every fixed row, or the starting rows of an open table, each with the cells it has.</summary>
    public static IReadOnlyList<GridRow> Rows(PageTable table)
    {
        var count = table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels?.Count ?? 0 : table.Rows.Start ?? 3;
        var rows = new List<GridRow>(count);
        for (var row = 1; row <= count; row++)
            rows.Add(new GridRow(table, row, RowLabel(table, row),
                table.Columns.Where(c => HasCell(table, c, row)).Select(c => new GridCell(table, c, row, Settings(table, c.Id, row))).ToList()));
        return rows;
    }

    /// <summary>
    /// The tolerance flag of a reading: true when <paramref name="value"/> is outside the cell's tolerance, false when inside, null when
    /// the cell has none or its reference is missing. <paramref name="valueOf"/> gives the value of another column in the same row.
    /// </summary>
    public static bool? OutOfTolerance(PageTolerance? tolerance, double value, Func<string, double?> valueOf)
    {
        if (tolerance is null) return null;
        bool? result = null;
        if (tolerance.Min is { } min) result = value < min;
        if (tolerance.Max is { } max) result = (result ?? false) | value > max;
        if (tolerance.Within is { } within && tolerance.Of is { } of && valueOf(of) is { } reference)
        {
            var allowed = tolerance.Percent ? Math.Abs(reference) * within / 100.0 : within;
            result = (result ?? false) | Math.Abs(value - reference) > allowed + 1e-9;
        }
        return result;
    }

    /// <summary>"± 5 % of Set kVp", "≥ 2.9", "2.9 to 3.5"; empty when none.</summary>
    public static string ToleranceText(PageTable table, PageTolerance? tolerance)
    {
        if (tolerance is null) return string.Empty;
        var parts = new List<string>();
        if (tolerance.Within is { } within)
        {
            var of = tolerance.Of is { } id ? table.Columns.FirstOrDefault(c => c.Id == id)?.Label ?? id : "?";
            parts.Add("± " + Number(within) + (tolerance.Percent ? " %" : string.Empty) + " of " + of);
        }
        if (tolerance.Min is { } min && tolerance.Max is { } max) parts.Add(Number(min) + " to " + Number(max));
        else if (tolerance.Min is { } lo) parts.Add("≥ " + Number(lo));
        else if (tolerance.Max is { } hi) parts.Add("≤ " + Number(hi));
        return string.Join(", ", parts);
    }

    private static string Number(double value) => value.ToString("0.######", CultureInfo.CurrentCulture);

    // ------------------------------------------------------------------ ids

    /// <summary>Every id in use on a page: its tables, page cells and table cells (cell ids are unique per page).</summary>
    public static IEnumerable<string> IdsOf(SuitePage page) =>
        page.Tables.Select(t => t.Id).Concat(page.Cells.Select(c => c.Id)).Concat(page.Tables.SelectMany(t => t.Cells ?? new()).Select(c => c.Id));

    /// <summary>True for a well-formed page item id (a letter, then letters, digits or underscores).</summary>
    public static bool IsValidId(string? id) => !string.IsNullOrEmpty(id) && IdPattern.IsMatch(id);

    /// <summary>A page-unique id made from <paramref name="wanted"/> (cleaned to the id form), with a number added when taken.</summary>
    public static string UniqueId(SuitePage page, string wanted, string? except = null)
    {
        var clean = Regex.Replace(wanted ?? string.Empty, "[^A-Za-z0-9_]+", "_").Trim('_');
        if (clean.Length == 0 || !char.IsAsciiLetter(clean[0])) clean = "c_" + clean;
        clean = clean.TrimEnd('_');
        var taken = new HashSet<string>(IdsOf(page).Where(id => !string.Equals(id, except, StringComparison.Ordinal)), StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(clean)) return clean;
        for (var n = 2; ; n++)
            if (!taken.Contains(clean + "_" + n.ToString(CultureInfo.InvariantCulture))) return clean + "_" + n.ToString(CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ edits

    /// <summary>The cell's own settings, made (with a page-unique id from the column and row) when it has none. Fixed rows only.</summary>
    public static PageTableCell EnsureSettings(SuitePage page, PageTable table, string column, int row)
    {
        if (Settings(table, column, row) is { } found) return found;
        var settings = new PageTableCell { Id = UniqueId(page, column + "_" + row.ToString(CultureInfo.InvariantCulture)), Row = row, Column = column };
        table.Cells ??= new List<PageTableCell>();
        table.Cells.Add(settings);
        SortCells(table);
        return settings;
    }

    /// <summary>Drops the cell's own settings (it then follows its column again).</summary>
    public static void ClearSettings(PageTable table, string column, int row)
    {
        table.Cells?.RemoveAll(c => c.Row == row && string.Equals(c.Column, column, StringComparison.Ordinal));
        if (table.Cells is { Count: 0 }) table.Cells = null;
    }

    /// <summary>Adds a fixed row at <paramref name="position"/> (1-based; past the end appends). Settings, defaults and cell rows below move down.</summary>
    public static void InsertRow(PageTable table, int position, string label)
    {
        if (table.Rows.Mode != PageRows.Fixed) return;
        var labels = table.Rows.Labels ??= new List<string>();
        position = Math.Clamp(position, 1, labels.Count + 1);
        labels.Insert(position - 1, label);
        foreach (var column in table.Columns)
        {
            if (column.Defaults is { } d) d.Insert(Math.Min(position - 1, d.Count), null);
            if (column.Demo is { } demo && position - 1 <= demo.Count) demo.Insert(position - 1, null);
            if (column.InRows is { } inRows)
            {
                for (var i = 0; i < inRows.Count; i++) if (inRows[i] >= position) inRows[i]++;
                inRows.Sort();
            }
        }
        foreach (var cell in table.Cells ?? new()) if (cell.Row >= position) cell.Row++;
    }

    /// <summary>Removes the fixed row at <paramref name="position"/>: its labels, defaults, cell settings; rows below move up.</summary>
    public static void RemoveRow(PageTable table, int position)
    {
        if (table.Rows.Mode != PageRows.Fixed || table.Rows.Labels is not { } labels || position < 1 || position > labels.Count) return;
        labels.RemoveAt(position - 1);
        foreach (var column in table.Columns)
        {
            if (column.Defaults is { } d && position - 1 < d.Count) d.RemoveAt(position - 1);
            if (column.Demo is { } demo && position - 1 < demo.Count) demo.RemoveAt(position - 1);
            if (column.InRows is { } inRows)
            {
                inRows.Remove(position);
                for (var i = 0; i < inRows.Count; i++) if (inRows[i] > position) inRows[i]--;
            }
        }
        table.Cells?.RemoveAll(c => c.Row == position);
        foreach (var cell in table.Cells ?? new()) if (cell.Row > position) cell.Row--;
        if (table.Cells is { Count: 0 }) table.Cells = null;
        // A column left with no cell at all goes too.
        foreach (var column in table.Columns.Where(c => c.InRows is { Count: 0 }).ToList()) RemoveColumn(table, column.Id);
    }

    /// <summary>
    /// Adds a cell at the end of row <paramref name="row"/>: a new column of <paramref name="kind"/> with a cell in this row only (in an
    /// open table, every row has it). Returns the column.
    /// </summary>
    public static PageColumn AddCell(SuitePage page, PageTable table, int row, string kind = PageColumn.Reading, string? label = null)
    {
        var id = UniqueColumnId(table, label ?? "cell");
        var column = new PageColumn { Id = id, Label = label ?? "New cell", Kind = kind };
        if (kind == PageColumn.Calculated) { column.Formula = "0"; column.Decimals = 1; }
        if (kind == PageColumn.Choice) column.Items = new List<string> { "Pass", "Fail" };
        var count = table.Rows.Labels?.Count ?? 0;
        if (table.Rows.Mode == PageRows.Fixed && count > 1) column.InRows = new List<int> { row };
        table.Columns.Add(column);
        return column;
    }

    /// <summary>Puts a cell back in a row for a column that has none there (fixed rows).</summary>
    public static void RestoreCell(PageTable table, string column, int row)
    {
        if (table.Columns.FirstOrDefault(c => c.Id == column) is not { InRows: { } inRows } c) return;
        if (!inRows.Contains(row)) inRows.Add(row);
        inRows.Sort();
        if (inRows.Count >= (table.Rows.Labels?.Count ?? 0)) c.InRows = null;
    }

    /// <summary>
    /// Removes the cell from its row. In a fixed table the column keeps its cells in the other rows; the last cell of a column removes
    /// the column. In an open table the whole column goes (every row has the same cells).
    /// </summary>
    public static void RemoveCell(PageTable table, string column, int row)
    {
        if (table.Columns.FirstOrDefault(c => c.Id == column) is not { } c) return;
        var count = table.Rows.Labels?.Count ?? 0;
        if (table.Rows.Mode != PageRows.Fixed) { RemoveColumn(table, column); return; }
        var rows = c.InRows ?? Enumerable.Range(1, count).ToList();
        rows.Remove(row);
        if (rows.Count == 0) { RemoveColumn(table, column); return; }
        c.InRows = rows;
        if (c.Defaults is { } d && row <= d.Count) d[row - 1] = null;
        if (c.Defaults is { } all && all.All(v => v is null)) c.Defaults = null;
        ClearSettings(table, column, row);
    }

    /// <summary>Removes a column with its cell settings and its statistics and import entries.</summary>
    public static void RemoveColumn(PageTable table, string column)
    {
        table.Columns.RemoveAll(c => c.Id == column);
        table.Cells?.RemoveAll(c => c.Column == column);
        if (table.Cells is { Count: 0 }) table.Cells = null;
        if (table.StatColumns is { } stats) { stats.Remove(column); if (stats.Count == 0) table.StatColumns = null; }
        table.Import?.Columns?.Remove(column);
    }

    /// <summary>Moves a column one place left (-1) or right (+1) in the shared shape: its cell moves in every row that has it.</summary>
    public static void MoveColumn(PageTable table, string column, int step)
    {
        var index = table.Columns.FindIndex(c => c.Id == column);
        var target = index + step;
        if (index < 0 || target < 0 || target >= table.Columns.Count) return;
        (table.Columns[index], table.Columns[target]) = (table.Columns[target], table.Columns[index]);
    }

    /// <summary>A column id unique in the table, made from <paramref name="wanted"/>.</summary>
    public static string UniqueColumnId(PageTable table, string wanted)
    {
        var clean = Regex.Replace(wanted ?? string.Empty, "[^A-Za-z0-9_]+", "_").Trim('_').ToLowerInvariant();
        if (clean.Length == 0 || !char.IsAsciiLetter(clean[0])) clean = "c_" + clean;
        if (Regex.IsMatch(clean, "^r[0-9]+$")) clean = "c_" + clean;
        var taken = new HashSet<string>(table.Columns.Select(c => c.Id), StringComparer.OrdinalIgnoreCase) { "rows", "row", "n", "mean", "average", "sd", "cov", "min", "max", "count", "sum", "median", "range", "first", "last", "worst" };
        if (!taken.Contains(clean)) return clean;
        for (var n = 2; ; n++)
            if (!taken.Contains(clean + "_" + n.ToString(CultureInfo.InvariantCulture))) return clean + "_" + n.ToString(CultureInfo.InvariantCulture);
    }

    private static void SortCells(PageTable table) =>
        table.Cells?.Sort((a, b) => a.Row != b.Row ? a.Row.CompareTo(b.Row)
            : table.Columns.FindIndex(c => c.Id == a.Column).CompareTo(table.Columns.FindIndex(c => c.Id == b.Column)));
}
