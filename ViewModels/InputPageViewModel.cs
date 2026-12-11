using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public partial class InputPageViewModel : ViewModelBase
{
    private Dictionary<string, string?> _values;
    private Dictionary<string, string?>? _undo;
    private readonly Dictionary<string, PageCellViewModel> _cells = new(StringComparer.Ordinal);
    public InputPageViewModel(SuitePage definition, IReadOnlyDictionary<string, string?>? values = null, bool isReadOnly = false)
    {
        Definition = definition; _isReadOnly = isReadOnly;
        _values = values?.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal) ?? new(StringComparer.Ordinal);
        Tables = definition.Tables.Select(t => new PageTableViewModel(t,
            (row, column) => MakeTableCell(t, column, row),
            (text, row, column) => PasteText(t, text, row, column), row => ClearRow(t, row),
            Entries, writes => ApplyImport(t, writes), () => IsReadOnly)).ToList();
        Cells = definition.Cells.Select(c => MakeCell(PageKeys.Cell(definition.Id, c.Id), c.Label ?? c.Id, c.Kind, c.Unit, null, () => null)).ToList();
        Refresh();
    }
    public SuitePage Definition { get; }
    public string Name => Definition.Name;
    public bool IsShared => Definition.Test is null;
    public IReadOnlyList<PageTableViewModel> Tables { get; }
    public IReadOnlyList<PageCellViewModel> Cells { get; }
    public bool HasCells => Cells.Count > 0;
    public event Action? Changed;
    internal event Action<Action>? UndoRecorded;
    internal Action? SessionUndo { get; set; }
    [ObservableProperty] private bool _isReadOnly;
    [ObservableProperty] private string _toast = string.Empty;

    /// <summary>"Used by: …" for the page's cells: the tests whose formulas read them.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCellsUsedBy))] private string _cellsUsedBy = string.Empty;

    [ObservableProperty] private string _cellsUsedByTip = string.Empty;

    public bool HasCellsUsedBy => CellsUsedBy.Length > 0;

    /// <summary>True while a test card's Edit in Data Entry points at this page's cells.</summary>
    [ObservableProperty] private bool _isCellsHighlighted;

    /// <summary>
    /// True when every page cell is calculated (values worked out from the tables, such as each station's error): they are not
    /// entered, so they are grouped under "Calculated values" and folded away until shown.
    /// </summary>
    public bool CellsAllCalculated => Cells.Count > 0 && Cells.All(c => c.IsCalculated);

    /// <summary>The folded "Calculated values" group is open (always open when the page has cells to enter).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCellItems), nameof(CellsToggleText))]
    private bool _isCellsExpanded;

    /// <summary>The page cells are drawn: cells to enter always, calculated-only cells once their group is opened.</summary>
    public bool ShowCellItems => !CellsAllCalculated || IsCellsExpanded;

    /// <summary>The label of the button that opens or folds the calculated cells: "Show calculated values (14)".</summary>
    public string CellsToggleText => IsCellsExpanded ? "Hide calculated values" : $"Show calculated values ({Cells.Count})";

    /// <summary>A highlighted cells group (Edit in Data Entry) opens, so the highlight can be seen.</summary>
    partial void OnIsCellsHighlightedChanged(bool value)
    {
        if (value) IsCellsExpanded = true;
    }

    /// <summary>"Not performed: kVp Accuracy" when the test that owns this page is marked Not performed (its page is locked); else empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotPerformedNote))]
    private string _notPerformedNote = string.Empty;

    public bool HasNotPerformedNote => NotPerformedNote.Length > 0;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ToggleCells() => IsCellsExpanded = !IsCellsExpanded;

    internal void SetCellsUsedBy(IReadOnlyList<string> tests) => (CellsUsedBy, CellsUsedByTip) = PageTableViewModel.UsedByText(tests);
    partial void OnIsReadOnlyChanged(bool value) => Refresh();
    private static string? Default(PageTable table, PageColumn column, int row) => PageGrid.ValueText(table, column, row);
    private PageCellViewModel MakeCell(string key, string label, string kind, string? unit, IReadOnlyList<string>? items, Func<string?> fallback)
    {
        var cell = new PageCellViewModel(key, label, kind, unit, items,
            () => _values.GetValueOrDefault(key) ?? fallback(), value => Edit(key, value), () => IsReadOnly);
        _cells[key] = cell;
        return cell;
    }

    /// <summary>
    /// A table cell: a jagged row's missing cell is an empty, locked placeholder (schema 6); a fixed cell shows the suite's value and
    /// cannot be entered; a cell's own name and unit replace the column's.
    /// </summary>
    private PageCellViewModel MakeTableCell(PageTable table, PageColumn column, int row)
    {
        var key = PageKeys.TableCell(Definition.Id, table.Id, column.Id, row);
        var settings = PageGrid.Settings(table, column.Id, row);
        if (!PageGrid.HasCell(table, column, row))
            return new PageCellViewModel(key, column.Label ?? column.Id, column.Kind, column.Unit, column.Items, () => null, _ => { }, () => true) { IsAbsent = true };
        if (settings?.IsFixed == true && column.Kind != PageColumn.Calculated)
            return new PageCellViewModel(key, settings.Label ?? column.Label ?? column.Id, column.Kind, settings.Unit ?? column.Unit, column.Items,
                () => Default(table, column, row), _ => { }, () => true) { IsFixed = true };
        return MakeCell(key, settings?.Label ?? column.Label ?? column.Id, column.Kind, settings?.Unit ?? column.Unit, column.Items, () => Default(table, column, row));
    }
    public Dictionary<string, string?> ToKeys() => _values.Where(p => KnownKey(p.Key) && !string.IsNullOrEmpty(p.Value))
        .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
    public bool KnownKey(string key)
    {
        if (!PageKeys.TryParse(key, out var k) || k.Page != Definition.Id || k.IsRevision) return false;
        if (k.Table is null) return Definition.Cells.Any(c => c.Id == k.Cell && c.Kind != PageColumn.Calculated);
        var table = Definition.Tables.FirstOrDefault(t => t.Id == k.Table);
        return table is not null && k.Row <= PageRowRule.MaxRows(table) && table.Columns.Any(c => c.Id == k.Column && c.Kind != PageColumn.Calculated
            && PageGrid.HasCell(table, c, k.Row!.Value) && !PageGrid.IsFixed(table, c.Id, k.Row!.Value));
    }
    public PageEntries Entries()
    {
        var result = new PageEntries();
        foreach (var (key, value) in ToKeys())
        {
            PageKeys.TryParse(key, out var k);
            if (k.Table is null) result.Cell(k.Cell!, value);
            else result.TableCell(k.Table, k.Column!, k.Row!.Value, value);
        }
        return result;
    }
    private void Edit(string key, string? text)
    {
        if (IsReadOnly || !_cells.TryGetValue(key, out var cell)) return;
        Toast = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) _values.Remove(key);
        else
        {
            var value = text.Trim().Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            if (cell.IsReading)
            {
                var parsed = PageClipboard.ParseNumber(value, CultureInfo.CurrentCulture, cell.Unit);
                if (!parsed.IsValid) { cell.Ambiguous = false; cell.Draft = text; return; }
                value = parsed.Text!; cell.Ambiguous = parsed.Ambiguous;
            }
            if (cell.IsChoice)
            {
                var pick = cell.Items.FirstOrDefault(i => PageClipboard.Normalize(i) == PageClipboard.Normalize(value));
                if (pick is null) { cell.Draft = text; return; }
                value = pick;
            }
            if (cell.IsText)
            {
                if (value.Length > 1000) { Toast = "Text is limited to 1,000 characters"; cell.Refresh(); return; }
                PageKeys.TryParse(key, out var target);
                var total = _values.Where(p => p.Key != key && PageKeys.TryParse(p.Key, out var k) && k.Table == target.Table &&
                    Definition.Tables.First(t => t.Id == k.Table).Columns.Any(c => c.Id == k.Column && c.Kind == PageColumn.Text)).Sum(p => p.Value?.Length ?? 0);
                if (total + value.Length > 100000) { Toast = "Table text is limited to 100,000 characters"; return; }
            }
            _values[key] = value;
            StoreRowDefaults(key);
        }
        cell.Draft = null;
        Refresh(); Changed?.Invoke();
    }
    private void StoreRowDefaults(string key)
    {
        PageKeys.TryParse(key, out var k);
        if (k.Table is null || k.Row is null) return;
        var table = Definition.Tables.First(t => t.Id == k.Table);
        var reading = table.Columns.Any(c => c.Kind == PageColumn.Reading &&
            _values.TryGetValue(PageKeys.TableCell(Definition.Id, table.Id, c.Id, k.Row.Value), out var value) &&
            value != Default(table, c, k.Row.Value));
        if (!reading) return;
        foreach (var c in table.Columns.Where(c => c.Kind == PageColumn.Reading && !PageGrid.IsFixed(table, c.Id, k.Row.Value)))
        {
            var target = PageKeys.TableCell(Definition.Id, table.Id, c.Id, k.Row.Value);
            if (!_values.ContainsKey(target) && Default(table, c, k.Row.Value) is { Length: > 0 } value) _values[target] = value;
        }
    }
    internal void Refresh()
    {
        foreach (var table in Tables)
        {
            var def = table.Definition;
            var count = def.Rows.Mode == PageRows.Fixed ? def.Rows.Labels?.Count ?? 0 :
                PageRowRule.DisplayedRows(def.Rows.Start ?? 3, def.Rows.MaxRows ?? 50, PageRowRule.HighestStoredPosition(_values, Definition.Id, def));
            table.Refresh(count);
        }
        foreach (var cell in Cells) cell.Refresh();
    }
    public void Replace(IReadOnlyDictionary<string, string?> keys, bool emptyOnly = false)
    {
        if (IsReadOnly) return;
        foreach (var (key, value) in keys)
            if (KnownKey(key) && (!emptyOnly || string.IsNullOrEmpty(_cells.GetValueOrDefault(key)?.Text ?? _values.GetValueOrDefault(key))))
            { if (string.IsNullOrEmpty(value)) _values.Remove(key); else _values[key] = value; }
        Refresh(); Changed?.Invoke();
    }
    public void SetContent(IReadOnlyDictionary<string, string?> keys)
    {
        if (IsReadOnly) return;
        _values = keys.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        Refresh(); Changed?.Invoke();
    }
    public void ClearRow(PageTable table, int row)
    {
        if (IsReadOnly) return;
        _undo = new(_values, StringComparer.Ordinal);
        UndoRecorded?.Invoke(UndoLocal);
        foreach (var column in table.Columns) _values.Remove(PageKeys.TableCell(Definition.Id, table.Id, column.Id, row));
        Refresh(); Changed?.Invoke();
    }
    public void Undo()
    {
        if (IsReadOnly) return;
        if (SessionUndo is not null) SessionUndo();
        else UndoLocal();
    }
    private void UndoLocal()
    {
        if (IsReadOnly || _undo is null) return;
        _values = _undo; _undo = null;
        foreach (var cell in _cells.Values) { cell.Draft = null; cell.Ambiguous = false; }
        Refresh(); Changed?.Invoke();
    }
    public void PasteText(PageTable table, string text, int row, int column)
    {
        if (IsReadOnly) return;
        ApplyPaste(PageClipboard.ApplyTo(PageClipboard.Parse(text, CultureInfo.CurrentCulture), table, row, column, Entries()), table.Id);
    }
    private (int Written, int Refused) ApplyImport(PageTable table, IReadOnlyList<CellWrite> writes)
    {
        if (IsReadOnly || writes.Count == 0) return (0, 0);
        var updated = new Dictionary<string, string?>(_values, StringComparer.Ordinal);
        var accepted = new List<(string Key, CellWrite Write)>(); var refused = 0;
        var textColumns = table.Columns.Where(c => c.Kind == PageColumn.Text).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var totalText = updated.Where(p => PageKeys.TryParse(p.Key, out var key) && key.Page == Definition.Id &&
            key.Table == table.Id && textColumns.Contains(key.Column!)).Sum(p => (long)(p.Value?.Length ?? 0));
        foreach (var write in writes)
        {
            var key = PageKeys.TableCell(Definition.Id, table.Id, write.ColumnId, write.Row);
            if (!KnownKey(key) || string.IsNullOrEmpty(write.Value)) continue;
            if (textColumns.Contains(write.ColumnId))
            {
                var count = totalText - (updated.GetValueOrDefault(key)?.Length ?? 0) + write.Value.Length;
                if (count > 100000) { refused++; continue; }
                totalText = count;
            }
            updated[key] = write.Value; accepted.Add((key, write));
        }
        if (accepted.Count == 0) return (0, refused);
        _undo = new(_values, StringComparer.Ordinal); UndoRecorded?.Invoke(UndoLocal);
        _values = updated;
        foreach (var entry in accepted) StoreRowDefaults(entry.Key);
        Refresh();
        foreach (var (key, write) in accepted)
            if (_cells.TryGetValue(key, out var cell)) { cell.Draft = null; cell.Ambiguous = write.Ambiguous; }
        Changed?.Invoke();
        return (accepted.Count, refused);
    }
    public void PasteCellText(string text, int cell)
    {
        if (IsReadOnly) return;
        ApplyPaste(PageClipboard.ApplyTo(PageClipboard.Parse(text, CultureInfo.CurrentCulture), Definition, cell, Entries()), null);
    }
    private void ApplyPaste(PagePasteResult result, string? table)
    {
        _undo = new(_values, StringComparer.Ordinal);
        UndoRecorded?.Invoke(UndoLocal);
        foreach (var (key, value) in result.Entries.Values)
            if (!string.IsNullOrEmpty(value)) _values[PageKeys.TableCell(Definition.Id, key.Table, key.Column, key.Row)] = value;
        foreach (var (key, value) in result.Entries.Cells)
            if (!string.IsNullOrEmpty(value)) _values[PageKeys.Cell(Definition.Id, key)] = value;
        foreach (var key in _values.Keys.ToArray()) if (KnownKey(key)) StoreRowDefaults(key);
        Refresh();
        foreach (var cell in _cells.Values) { cell.Draft = null; cell.Ambiguous = false; }
        foreach (var (key, draft) in result.Drafts)
            if (_cells.TryGetValue(PageKeys.TableCell(Definition.Id, table!, key.Column, key.Row), out var draftCell)) draftCell.Draft = draft;
        foreach (var (key, draft) in result.CellDrafts) _cells[PageKeys.Cell(Definition.Id, key)].Draft = draft;
        foreach (var key in result.AmbiguousCells) if (_cells.TryGetValue(PageKeys.TableCell(Definition.Id, table!, key.Column, key.Row), out var c)) c.Ambiguous = true;
        foreach (var key in result.AmbiguousPageCells) _cells[PageKeys.Cell(Definition.Id, key)].Ambiguous = true;
        var notes = new List<string>();
        if (result.HeaderDropped) notes.Add("Header row dropped");
        if (result.Dropped > 0) notes.Add($"{result.Dropped} cells dropped");
        if (result.InvalidNumbers > 0) notes.Add($"{result.InvalidNumbers} cells weren't numbers");
        if (result.InvalidChoices > 0) notes.Add($"{result.InvalidChoices} cells weren't in the list");
        if (result.Ambiguous > 0) notes.Add($"{result.Ambiguous} ambiguous values stored as read (first: {result.FirstAmbiguous?.Input} stored as {result.FirstAmbiguous?.Stored})");
        if (result.Truncated > 0) notes.Add($"{result.Truncated} cells cut: Text is limited to 1,000 characters");
        if (result.TextLimitRefusals > 0) notes.Add($"{result.TextLimitRefusals} cells refused: Table text is limited to 100,000 characters");
        Toast = string.Join("; ", notes); Changed?.Invoke();
    }
    public void Show(PageSlots slots)
    {
        foreach (var table in Tables)
        {
            var values = slots.Tables[table.Definition.Id];
            table.Note = string.Empty;
            foreach (var row in table.Rows)
            {
                row.Error = string.Empty;
                for (var c = 0; c < row.Cells.Count; c++) row.Cells[c].Show(values.Cell(table.Definition.Columns[c].Id, row.Position), table.Definition.Columns[c].Decimals ?? 2);
            }
        }
        foreach (var cell in Definition.Cells) _cells[PageKeys.Cell(Definition.Id, cell.Id)].Show(slots.Cells[cell.Id], cell.Decimals ?? 2);
        foreach (var error in slots.Tables.Values.SelectMany(t => t.Cells.Values).Concat(slots.Cells.Values).Select(s => s.Error).Where(e => e is not null)) Mark(error);
    }
    public void Mark(FormulaError? error)
    {
        if (error is null) return;
        var tip = error.Code + ": " + error.Message;
        var rowMatch = System.Text.RegularExpressions.Regex.Match(error.Message, @"[Rr]ow (\d+)");
        var position = rowMatch.Success ? int.Parse(rowMatch.Groups[1].Value, CultureInfo.InvariantCulture) : (int?)null;
        if (error.Code == "E316") foreach (var table in Tables.Where(t => error.Message.Contains("\"" + t.Label + "\"", StringComparison.Ordinal))) table.Note = "No rows entered · " + tip;
        if (error.Code == "E318") foreach (var table in Tables.Where(t => error.Message.Contains("\"" + t.Label + "\"", StringComparison.Ordinal)))
                foreach (var row in table.Rows.Where(r => r.Position == position)) row.Error = tip;
        if (error.Code is "E314" or "E315" or "E319")
            foreach (var cell in _cells.Values.Where(c => string.IsNullOrEmpty(c.Text) && (error.Code == "E319" ? c.IsChoice : c.IsReading)))
            {
                PageKeys.TryParse(cell.Key, out var key);
                var table = Tables.FirstOrDefault(t => t.Definition.Id == key.Table);
                if (position is not null && key.Row != position) continue;
                if (error.Code == "E314" && key.Table is not null) continue;
                if (error.Code == "E315" && (table is null || !error.Message.Contains("\"" + table.Label + "\"", StringComparison.Ordinal))) continue;
                if (error.Message.Contains("\"" + cell.Label + "\"", StringComparison.OrdinalIgnoreCase)) cell.Error = tip;
            }
    }
}
