using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>The make and model values of a cell (the Properties panel's By make and model section, the chips and the layer lens).</summary>
public interface IModelValues
{
    /// <summary>Sets each cell's model chip and, with a layer on view, its changed tint.</summary>
    void Mark(PageStudioViewModel studio);

    /// <summary>One row per make and model layer for the cell: what it resolves to there, editable.</summary>
    IReadOnlyList<ModelValueRow> RowsFor(PageStudioViewModel studio, StudioCellViewModel cell);
}

/// <summary>One make and model layer's value of a cell in the Properties panel; empty means "same as the layer below".</summary>
public sealed partial class ModelValueRow : ObservableObject
{
    private readonly Func<string?, string?> _write;
    private bool _loading;

    public ModelValueRow(string layer, string? value, string inherited, Func<string?, string?> write)
    {
        Layer = layer; Inherited = inherited; _write = write;
        _loading = true; _value = value ?? string.Empty; _loading = false;
    }

    /// <summary>"GE HealthCare (all models)", "Siemens Healthineers Ysio Max".</summary>
    public string Layer { get; }

    /// <summary>The value the layer gets when its own is empty (the watermark).</summary>
    public string Inherited { get; }

    /// <summary>The layer's own value; empty for none.</summary>
    [ObservableProperty] private string _value;

    /// <summary>Why the last value was not written; empty when written.</summary>
    [ObservableProperty] private string _problem = string.Empty;

    partial void OnValueChanged(string value)
    {
        if (_loading) return;
        Problem = _write(string.IsNullOrWhiteSpace(value) ? null : value.Trim()) ?? string.Empty;
    }
}

/// <summary>
/// The Properties panel of one studio cell (item 31): its name, id, value type, whether the tester enters it or it is fixed, its value,
/// unit, decimals, tolerance, the column's formula or choice items, and its make and model values. Every setter writes through
/// <see cref="PageStudioViewModel.Edit"/>.
/// </summary>
public sealed partial class CellPropertiesViewModel : ObservableObject
{
    public const string ReadingKind = "Number (reading)";
    public const string CalculatedKind = "Calculated";
    public const string ChoiceKind = "Choice";
    public const string TextKind = "Text";
    public const string EntrySource = "The tester enters it";
    public const string FixedSource = "Fixed value";
    public const string PercentUnit = "%";
    public const string AbsoluteUnit = "in the cell's unit";

    private readonly PageStudioViewModel _studio;
    private readonly StudioCellViewModel _cell;

    public CellPropertiesViewModel(PageStudioViewModel studio, StudioCellViewModel cell)
    {
        _studio = studio; _cell = cell;
        LoadModelRows();
    }

    public string Key => _cell.Key;
    public bool IsPageCell => _cell.IsPageCell;
    public bool IsTableCell => !_cell.IsPageCell;

    public IReadOnlyList<string> KindChoices { get; } = new[] { ReadingKind, CalculatedKind, ChoiceKind, TextKind };
    public IReadOnlyList<string> PageCellKindChoices { get; } = new[] { ReadingKind, CalculatedKind };
    public IReadOnlyList<string> SourceChoices { get; } = new[] { EntrySource, FixedSource };
    public IReadOnlyList<string> ToleranceUnits { get; } = new[] { PercentUnit, AbsoluteUnit };

    private SuitePage? Page => _studio.Page;
    private PageTable? Table => Page?.Tables.FirstOrDefault(t => t.Id == _cell.TableId);
    private PageColumn? Column => Table?.Columns.FirstOrDefault(c => c.Id == _cell.ColumnId);
    private PageTableCell? Settings => Table is { } t && _cell.ColumnId is { } c ? PageGrid.Settings(t, c, _cell.Row) : null;
    private PageCell? PageCell => Page?.Cells.FirstOrDefault(c => c.Id == _cell.PageCellId);

    private bool EditTable(Action<SuitePage, PageTable, PageColumn> change) =>
        _studio.Edit(fromPanel: true, change: p =>
        {
            var t = p.Tables.FirstOrDefault(x => x.Id == _cell.TableId);
            var c = t?.Columns.FirstOrDefault(x => x.Id == _cell.ColumnId);
            if (t is not null && c is not null) change(p, t, c);
        });

    private bool EditSettings(Action<PageTableCell, PageColumn> change) =>
        EditTable((p, t, c) => change(PageGrid.EnsureSettings(p, t, c.Id, _cell.Row), c));

    private bool EditPageCell(Action<PageCell> change) =>
        _studio.Edit(fromPanel: true, change: p => { if (p.Cells.FirstOrDefault(x => x.Id == _cell.PageCellId) is { } cell) change(cell); });

    /// <summary>The panel's title: the cell's name.</summary>
    public string Title => IsPageCell ? PageCell?.Label ?? _cell.PageCellId ?? string.Empty : Settings?.Label ?? Column?.Label ?? Column?.Id ?? string.Empty;

    /// <summary>"Station 2 · X-ray stations" or "Page cell".</summary>
    public string Where => IsPageCell ? "Page cell" : PageGrid.RowLabel(Table ?? new PageTable(), _cell.Row) + " · " + (Table?.Label ?? Table?.Id);

    /// <summary>True when the scope is a layer: ids, kinds and structure are changed in the base suite.</summary>
    public bool IsLayer => _studio.IsLayer;
    public bool CanEditStructure => !_studio.IsLayer;

    // ---------------------------------------------------------------- name and id

    /// <summary>The cell's own name; empty shows the column's (<see cref="NameWatermark"/>).</summary>
    public string Name
    {
        get => IsPageCell ? PageCell?.Label ?? string.Empty : Settings?.Label ?? string.Empty;
        set
        {
            var text = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (IsPageCell) EditPageCell(c => c.Label = text);
            else if (text is null && Settings is null) return;
            else EditSettings((s, c) => s.Label = text == c.Label ? null : text);
            OnPropertyChanged(nameof(Title));
        }
    }

    public string NameWatermark => IsPageCell ? PageCell?.Id ?? string.Empty : Column?.Label ?? Column?.Id ?? string.Empty;

    /// <summary>The cell id (unique on the page). A table cell without one shows its address as the watermark; typing an id makes one.</summary>
    public string Id
    {
        get => IsPageCell ? PageCell?.Id ?? string.Empty : Settings?.Id ?? string.Empty;
        set
        {
            if (IsPageCell) return;
            var text = value?.Trim() ?? string.Empty;
            if (text.Length == 0 || text == Settings?.Id) { IdProblem = string.Empty; return; }
            if (!PageGrid.IsValidId(text)) { IdProblem = "An id starts with a letter, then letters, digits or _."; return; }
            if (Page is { } page && PageGrid.IdsOf(page).Any(i => string.Equals(i, text, StringComparison.OrdinalIgnoreCase) && i != Settings?.Id))
            { IdProblem = "Another item on this page has the id " + text + "."; return; }
            IdProblem = string.Empty;
            EditSettings((s, _) => s.Id = text);
        }
    }

    public string IdWatermark => IsPageCell ? string.Empty : (Table?.Id ?? string.Empty) + "." + _cell.ColumnId + "." + _cell.Row.ToString(CultureInfo.InvariantCulture);

    /// <summary>The page cell id cannot change here (formulas name it); a table cell's can, in the base suite.</summary>
    public bool CanEditId => IsTableCell && CanEditStructure;

    [ObservableProperty] private string _idProblem = string.Empty;

    /// <summary>The formula reference of the cell.</summary>
    public string Reference => Page is null ? string.Empty
        : IsPageCell ? "{data." + Page.Id + "." + _cell.PageCellId + "}"
        : "{data." + Page.Id + "." + _cell.TableId + "." + _cell.ColumnId + "." + _cell.Row.ToString(CultureInfo.InvariantCulture) + "}";

    // ---------------------------------------------------------------- kind and source

    /// <summary>The value type. A table cell's is its column's (every row of the column has it).</summary>
    public string Kind
    {
        get => KindLabel(IsPageCell ? PageCell?.Kind : Column?.Kind);
        set
        {
            var kind = value switch { CalculatedKind => PageColumn.Calculated, ChoiceKind => PageColumn.Choice, TextKind => PageColumn.Text, _ => PageColumn.Reading };
            if (kind == (IsPageCell ? PageCell?.Kind : Column?.Kind)) return;
            if (IsPageCell) EditPageCell(c => { c.Kind = kind; c.Formula = kind == PageColumn.Calculated ? c.Formula ?? "0" : null; c.Decimals = kind == PageColumn.Calculated ? c.Decimals ?? 1 : null; c.Demo = null; });
            else EditTable((_, t, c) => SetKind(t, c, kind));
            NotifyAll();
        }
    }

    internal static string KindLabel(string? kind) => kind switch
    {
        PageColumn.Calculated => CalculatedKind, PageColumn.Choice => ChoiceKind, PageColumn.Text => TextKind, _ => ReadingKind
    };

    /// <summary>Changes a column's kind and clears what the new kind does not allow (S422).</summary>
    internal static void SetKind(PageTable table, PageColumn column, string kind)
    {
        column.Kind = kind;
        column.Defaults = null; column.Demo = null;
        column.Formula = kind == PageColumn.Calculated ? column.Formula ?? "0" : null;
        column.Decimals = kind == PageColumn.Calculated ? column.Decimals ?? 1 : null;
        column.Items = kind == PageColumn.Choice ? column.Items ?? new List<string> { "Pass", "Fail" } : null;
        if (kind is PageColumn.Choice or PageColumn.Text) { column.Unit = null; column.Symbol = null; }
        foreach (var s in table.Cells?.Where(s => s.Column == column.Id) ?? Enumerable.Empty<PageTableCell>())
        {
            s.Value = null; s.Source = null;
            if (kind is PageColumn.Choice or PageColumn.Text) { s.Unit = null; s.Decimals = null; s.Tolerance = null; }
        }
        if (kind != PageColumn.Reading && table.StatColumns is { } stats) { stats.Remove(column.Id); if (stats.Count == 0) table.StatColumns = null; }
        if (kind == PageColumn.Calculated) table.Import?.Columns?.Remove(column.Id);
    }

    public bool IsCalculated => (IsPageCell ? PageCell?.Kind : Column?.Kind) == PageColumn.Calculated;
    public bool IsChoice => !IsPageCell && Column?.Kind == PageColumn.Choice;
    public bool IsNumeric => (IsPageCell ? PageCell?.Kind : Column?.Kind) is PageColumn.Reading or PageColumn.Calculated or null;
    public bool HasSource => IsTableCell && !IsCalculated;
    public bool HasValue => IsTableCell && !IsCalculated;
    public bool HasTolerance => IsTableCell && IsNumeric;

    /// <summary>"How many rows share the column": the column's kind, formula and items are the same in each of them.</summary>
    public string SharedText
    {
        get
        {
            if (IsPageCell || Table is not { } t || Column is not { } c) return string.Empty;
            var rows = Enumerable.Range(1, PageRowRule.MaxRows(t)).Count(r => PageGrid.HasCell(t, c, r));
            return t.Rows.Mode != PageRows.Fixed ? "The value type and formula apply to every row of this column."
                : rows <= 1 ? "Only this row has a cell in this column." : $"The value type and formula apply to the {rows} rows that have this column.";
        }
    }

    /// <summary>Whether the tester enters the value or it is fixed in the suite.</summary>
    public string Source
    {
        get => Settings?.IsFixed == true ? FixedSource : EntrySource;
        set
        {
            var isFixed = value == FixedSource;
            if (isFixed == (Settings?.IsFixed == true)) return;
            EditSettings((s, _) => s.Source = isFixed ? PageTableCell.Fixed : null);
            NotifyAll();
        }
    }

    /// <summary>The label of the value box: "Fixed value" or "Starts at".</summary>
    public string ValueLabel => Settings?.IsFixed == true ? "Fixed value" : "Starts at (optional)";

    /// <summary>The fixed value or the value an entry cell starts with.</summary>
    public string Value
    {
        get => Table is { } t && Column is { } c ? PageGrid.ValueText(t, c, _cell.Row) ?? string.Empty : string.Empty;
        set
        {
            var text = value?.Trim() ?? string.Empty;
            if (Column is not { } column) return;
            JsonNode? node = null;
            if (text.Length > 0)
            {
                if (column.Kind == PageColumn.Reading)
                {
                    if (!TryNumber(text, out var n)) { ValueProblem = "Type a number."; return; }
                    node = JsonValue.Create(n);
                }
                else if (column.Kind == PageColumn.Choice)
                {
                    var pick = column.Items?.FirstOrDefault(i => string.Equals(i.Trim(), text, StringComparison.OrdinalIgnoreCase));
                    if (pick is null) { ValueProblem = "Pick one of: " + string.Join(", ", column.Items ?? new()) + "."; return; }
                    node = JsonValue.Create(pick);
                }
                else node = JsonValue.Create(text);
            }
            ValueProblem = string.Empty;
            EditSettings((s, c) =>
            {
                s.Value = node;
                if (c.Defaults is { } d && _cell.Row <= d.Count) { d[_cell.Row - 1] = null; if (d.All(v => v is null)) c.Defaults = null; }
            });
            LoadModelRows();
        }
    }

    [ObservableProperty] private string _valueProblem = string.Empty;

    // ---------------------------------------------------------------- unit and decimals

    public string Unit
    {
        get => IsPageCell ? PageCell?.Unit ?? string.Empty : Settings?.Unit ?? string.Empty;
        set
        {
            var text = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (IsPageCell) EditPageCell(c => c.Unit = text);
            else if (text is null && Settings is null) return;
            else EditSettings((s, c) => s.Unit = text == c.Unit ? null : text);
        }
    }

    public string UnitWatermark => IsPageCell ? string.Empty : Column?.Unit ?? string.Empty;

    public string Decimals
    {
        get => (IsPageCell ? PageCell?.Decimals : Settings?.Decimals)?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        set
        {
            int? n = null;
            if (!string.IsNullOrWhiteSpace(value))
            {
                if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var d) || d is < 0 or > 6) { DecimalsProblem = "0 to 6."; return; }
                n = d;
            }
            DecimalsProblem = string.Empty;
            if (IsPageCell) { if (IsCalculated) EditPageCell(c => c.Decimals = n ?? 1); return; }
            if (n is null && Settings is null) return;
            EditSettings((s, c) => s.Decimals = n == c.Decimals ? null : n);
        }
    }

    public string DecimalsWatermark => IsPageCell ? string.Empty : Column?.Decimals?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;

    [ObservableProperty] private string _decimalsProblem = string.Empty;

    /// <summary>Decimals apply to a calculated value (readings keep what was typed).</summary>
    public bool HasDecimals => IsNumeric;

    // ---------------------------------------------------------------- formula bar (option 8)

    /// <summary>"fx" for a calculated cell, "=" for a value: the formula bar's mark.</summary>
    public string FormulaBarMark => IsCalculated ? "fx" : "=";

    /// <summary>The formula bar: the formula of a calculated cell, else the cell's value (fixed or starting).</summary>
    public string FormulaBarText
    {
        get => IsCalculated ? Formula : HasValue ? Value : string.Empty;
        set
        {
            if (IsCalculated) Formula = value;
            else if (HasValue) Value = value;
            OnPropertyChanged(nameof(Formula)); OnPropertyChanged(nameof(Value));
        }
    }

    /// <summary>True when the formula bar can edit the cell (calculated, or a value cell of a table).</summary>
    public bool HasFormulaBar => IsCalculated || HasValue;

    // ---------------------------------------------------------------- formula and items (the column's)

    /// <summary>The formula of a calculated column or page cell.</summary>
    public string Formula
    {
        get => (IsPageCell ? PageCell?.Formula : Column?.Formula) ?? string.Empty;
        set
        {
            if (!IsCalculated) return;
            var text = string.IsNullOrWhiteSpace(value) ? "0" : value.Trim();
            if (IsPageCell) EditPageCell(c => c.Formula = text);
            else EditTable((_, _, c) => c.Formula = text);
        }
    }

    /// <summary>The choice items, comma-separated.</summary>
    public string Items
    {
        get => string.Join(", ", Column?.Items ?? new());
        set
        {
            if (!IsChoice) return;
            var items = (value ?? string.Empty).Split(',').Select(i => i.Trim()).Where(i => i.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (items.Count == 0) return;
            EditTable((_, _, c) => c.Items = items);
        }
    }

    // ---------------------------------------------------------------- tolerance

    public string ToleranceWithin
    {
        get => Settings?.Tolerance?.Within is { } w ? w.ToString("0.######", CultureInfo.CurrentCulture) : string.Empty;
        set => SetTolerance(value, (t, n) => t.Within = n);
    }

    public string ToleranceUnit
    {
        get => Settings?.Tolerance is { Percent: false, Within: not null } ? AbsoluteUnit : PercentUnit;
        set
        {
            if (Settings?.Tolerance is null) return;
            EditSettings((s, _) => { if (s.Tolerance is { } t) t.Percent = value != AbsoluteUnit; });
        }
    }

    /// <summary>The columns of the same row a ± tolerance can be taken of.</summary>
    public IReadOnlyList<string> ToleranceOfChoices => Table is { } t
        ? t.Columns.Where(c => c.Kind is PageColumn.Reading or PageColumn.Calculated && c.Id != _cell.ColumnId && PageGrid.HasCell(t, c, _cell.Row)).Select(c => c.Id).ToList()
        : Array.Empty<string>();

    public string? ToleranceOf
    {
        get => Settings?.Tolerance?.Of;
        set
        {
            if (string.IsNullOrEmpty(value) || value == Settings?.Tolerance?.Of) return;
            EditSettings((s, _) => { s.Tolerance ??= new PageTolerance { Percent = true }; s.Tolerance.Of = value; });
        }
    }

    public string ToleranceMin
    {
        get => Settings?.Tolerance?.Min is { } m ? m.ToString("0.######", CultureInfo.CurrentCulture) : string.Empty;
        set => SetTolerance(value, (t, n) => t.Min = n);
    }

    public string ToleranceMax
    {
        get => Settings?.Tolerance?.Max is { } m ? m.ToString("0.######", CultureInfo.CurrentCulture) : string.Empty;
        set => SetTolerance(value, (t, n) => t.Max = n);
    }

    [ObservableProperty] private string _toleranceProblem = string.Empty;

    /// <summary>"± 5 % of Set kVp"; empty when none.</summary>
    public string ToleranceText => Table is { } t ? PageGrid.ToleranceText(t, Settings?.Tolerance) : string.Empty;

    private void SetTolerance(string? text, Action<PageTolerance, double?> set)
    {
        double? n = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            if (!TryNumber(text.Trim(), out var d)) { ToleranceProblem = "Type a number."; return; }
            n = d;
        }
        ToleranceProblem = string.Empty;
        if (n is null && Settings?.Tolerance is null) return;
        EditSettings((s, _) =>
        {
            s.Tolerance ??= new PageTolerance { Percent = true };
            set(s.Tolerance, n);
            if (s.Tolerance.Within is not null && s.Tolerance.Of is null) s.Tolerance.Of = ToleranceOfChoices.FirstOrDefault();
            if (s.Tolerance is { Within: null, Min: null, Max: null }) s.Tolerance = null;
        });
        OnPropertyChanged(nameof(ToleranceText)); OnPropertyChanged(nameof(ToleranceOf));
    }

    // ---------------------------------------------------------------- make and model values

    /// <summary>The cell's value in each make and model layer (fixed and entry cells only).</summary>
    public ObservableCollection<ModelValueRow> ModelRows { get; } = new();

    public bool HasModelRows => ModelRows.Count > 0;

    private void LoadModelRows()
    {
        ModelRows.Clear();
        if (HasValue && _studio.ModelValues is { } values)
            foreach (var row in values.RowsFor(_studio, _cell)) ModelRows.Add(row);
        OnPropertyChanged(nameof(HasModelRows));
    }

    // ---------------------------------------------------------------- commands

    /// <summary>Drops the cell's own settings: it follows its column again.</summary>
    [RelayCommand]
    private void ClearSettings()
    {
        if (Settings is null) return;
        EditTable((_, t, c) => PageGrid.ClearSettings(t, c.Id, _cell.Row));
        NotifyAll();
    }

    /// <summary>Reads every field again after an edit elsewhere (the grid was rebuilt).</summary>
    public void Refresh() => NotifyAll();

    private void NotifyAll()
    {
        OnPropertyChanged(string.Empty);
        LoadModelRows();
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && double.IsFinite(value)
        || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
