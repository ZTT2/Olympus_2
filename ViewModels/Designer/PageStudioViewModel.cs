using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// One cell of the studio grid (item 31): a table cell of a jagged row, or a page cell. Selecting it opens the Properties panel.
/// </summary>
public sealed partial class StudioCellViewModel : ObservableObject
{
    public StudioCellViewModel(string key, string title, string detail, string badge, string? tableId, string? columnId, int row, string? pageCellId)
    {
        Key = key; Title = title; Detail = detail; Badge = badge; TableId = tableId; ColumnId = columnId; Row = row; PageCellId = pageCellId;
    }

    /// <summary>"t|table|column|row" for a table cell, "c|id" for a page cell: the selection survives a rebuild by it.</summary>
    public string Key { get; }

    /// <summary>The cell's name.</summary>
    public string Title { get; }

    /// <summary>The value or formula and unit, one line ("60 kV", "= ({meas} - {set}) …", "Pass, Fail").</summary>
    public string Detail { get; }

    /// <summary>"Fixed", "Entry", "Calculated", "Choice" or "Text".</summary>
    public string Badge { get; }

    public string? TableId { get; }
    public string? ColumnId { get; }
    public int Row { get; }
    public string? PageCellId { get; }

    /// <summary>True for a fixed value (the tile is shaded).</summary>
    public bool IsFixed => Badge == "Fixed";

    /// <summary>True for a cell outside the tables.</summary>
    public bool IsPageCell => PageCellId is not null;

    /// <summary>True while the Properties panel shows this cell.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>The model chip ("2 models"): how many make and model layers give this cell another value; empty for none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasModelChip))] private string _modelChip = string.Empty;

    public bool HasModelChip => ModelChip.Length > 0;

    /// <summary>Layer lens: true when the layer on view changes this cell (it is tinted).</summary>
    [ObservableProperty] private bool _isChangedInLayer;

    public static string Key4(string table, string column, int row) => "t|" + table + "|" + column + "|" + row.ToString(CultureInfo.InvariantCulture);
    public static string KeyOfPageCell(string id) => "c|" + id;
}

/// <summary>
/// One line of the make and model table (item 31, option 13): a cell with a value, its base value and its value in each override layer
/// ("—" when the layer keeps the base value).
/// </summary>
public sealed record ModelTableRow(StudioCellViewModel Cell, string Name, string BaseValue, IReadOnlyList<string> Values);

/// <summary>One row of a studio table: its label and the cells it has (a jagged row).</summary>
public sealed partial class StudioRowViewModel : ObservableObject
{
    private readonly PageStudioViewModel _studio;

    public StudioRowViewModel(PageStudioViewModel studio, StudioTableViewModel table, int row, string label, IReadOnlyList<StudioCellViewModel> cells)
    {
        _studio = studio; Table = table; Row = row; _label = label; Cells = cells;
    }

    public StudioTableViewModel Table { get; }
    public int Row { get; }
    public IReadOnlyList<StudioCellViewModel> Cells { get; }

    /// <summary>The fixed row label; editing it renames the row.</summary>
    [ObservableProperty] private string _label;

    /// <summary>True when the label can be edited (fixed rows).</summary>
    public bool CanRename => Table.IsFixed;

    partial void OnLabelChanged(string value) => _studio.RenameRow(Table.Id, Row, value);
}

/// <summary>One table of the studio grid.</summary>
public sealed class StudioTableViewModel
{
    public StudioTableViewModel(string id, string label, bool isFixed)
    {
        Id = id; Label = label; IsFixed = isFixed;
    }

    public string Id { get; }
    public string Label { get; }
    public bool IsFixed { get; }

    /// <summary>"Fixed rows" or "Rows added while testing".</summary>
    public string RowsText => IsFixed ? "Fixed rows" : "Rows added while testing";

    public ObservableCollection<StudioRowViewModel> Rows { get; } = new();
}

/// <summary>
/// The studio grid of one input page (item 31, architecture.md D308): each table as jagged rows of cells, the page cells, and the
/// Properties panel of the selected cell. Every edit is made on a copy of the page and written through the card's scope (the base suite or
/// a make or model layer), so it is undoable and saved like any draft edit. Holds no Avalonia type.
/// </summary>
public sealed partial class PageStudioViewModel : ViewModelBase
{
    private readonly Func<string, SuitePage, string?> _write;
    private bool _renaming;

    /// <summary>
    /// Creates the grid; <paramref name="write"/> writes an edited page into the card's scope and returns the refusal text (null when
    /// written).
    /// </summary>
    public PageStudioViewModel(Func<string, SuitePage, string?> write) => _write = write;

    /// <summary>The page on view (the scope's copy); null when none.</summary>
    public SuitePage? Page { get; private set; }

