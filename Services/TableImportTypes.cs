using System.Collections.Generic;

namespace Olympus_2.Services;

public sealed record TableImportResult(IReadOnlyList<ImportedRow> Rows, IReadOnlyList<string> Warnings, TableImportMapping Mapping);
public sealed record ImportedRow(string? Label, int FileLine, IReadOnlyDictionary<string, ImportedCell> Cells);
/// <summary>One file cell for a column: a reading's number, a choice or text; a reading converted to the column's unit also carries its exact text.</summary>
public sealed record ImportedCell(double? Number, string? Text, bool Ambiguous);
public sealed record TableImportMapping(IReadOnlyList<FileColumnMap> Columns, char Delimiter)
{
    public bool MatchRowsByLabel { get; init; }
}
public sealed record FileColumnMap(int FileIndex, string Header, string? ColumnId);

public interface TableCells
{
    string? Stored(int row, string column);
    string? Default(int row, string column);
    bool RowUsed(int row);
    int HighestStoredRow { get; }
    int RowCount { get; }
    bool IsOpen { get; }
}

public sealed record TableImportPlan(IReadOnlyList<PlannedChange> Changes, int NewCount, int ReplaceCount, int DroppedRows, IReadOnlyList<string> Notes);
public sealed record PlannedChange(int Row, string Label, string ColumnId, string? Old, string New, bool IsDefault, bool Ticked)
{
    public bool IsListed => !string.IsNullOrEmpty(Old) || IsDefault;
    public bool Ambiguous { get; init; }
}
public sealed record CellWrite(int Row, string ColumnId, string Value)
{
    public bool Ambiguous { get; init; }
}
public sealed record TableImportApplication(IReadOnlyList<CellWrite> Writes, int LeftUnticked);
