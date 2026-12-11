using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Comparison;

/// <summary>One item to compare (a column): its name and its value for each field key (a missing key shows as a dash).</summary>
public sealed record CompareItem(string Name, IReadOnlyDictionary<string, string?> Values);

/// <summary>One field of the compare table (a row): its key, its label and the group heading it sits under (null: none).</summary>
public sealed record CompareField(string Key, string Label, string? Group = null);

/// <summary>One cell: the value shown and whether it differs from the first item's value in the row.</summary>
public sealed record CompareCell(string Text, bool Differs);

/// <summary>One row: the field, a cell per item, and whether any item differs.</summary>
public sealed record CompareRow(CompareField Field, IReadOnlyList<CompareCell> Cells)
{
    public bool IsDifferent => Cells.Any(c => c.Differs);

    public string Label => Field.Label;
}

/// <summary>
/// A side-by-side compare table (shared block #5; first the Equipment Manager's Compare Units, EQM.16): items as columns, fields
/// as rows, a cell marked when it differs from the first item's value (blank and a dash count as the same; letters compare without
/// case). Pure; <c>Views/Shared/CompareTableView</c> draws it. The Annual Protocol Review keeps its own current / last / reference
/// comparison (<see cref="ProtocolReviewComparison"/>), which has fixed columns and numeric deltas.
/// </summary>
public static class CompareTable
{
    public const string Missing = "—";

    /// <summary>The rows, in field order; with <paramref name="differentOnly"/> only rows where an item differs.</summary>
    public static IReadOnlyList<CompareRow> Build(IReadOnlyList<CompareItem> items, IReadOnlyList<CompareField> fields, bool differentOnly = false)
    {
        var rows = new List<CompareRow>();
        foreach (var field in fields)
        {
            var texts = items.Select(i => i.Values.TryGetValue(field.Key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : Missing).ToList();
            var first = texts.FirstOrDefault() ?? Missing;
            var cells = texts.Select((t, n) => new CompareCell(t, n > 0 && !string.Equals(t, first, StringComparison.CurrentCultureIgnoreCase))).ToList();
            var row = new CompareRow(field, cells);
            if (!differentOnly || row.IsDifferent) rows.Add(row);
        }
        return rows;
    }

    /// <summary>"3 of 18 fields differ."</summary>
    public static string Summary(IReadOnlyList<CompareRow> rows) =>
        $"{rows.Count(r => r.IsDifferent)} of {rows.Count} fields differ.";

    /// <summary>The table as CSV (field, then a column per item), for copying out.</summary>
    public static string ToCsv(IReadOnlyList<CompareItem> items, IReadOnlyList<CompareRow> rows)
    {
        static string Q(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        var lines = new List<string> { string.Join(",", new[] { "Field" }.Concat(items.Select(i => i.Name)).Select(Q)) };
        lines.AddRange(rows.Select(r => string.Join(",", new[] { r.Label }.Concat(r.Cells.Select(c => c.Text)).Select(Q))));
        return string.Join("\r\n", lines) + "\r\n";
    }
}