    /// <summary>True when the scope is a make or model layer: structure edits (rows, cells, ids, kinds) are made in the base suite.</summary>
    public bool IsLayer { get; private set; }

    /// <summary>True when the page's structure can be edited here (the base suite).</summary>
    public bool CanEditStructure => Page is not null && !IsLayer;

    /// <summary>The make and model values of the Properties panel; the card sets it when it has layers.</summary>
    public IModelValues? ModelValues { get; set; }

    public ObservableCollection<StudioTableViewModel> Tables { get; } = new();
    public ObservableCollection<StudioCellViewModel> PageCells { get; } = new();

    /// <summary>The make and model table: the layer names (column heads) and one line per cell with a value.</summary>
    public IReadOnlyList<string> ModelTableLayers { get; private set; } = Array.Empty<string>();

    public ObservableCollection<ModelTableRow> ModelTable { get; } = new();

    /// <summary>True when the suite has layers and the page has cells with values.</summary>
    public bool HasModelTable => ModelTable.Count > 0 && ModelTableLayers.Count > 0 && Panels.ModelTable;

    /// <summary>Fills the make and model table (from <see cref="IModelValues.Mark"/>).</summary>
    public void SetModelTable(IReadOnlyList<string> layers, IEnumerable<ModelTableRow> rows)
    {
        ModelTableLayers = layers;
        ModelTable.Clear();
        foreach (var row in rows) ModelTable.Add(row);
        OnPropertyChanged(nameof(ModelTableLayers)); OnPropertyChanged(nameof(HasModelTable));
    }

    /// <summary>True when the page has cells outside its tables.</summary>
    public bool HasPageCells => PageCells.Count > 0;

    /// <summary>True when a page is on view.</summary>
    public bool HasPage => Page is not null;

    /// <summary>The selected cell, or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPropertiesOpen))] private StudioCellViewModel? _selectedCell;

    /// <summary>The Properties panel of the selected cell, or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPropertiesOpen))] private CellPropertiesViewModel? _properties;

    /// <summary>True while the Properties panel is open.</summary>
    public bool IsPropertiesOpen => Properties is not null;

    /// <summary>The last refusal, empty when none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNotice))] private string _notice = string.Empty;

    public bool HasNotice => Notice.Length > 0;

    /// <summary>Raised after every rebuild of the grid (the tester preview and the make and model table follow it).</summary>
    public event Action? Rebuilt;

    /// <summary>
    /// Shows <paramref name="page"/>. The same page with the same content (after this grid's own write) keeps the grid and the open panel;
    /// anything else rebuilds the grid and keeps the selected cell when it still exists.
    /// </summary>
    public void Load(SuitePage? page, bool isLayer, bool refreshPanel = true)
    {
        if (page is not null && Page is not null && page.Id == Page.Id && isLayer == IsLayer && Same(page, Page))
        {
            Page = page;
            return;
        }
        Page = page;
        IsLayer = isLayer;
        Rebuild(refreshPanel);
    }

    private static bool Same(SuitePage a, SuitePage b) =>
        SuiteJson.PageNode(a).ToJsonString() == SuiteJson.PageNode(b).ToJsonString();

    /// <summary>Builds the tables, rows and cells again from <see cref="Page"/>, keeping the selection by key.</summary>
    public void Rebuild(bool refreshPanel = true)
    {
        var keep = SelectedCell?.Key;
        Tables.Clear();
        PageCells.Clear();
        if (Page is { } page)
        {
            foreach (var table in page.Tables)
            {
                var t = new StudioTableViewModel(table.Id, table.Label ?? table.Id, table.Rows.Mode == PageRows.Fixed);
                foreach (var row in PageGrid.Rows(table))
                    t.Rows.Add(new StudioRowViewModel(this, t, row.Row, row.Label, row.Cells.Select(c => MakeCell(page, c)).ToList()));
                Tables.Add(t);
            }
            foreach (var cell in page.Cells)
                PageCells.Add(new StudioCellViewModel(StudioCellViewModel.KeyOfPageCell(cell.Id), cell.Label ?? cell.Id,
                    cell.Kind == PageColumn.Calculated ? "= " + cell.Formula : WithUnit(cell.Demo?.ToString(CultureInfo.CurrentCulture) ?? string.Empty, cell.Unit),
                    cell.Kind == PageColumn.Calculated ? "Calculated" : "Entry", null, null, 0, cell.Id));
        }
        if (ModelValues is { } values) values.Mark(this);
        else SetModelTable(Array.Empty<string>(), Array.Empty<ModelTableRow>());
        var found = keep is null ? null : AllCells().FirstOrDefault(c => c.Key == keep);
        SelectedCell = found;
        if (found is null) Properties = null;
        else
        {
            found.IsSelected = true;
            if (Properties is null || Properties.Key != found.Key) Properties = new CellPropertiesViewModel(this, found);
            else if (refreshPanel) Properties.Refresh();
        }
        OnPropertyChanged(nameof(HasPageCells)); OnPropertyChanged(nameof(HasPage)); OnPropertyChanged(nameof(CanEditStructure));
        AddTableCommand.NotifyCanExecuteChanged(); AddPageCellCommand.NotifyCanExecuteChanged();
        RefreshPreview();
        PasteTableCommand.NotifyCanExecuteChanged();
        Rebuilt?.Invoke();
    }

