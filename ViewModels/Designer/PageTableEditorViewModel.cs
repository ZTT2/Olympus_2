using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;

/// <summary>
/// The editor of one table of an input page: columns (add, remove, move), fixed row labels, the start and maximum rows of an open table,
/// the <c>statColumns</c> ticks and the meter file mapping. It edits the <see cref="PageTable"/> of its page directly and tells the page editor
/// after each change. No Avalonia type.
/// </summary>
public partial class PageTableEditorViewModel : ViewModelBase
{
    private readonly PageEditorViewModel _owner;

    internal PageTableEditorViewModel(PageTable model, PageEditorViewModel owner)
    {
        Model = model; _owner = owner;
        foreach (var column in model.Columns) Columns.Add(MakeColumn(column));
        foreach (var label in model.Rows.Labels ?? new List<string>()) RowLabels.Add(label);
    }

    /// <summary>The table being edited (the object inside the page).</summary>
    public PageTable Model { get; }
    public string Id => Model.Id;
    public bool IsOpen => Model.Rows.Mode == PageRows.Open;
    public bool IsReadOnly => _owner.IsReadOnly;
    /// <summary>True when a published version has this table, so its id cannot change.</summary>
    public bool IsIdLocked => _owner.IsLocked(Model.Id, null);

    /// <summary>The label shown to people; it can change at any time.</summary>
    public string Label
    {
        get => Model.Label ?? Model.Id;
        set
        {
            if (IsReadOnly || Label == value) return;
            Model.Label = value; OnPropertyChanged(); _owner.Edited();
        }
    }

    public ObservableCollection<PageColumnEditorViewModel> Columns { get; } = new();
    public ObservableCollection<string> RowLabels { get; } = new();

