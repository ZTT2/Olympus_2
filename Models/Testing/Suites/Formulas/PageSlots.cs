using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
namespace Olympus_2.Models.Testing.Suites.Formulas;

public sealed class CellSlot
{
    public string Label { get; init; } = string.Empty;
    public string Kind { get; init; } = PageColumn.Reading;
    public FormulaValue? Value { get; set; }
    public string? Text { get; init; }
    public FormulaError? Error { get; set; }
    public bool IsEmpty => Value is null && Error is null && string.IsNullOrEmpty(Text);
}
public sealed class TableSlots
{
    public PageTable Definition { get; init; } = new();
    public int RowCount { get; init; }
    public SortedSet<int> UsedRows { get; } = new();
    public Dictionary<(string Column, int Row), CellSlot> Cells { get; } = new();
    public IReadOnlyList<string> StatColumns { get; init; } = Array.Empty<string>();
    public CellSlot Cell(string column, int row) => Cells.GetValueOrDefault((column,row)) ?? new CellSlot();

    /// <summary>The cells a jagged row leaves out (schema 6): they have no slot and are skipped by row statistics and column lists.</summary>
    public HashSet<(string Column, int Row)> Missing { get; } = new();

    /// <summary>True when the row has a cell in the column.</summary>
    public bool Has(string column, int row) => !Missing.Contains((column,row));
}
public sealed class PageSlots
{
    public SuitePage Definition { get; init; } = new();
    public Dictionary<string, CellSlot> Cells { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, TableSlots> Tables { get; } = new(StringComparer.Ordinal);
    public static PageSlots From(SuitePage page, PageEntries entries)
    {
        var result = new PageSlots { Definition = page };
        foreach (var cell in page.Cells)
        {
            var text = entries.Cell(cell.Id); var value = ReadingKeys.ParseNumber(text);
            result.Cells[cell.Id] = new CellSlot { Label = cell.Label ?? cell.Id,Kind = cell.Kind,Text = text,Value = value is { } n && cell.Kind == PageColumn.Reading ? FormulaValue.Of(n) : null };
        }
        foreach (var table in page.Tables)
        {
            var count = PageRowRule.MaxRows(table);
            var slots = new TableSlots { Definition = table,RowCount = count,StatColumns = table.StatColumns ?? table.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToList() };
            // A table with no reading column (a checklist of choices or notes): a row is used when one of its choice or text cells has an entry.
            var entryRows = table.Columns.All(c => c.Kind != PageColumn.Reading);
            for (var row=1;row<=count;row++)
                foreach (var column in table.Columns)
                {
                    if (!PageGrid.HasCell(table,column,row)) { slots.Missing.Add((column.Id,row)); continue; }
                    var def = PageGrid.Value(table,column,row);
                    // A fixed value (schema 6) is the suite's, never an entry: it does not make the row used.
                    if (column.Kind != PageColumn.Calculated && PageGrid.IsFixed(table,column.Id,row))
                    {
                        var fixedText = def?.ToString();
                        var fixedNumber = ReadingKeys.ParseNumber(fixedText);
                        FormulaValue? fixedValue = column.Kind == PageColumn.Reading && fixedNumber is { } fn ? FormulaValue.Of(fn)
                            : column.Kind == PageColumn.Choice && !string.IsNullOrEmpty(fixedText) ? FormulaValue.Of(fixedText) : null;
                        slots.Cells[(column.Id,row)] = new CellSlot { Label = column.Label ?? column.Id,Kind = column.Kind,Text = fixedText,Value = fixedValue };
                        continue;
                    }
                    var text = entries.TableCell(table.Id,column.Id,row);
                    // A missing reading stays missing. The entry view stores untouched defaults when a row becomes used.
                    var number = ReadingKeys.ParseNumber(text);
                    if (column.Kind == PageColumn.Reading && number is { } entered && (def is null || ReadingKeys.ParseNumber(def.ToJsonString()) != entered)) slots.UsedRows.Add(row);
                    if (entryRows && column.Kind is PageColumn.Choice or PageColumn.Text && !string.IsNullOrWhiteSpace(text)) slots.UsedRows.Add(row);
                    if (column.Kind is PageColumn.Choice or PageColumn.Text && string.IsNullOrEmpty(text)) text = def is JsonValue dv && dv.TryGetValue<string>(out var defaultText) ? defaultText : null;
                    FormulaValue? value = column.Kind == PageColumn.Reading && number is { } n ? FormulaValue.Of(n)
                        : column.Kind == PageColumn.Choice && !string.IsNullOrEmpty(text) ? FormulaValue.Of(text) : null;
                    slots.Cells[(column.Id,row)] = new CellSlot { Label = column.Label ?? column.Id,Kind = column.Kind,Text = text,Value = value };
                }
            result.Tables[table.Id] = slots;
        }
        return result;
    }
}
public sealed record RowSlot(PageSlots Page, TableSlots Table, int Row);