    private static StudioCellViewModel MakeCell(SuitePage page, GridCell cell)
    {
        var column = cell.Column;
        var badge = column.Kind switch
        {
            PageColumn.Calculated => "Calculated",
            PageColumn.Choice => cell.IsFixed ? "Fixed" : "Choice",
            PageColumn.Text => cell.IsFixed ? "Fixed" : "Text",
            _ => cell.IsFixed ? "Fixed" : "Entry"
        };
        var detail = column.Kind switch
        {
            PageColumn.Calculated => "= " + column.Formula,
            PageColumn.Choice => cell.ValueText ?? string.Join(", ", column.Items ?? new()),
            PageColumn.Text => cell.ValueText ?? string.Empty,
            _ => WithUnit(cell.ValueText ?? string.Empty, cell.Unit)
        };
        if (cell.Settings?.Tolerance is { } tolerance) detail = (detail.Length > 0 ? detail + "  " : string.Empty) + PageGrid.ToleranceText(cell.Table, tolerance);
        return new StudioCellViewModel(StudioCellViewModel.Key4(cell.Table.Id, column.Id, cell.Row), cell.Label, detail, badge, cell.Table.Id, column.Id, cell.Row, null);
    }

    private static string WithUnit(string value, string? unit) =>
        value.Length == 0 ? unit is { Length: > 0 } ? "(" + unit + ")" : string.Empty : unit is { Length: > 0 } ? value + " " + unit : value;

    /// <summary>Every cell on view: the table cells row by row, then the page cells.</summary>
    public IEnumerable<StudioCellViewModel> AllCells() => Tables.SelectMany(t => t.Rows).SelectMany(r => r.Cells).Concat(PageCells);