    /// <summary>Rows shown at first in an open table (3 when not set). Ignored on a fixed table.</summary>
    public int Start
    {
        get => Model.Rows.Start ?? 3;
        set
        {
            if (!IsOpen || IsReadOnly) return;
            var next = Math.Clamp(value, 1, Math.Min(20, MaxRows));
            if (next == Start) return;
            Model.Rows.Start = next; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>Most rows an open table can have (50 when not set). Ignored on a fixed table.</summary>
    public int MaxRows
    {
        get => Model.Rows.MaxRows ?? 50;
        set
        {
            if (!IsOpen || IsReadOnly) return;
            var next = Math.Clamp(value, Math.Max(1, Start), 100);
            if (next == MaxRows) return;
            Model.Rows.MaxRows = next; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>The name of the row header in an open table; null for none.</summary>
    public string? RowHeader
    {
        get => Model.RowLabel;
        set
        {
            if (!IsOpen || IsReadOnly) return;
            var next = string.IsNullOrWhiteSpace(value) ? null : value;
            if (next == Model.RowLabel) return;
            Model.RowLabel = next; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>The meter file mapping of the table (header names per column, row header, skip rows, decimal).</summary>
    public PageImport? ImportMapping
    {
        get => Model.Import;
        set
        {
            if (IsReadOnly || ReferenceEquals(Model.Import, value)) return;
            Model.Import = value; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>The ids of the columns that statistics are computed for; null means every reading column.</summary>
    public IReadOnlyList<string>? StatColumns => Model.StatColumns;

    /// <summary>True when the column kind takes a formula (calculated columns only).</summary>
    public static bool OffersFormula(string kind) => kind == PageColumn.Calculated;

    /// <summary>True when the column exists and takes a formula.</summary>
    public bool ColumnOffersFormula(string columnId) => Find(columnId) is { } column && OffersFormula(column.Kind);

    /// <summary>Writes the formula of a calculated column. Refused (false) for any other kind.</summary>
    public bool SetFormula(string columnId, string? formula)
    {
        if (IsReadOnly || Find(columnId) is not { } column || !OffersFormula(column.Kind)) return false;
        column.Formula = formula ?? string.Empty;
        Columns[Model.Columns.IndexOf(column)].Formula = column.Formula;
        _owner.Edited();
        return true;
    }

    /// <summary>Adds a column of the given kind (set at creation only) at the end and returns its editor.</summary>
    public PageColumnEditorViewModel? AddColumn(string kind = PageColumn.Reading)
    {
        if (IsReadOnly || kind is not (PageColumn.Reading or PageColumn.Calculated or PageColumn.Choice or PageColumn.Text)) return null;
        var column = new PageColumn { Id = TestPageCopier.Unique("column", Model.Columns.Select(c => c.Id)), Kind = kind };
        column.Label = "Column " + (Model.Columns.Count + 1);
        if (kind == PageColumn.Calculated) column.Formula = string.Empty;
        if (kind == PageColumn.Choice) column.Items = new List<string> { "Yes", "No" };
        Model.Columns.Add(column);
        var editor = MakeColumn(column);
        Columns.Add(editor);
        _owner.Edited();
        return editor;
    }

    /// <summary>Removes a column and its mentions in <c>statColumns</c> and the meter file mapping.</summary>
    public bool RemoveColumn(string columnId)
    {
        if (IsReadOnly || Find(columnId) is not { } column) return false;
        var index = Model.Columns.IndexOf(column);
        Model.Columns.RemoveAt(index); Columns.RemoveAt(index);
        if (Model.StatColumns is { } stats)
        {
            stats.RemoveAll(id => string.Equals(id, columnId, StringComparison.Ordinal));
            if (stats.Count == 0) Model.StatColumns = null;
        }
        Model.Import?.Columns?.Remove(columnId);
        _owner.Edited();
        return true;
    }

    /// <summary>Moves a column to the position <paramref name="index"/> (0-based, in the list after the move). False when nothing moved.</summary>
    public bool MoveColumn(string tableId, string columnId, int index)
    {
        if (IsReadOnly || tableId != Model.Id || Find(columnId) is not { } column) return false;
        var from = Model.Columns.IndexOf(column);
        var to = Math.Clamp(index, 0, Model.Columns.Count - 1);
        if (from == to) return false;
        Model.Columns.RemoveAt(from); Model.Columns.Insert(to, column);
        Columns.Move(from, to);
        _owner.Edited();
        return true;
    }

    /// <summary>Ticks or unticks a reading column for statistics. Only reading columns can be ticked (false otherwise).</summary>
    public bool SetStatTick(string columnId, bool ticked)
    {
        if (IsReadOnly || Find(columnId) is not { Kind: PageColumn.Reading } column) return false;
        var reading = Model.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToList();
        var stats = (Model.StatColumns ?? reading).ToList();
        if (ticked && !stats.Contains(column.Id)) stats.Add(column.Id);
        if (!ticked) stats.Remove(column.Id);
        if (stats.Count == 0) return false;   // at least one column stays ticked (S415)
        stats = reading.Where(stats.Contains).ToList();
        Model.StatColumns = stats.Count == reading.Count ? null : stats;   // null means every reading column
        foreach (var editor in Columns.Zip(Model.Columns)) editor.First.StatTick = editor.Second.Kind == PageColumn.Reading && IsTicked(editor.Second.Id);
        OnPropertyChanged(nameof(StatColumns));
        _owner.Edited();
        return true;
    }

    /// <summary>Adds a fixed row label at the end. Each column that has defaults gets an empty entry for the new row.</summary>
    public bool AddRowLabel(string label)
    {
        if (IsReadOnly || IsOpen || string.IsNullOrWhiteSpace(label)) return false;
        Model.Rows.Labels ??= new List<string>();
        Model.Rows.Labels.Add(label); RowLabels.Add(label);
        foreach (var column in Model.Columns) column.Defaults?.Add(null);
        _owner.Edited();
        return true;
    }

    /// <summary>Removes the fixed row label at <paramref name="index"/> and the matching default and demo entry of each column. The last label stays.</summary>
    public bool RemoveRowLabel(int index)
    {
        if (IsReadOnly || IsOpen || Model.Rows.Labels is not { } labels || labels.Count <= 1 || index < 0 || index >= labels.Count) return false;
        labels.RemoveAt(index); RowLabels.RemoveAt(index);
        foreach (var column in Model.Columns)
        {
            if (column.Defaults is { } defaults && index < defaults.Count) defaults.RemoveAt(index);
            if (column.Demo is { } demo && index < demo.Count) demo.RemoveAt(index);
        }
        _owner.Edited();
        return true;
    }

    /// <summary>Changes the text of a fixed row label (allowed at any time; rows are stored by position).</summary>
    public bool SetRowLabel(int index, string label)
    {
        if (IsReadOnly || IsOpen || Model.Rows.Labels is not { } labels || index < 0 || index >= labels.Count || string.IsNullOrWhiteSpace(label)) return false;
        if (labels[index] == label) return false;
        labels[index] = label; RowLabels[index] = label;
        _owner.Edited();
        return true;
    }

    /// <summary>Moves a fixed row label (and the default and demo entries of every column with it) to <paramref name="to"/>.</summary>
    public bool MoveRowLabel(int from, int to)
    {
        if (IsReadOnly || IsOpen || Model.Rows.Labels is not { } labels || from < 0 || from >= labels.Count) return false;
        to = Math.Clamp(to, 0, labels.Count - 1);
        if (from == to) return false;
        void Move(List<JsonNode?>? list)
        {
            if (list is null || from >= list.Count) return;
            var item = list[from]; list.RemoveAt(from); list.Insert(Math.Min(to, list.Count), item);
        }
        var label = labels[from]; labels.RemoveAt(from); labels.Insert(to, label); RowLabels.Move(from, to);
        foreach (var column in Model.Columns) { Move(column.Defaults); Move(column.Demo); }
        _owner.Edited();
        return true;
    }

    /// <summary>Updates the mirror of a column after an id or label rename done by the page editor.</summary>
    internal void Refresh()
    {
        for (var i = 0; i < Columns.Count && i < Model.Columns.Count; i++)
        {
            Columns[i].Label = Model.Columns[i].Label ?? Model.Columns[i].Id;
            Columns[i].StatTick = Model.Columns[i].Kind == PageColumn.Reading && IsTicked(Model.Columns[i].Id);
        }
        OnPropertyChanged(nameof(Id)); OnPropertyChanged(nameof(Label)); OnPropertyChanged(nameof(StatColumns));
    }

    private PageColumn? Find(string columnId) => Model.Columns.FirstOrDefault(c => c.Id == columnId);
    private bool IsTicked(string columnId) => Model.StatColumns is null || Model.StatColumns.Contains(columnId);

    // The column editor writes straight into the model column; a locked id (a published version has it) is given as its published column.
    private PageColumnEditorViewModel MakeColumn(PageColumn column) =>
        new(column, Model, _owner.Page, publishedColumn: _owner.IsLocked(Model.Id, column.Id) ? column : null, changed: _owner.Edited);
}
