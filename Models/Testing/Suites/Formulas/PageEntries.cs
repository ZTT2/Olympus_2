using System.Collections.Generic;
namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>The entered text of one input page, without storage keys.</summary>
public sealed class PageEntries
{
    public Dictionary<(string Table, string Column, int Row), string?> Values { get; } = new();
    public Dictionary<string, string?> Cells { get; } = new(System.StringComparer.Ordinal);
    public string? Cell(string id) => Cells.GetValueOrDefault(id);
    public void Cell(string id, string? text) => Cells[id] = text;
    public string? TableCell(string table, string column, int row) => Values.GetValueOrDefault((table,column,row));
    public void TableCell(string table, string column, int row, string? text) => Values[(table,column,row)] = text;
}