    partial void OnSelectedCellChanged(StudioCellViewModel? oldValue, StudioCellViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        RemoveCellCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Selects a cell and opens its Properties panel.</summary>
    [RelayCommand]
    private void SelectCell(StudioCellViewModel? cell)
    {
        SelectedCell = cell;
        Properties = cell is null ? null : new CellPropertiesViewModel(this, cell);
    }

    /// <summary>Closes the Properties panel.</summary>
    [RelayCommand]
    private void CloseProperties() => SelectCell(null);

    /// <summary>
    /// Makes an edit on a copy of the page and writes it through the scope; the grid is rebuilt. A refused write (no rights, or a structure
    /// change in a layer) leaves the page as it was and shows the reason.
    /// </summary>
    public bool Edit(Action<SuitePage> change, bool fromPanel = false)
    {
        if (Page is not { } page) return false;
        var edited = TestPageCopier.Clone(page);
        try { change(edited); }
        catch (InvalidOperationException ex) { Notice = ex.Message; return false; }
        string? refusal;
        try { refusal = _write(page.Id, edited); }
        catch (InvalidOperationException) { refusal = LayerStructureText; }
        if (refusal is not null) { Notice = refusal; return false; }
        Notice = string.Empty;
        Page = edited;
        Rebuild(!fromPanel);
        return true;
    }

    private const string LayerStructureText = "A make or model layer can change values and names only. Change rows, cells and ids in the base suite.";

    /// <summary>True (with the reason in <see cref="Notice"/>) when a layer is on view: rows, cells and tables change in the base suite.</summary>
    private bool RefusedInLayer()
    {
        if (!IsLayer) return false;
        Notice = LayerStructureText;
        return true;
    }

    internal void RenameRow(string table, int row, string label)
    {
        if (_renaming || string.IsNullOrWhiteSpace(label)) return;
        _renaming = true;
        try
        {
            Edit(p =>
            {
                if (p.Tables.FirstOrDefault(t => t.Id == table) is { Rows.Labels: { } labels } && row <= labels.Count) labels[row - 1] = label.Trim();
            });
        }
        finally { _renaming = false; }
    }

    private PageTable? TableOf(SuitePage page, string? id) => page.Tables.FirstOrDefault(t => t.Id == id);

    /// <summary>Adds a fixed row at the end of the table (its cells follow the row above); an open table gets one more starting row.</summary>
    [RelayCommand]
    private void AddRow(StudioTableViewModel? table)
    {
        if (table is null || RefusedInLayer()) return;
        Edit(p =>
        {
            if (TableOf(p, table.Id) is not { } t) return;
            if (t.Rows.Mode == PageRows.Fixed)
            {
                var count = t.Rows.Labels?.Count ?? 0;
                PageGrid.InsertRow(t, count + 1, "Row " + (count + 1).ToString(CultureInfo.CurrentCulture));
                foreach (var column in t.Columns.Where(c => c.InRows is { } r && r.Contains(count))) column.InRows!.Add(count + 1);
            }
            else t.Rows.Start = Math.Min((t.Rows.Start ?? 3) + 1, t.Rows.MaxRows ?? 50);
        });
    }

    /// <summary>Removes a fixed row with its cells.</summary>
    [RelayCommand]
    private void RemoveRow(StudioRowViewModel? row)
    {
        if (row is null || RefusedInLayer() || !row.Table.IsFixed || row.Table.Rows.Count <= 1) return;
        Edit(p => { if (TableOf(p, row.Table.Id) is { } t) PageGrid.RemoveRow(t, row.Row); });
    }

    /// <summary>Adds a reading cell at the end of the row and selects it.</summary>
    [RelayCommand]
    private void AddCell(StudioRowViewModel? row)
    {
        if (row is null || RefusedInLayer()) return;
        string? key = null;
        if (Edit(p =>
            {
                if (TableOf(p, row.Table.Id) is not { } t) return;
                var column = PageGrid.AddCell(p, t, row.Row);
                key = StudioCellViewModel.Key4(t.Id, column.Id, row.Row);
            }) && key is not null)
            SelectCell(AllCells().FirstOrDefault(c => c.Key == key));
    }

    /// <summary>Adds a fixed-row table with one row and one reading cell.</summary>
    [RelayCommand(CanExecute = nameof(CanEditStructure))]
    private void AddTable()
    {
        Edit(p =>
        {
            var id = PageGrid.UniqueId(p, "table");
            p.Tables.Add(new PageTable { Id = id, Label = "New table", Rows = new() { Labels = new() { "Row 1" } }, Columns = { new() { Id = "reading", Label = "Reading" } } });
        });
    }

    /// <summary>Adds a reading cell outside the tables and selects it.</summary>
    [RelayCommand(CanExecute = nameof(CanEditStructure))]
    private void AddPageCell()
    {
        string? id = null;
        if (Edit(p =>
            {
                id = PageGrid.UniqueId(p, "cell");
                p.Cells.Add(new PageCell { Id = id, Label = "New cell" });
            }) && id is not null)
            SelectCell(AllCells().FirstOrDefault(c => c.Key == StudioCellViewModel.KeyOfPageCell(id)));
    }

    /// <summary>Removes a table.</summary>
    [RelayCommand]
    private void RemoveTable(StudioTableViewModel? table)
    {
        if (table is null || RefusedInLayer()) return;
        Edit(p => p.Tables.RemoveAll(t => t.Id == table.Id));
    }

    private bool HasSelectedCell() => SelectedCell is not null;

    /// <summary>Removes the selected cell from its row (the last cell of a column removes the column; a page cell is removed).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedCell))]
    private void RemoveCell()
    {
        if (SelectedCell is not { } cell || RefusedInLayer()) return;
        if (Edit(p =>
            {
                if (cell.PageCellId is { } id) p.Cells.RemoveAll(c => c.Id == id);
                else if (TableOf(p, cell.TableId) is { } t) PageGrid.RemoveCell(t, cell.ColumnId!, cell.Row);
            }))
            SelectCell(null);
    }

    /// <summary>Selects the cell next to the selected one: +1 / -1 along the row, or the same position in the next or previous row.</summary>
    public void MoveSelection(int across, int down)
    {
        var rows = Tables.SelectMany(t => t.Rows).Select(r => r.Cells).Where(c => c.Count > 0).ToList();
        if (PageCells.Count > 0) rows.Add(PageCells.ToList());
        if (rows.Count == 0) return;
        if (SelectedCell is not { } current) { SelectCell(rows[0][0]); return; }
        var r = rows.FindIndex(list => list.Contains(current));
        if (r < 0) return;
        var c = rows[r].ToList().IndexOf(current);
        if (across != 0) c = Math.Clamp(c + across, 0, rows[r].Count - 1);
        if (down != 0) { r = Math.Clamp(r + down, 0, rows.Count - 1); c = Math.Min(c, rows[r].Count - 1); }
        SelectCell(rows[r][c]);
    }
}
