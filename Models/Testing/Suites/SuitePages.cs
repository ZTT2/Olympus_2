using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>An input page, shared or owned by one suite test.</summary>
public sealed class SuitePage
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Test { get; set; }
    public List<PageTable> Tables { get; set; } = new();
    public List<PageCell> Cells { get; set; } = new();
}

/// <summary>One input page table and its row and column definitions.</summary>
public sealed class PageTable
{
    public string Id { get; set; } = string.Empty;
    public string? Label { get; set; }
    public PageRows Rows { get; set; } = new();
    public string? RowLabel { get; set; }
    public List<string>? StatColumns { get; set; }
    public PageImport? Import { get; set; }
    public List<PageColumn> Columns { get; set; } = new();

    /// <summary>
    /// Schema 6: the table cells of a fixed-row table that have their own settings (a cell id, name, fixed value or tolerance).
    /// Null or empty when no cell has any; never written then, so the content hash of an older table holds.
    /// </summary>
    public List<PageTableCell>? Cells { get; set; }
}

/// <summary>Fixed row labels or the starting and maximum open row counts.</summary>
public sealed class PageRows
{
    public const string Fixed = "fixed";
    public const string Open = "open";
    public string Mode { get; set; } = Fixed;
    public List<string>? Labels { get; set; }
    public int? Start { get; set; }
    public int? MaxRows { get; set; }
}

/// <summary>A reading, calculated, choice or text column.</summary>
public sealed class PageColumn
{
    public const string Reading = "reading";
    public const string Calculated = "calculated";
    public const string Choice = "choice";
    public const string Text = "text";
    public string Id { get; set; } = string.Empty;
    public string? Label { get; set; }
    public string? Unit { get; set; }
    public string Kind { get; set; } = Reading;
    public string? Formula { get; set; }
    public int? Decimals { get; set; }
    public string? Symbol { get; set; }
    public List<string>? Items { get; set; }
    public List<JsonNode?>? Defaults { get; set; }
    public List<JsonNode?>? Demo { get; set; }

    /// <summary>
    /// Schema 6 (jagged rows): the fixed row positions (1-based, ascending) that have a cell in this column. Null: every row has one,
    /// as in a rectangular table.
    /// </summary>
    public List<int>? InRows { get; set; }
}

/// <summary>A reading or calculated page cell outside a table.</summary>
public sealed class PageCell
{
    public string Id { get; set; } = string.Empty;
    public string? Label { get; set; }
    public string? Unit { get; set; }
    public string Kind { get; set; } = PageColumn.Reading;
    public string? Formula { get; set; }
    public int? Decimals { get; set; }
    public string? Symbol { get; set; }
    public double? Demo { get; set; }
}

/// <summary>
/// Schema 6: the own settings of one table cell of a fixed-row table (the cell in column <see cref="Column"/>, row <see cref="Row"/>).
/// Its kind, formula and choice items come from the column; everything here overrides the column for this cell only.
/// </summary>
public sealed class PageTableCell
{
    /// <summary>Where the tester enters the value (the default; stored as null).</summary>
    public const string Entry = "entry";

    /// <summary>A value set in the suite: shown to the tester, never entered or stored with the results.</summary>
    public const string Fixed = "fixed";

    /// <summary>The cell id: unique on its page (among page cells, tables and table cells). A layer's page patch names the cell by it.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The row position, 1-based.</summary>
    public int Row { get; set; }

    /// <summary>The column id.</summary>
    public string Column { get; set; } = string.Empty;

    /// <summary>The cell's name; null shows the column label.</summary>
    public string? Label { get; set; }

    public string? Unit { get; set; }
    public int? Decimals { get; set; }

    /// <summary>Null (<see cref="Entry"/>) or <see cref="Fixed"/>.</summary>
    public string? Source { get; set; }

    /// <summary>The fixed value, or the value an entry cell starts with (it replaces the column's default for this row).</summary>
    public JsonNode? Value { get; set; }

    /// <summary>The optional tolerance of a reading: a flag beside the value, never a test result.</summary>
    public PageTolerance? Tolerance { get; set; }

    /// <summary>True for a fixed value.</summary>
    [JsonIgnore] public bool IsFixed => Source == Fixed;
}

/// <summary>
/// A cell tolerance: within ± <see cref="Within"/> (percent when <see cref="Percent"/>) of the cell in column <see cref="Of"/>
/// of the same row, and between <see cref="Min"/> and <see cref="Max"/> when set.
/// </summary>
public sealed class PageTolerance
{
    public double? Within { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Percent { get; set; }

    public string? Of { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
}

/// <summary>The table mapping for a meter file.</summary>
public sealed class PageImport
{
    public Dictionary<string, List<string>>? Columns { get; set; }
    public string? RowHeader { get; set; }
    public int? SkipRows { get; set; }
    public string? Decimal { get; set; }
}
