using System.Collections.Generic;
using System.Text.Json.Nodes;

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

/// <summary>The table mapping for a meter file.</summary>
public sealed class PageImport
{
    public Dictionary<string, List<string>>? Columns { get; set; }
    public string? RowHeader { get; set; }
    public int? SkipRows { get; set; }
    public string? Decimal { get; set; }
}