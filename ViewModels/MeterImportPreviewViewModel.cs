using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public sealed record ColumnChoice(string? Id, string Label);

public partial class MeterImportMappingRow : ObservableObject
{
    private readonly Action _changed;
    public MeterImportMappingRow(FileColumnMap mapping, IReadOnlyList<ColumnChoice> choices, Action changed)
    {
        FileIndex = mapping.FileIndex; Header = mapping.Header; Choices = choices; _changed = changed;
        _selected = choices.FirstOrDefault(c => c.Id == mapping.ColumnId) ?? choices[0];
    }
    public int FileIndex { get; }
    public string Header { get; }
    public IReadOnlyList<ColumnChoice> Choices { get; }
    [ObservableProperty] private ColumnChoice? _selected;
    partial void OnSelectedChanged(ColumnChoice? value) => _changed();
}

public partial class MeterImportChangeRow : ObservableObject
{
    private readonly Action _changed;
    public MeterImportChangeRow(int index, PlannedChange change, string column, Action changed)
    { Index = index; Change = change; Column = column; _isTicked = change.Ticked; _changed = changed; }
    public int Index { get; }
    public PlannedChange Change { get; }
    public string Row => Change.Label;
    public string Column { get; }
    public string Old => Change.Old ?? string.Empty;
    public string New => Change.New;
    public string Cue => Change.IsDefault ? "default" : "entered value";
    public bool Ambiguous => Change.Ambiguous;
    [ObservableProperty] private bool _isTicked;
    partial void OnIsTickedChanged(bool value) => _changed();
}

public partial class MeterImportPreviewViewModel : ViewModelBase
{
    private readonly string _text;
    private readonly PageTable _table;
    private readonly TableCells _current;
    private readonly CultureInfo _culture;
    private readonly char _delimiter;
    private TableImportPlan _plan = new(Array.Empty<PlannedChange>(), 0, 0, 0, Array.Empty<string>());
    internal DialogManager? Dialog { get; set; }
    public MeterImportPreviewViewModel(string text, PageTable table, TableCells current, CultureInfo? culture = null, DialogManager? dialog = null)
    {
        _text = text; _table = table; _current = current; _culture = culture ?? CultureInfo.CurrentCulture; Dialog = dialog;
        var parsed = MeterImport.ParseTable(text, table, table.Import, _culture);
        var choices = new List<ColumnChoice> { new(null, "Ignore") };
        if (table.Rows.Mode == PageRows.Fixed) choices.Add(new(MeterImport.RowLabelColumn, table.RowLabel ?? "Row"));
        choices.AddRange(table.Columns.Where(c => c.Kind != PageColumn.Calculated).Select(c => new ColumnChoice(c.Id, c.Label ?? c.Id)));
        _delimiter = parsed.Mapping.Delimiter;
        foreach (var mapping in parsed.Mapping.Columns) Mappings.Add(new MeterImportMappingRow(mapping, choices, Replan));
        Replan();
    }
    public ObservableCollection<MeterImportMappingRow> Mappings { get; } = new();
    public BulkObservableCollection<MeterImportChangeRow> Changes { get; } = new();
    public IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();
    public int NewCount => _plan.NewCount;
    public int ReplaceCount => Changes.Count(c => c.IsTicked);
    public int DroppedRows => _plan.DroppedRows;
    public string DroppedNote => string.Join("; ", _plan.Notes);
    public bool HasChanges => Changes.Count > 0;
    public string ApplyText => $"Apply: {NewCount} new values, {ReplaceCount} replaced";
    public IReadOnlyList<CellWrite>? Result { get; private set; }
    public int LeftUnticked { get; private set; }
    private void Replan()
    {
        var selected = Changes.ToDictionary(c => (c.Change.Row, c.Change.ColumnId, c.Change.New), c => c.IsTicked);
        var mapping = new TableImportMapping(Mappings.Select(m => new FileColumnMap(m.FileIndex, m.Header, m.Selected?.Id)).ToList(), _delimiter);
        var parsed = MeterImport.ParseTable(_text, _table, _table.Import, _culture, mapping);
        _plan = MeterImport.ApplyToTable(parsed, _table, _current);
        Warnings = parsed.Warnings;
        var rows = new List<MeterImportChangeRow>();
        for (var i = 0; i < _plan.Changes.Count; i++)
        {
            var change = _plan.Changes[i];
            if (!change.IsListed) continue;
            var row = new MeterImportChangeRow(i, change, _table.Columns.First(c => c.Id == change.ColumnId).Label ?? change.ColumnId, Changed);
            if (selected.TryGetValue((change.Row, change.ColumnId, change.New), out var ticked)) row.IsTicked = ticked;
            rows.Add(row);
        }
        Changes.ReplaceAll(rows);
        OnPropertyChanged(nameof(Warnings)); OnPropertyChanged(nameof(DroppedNote)); OnPropertyChanged(nameof(DroppedRows));
        OnPropertyChanged(nameof(HasChanges)); Changed();
    }
    private void Changed()
    { OnPropertyChanged(nameof(NewCount)); OnPropertyChanged(nameof(ReplaceCount)); OnPropertyChanged(nameof(ApplyText)); }
    [RelayCommand] private void SelectAll() { foreach (var row in Changes) row.IsTicked = true; }
    [RelayCommand] private void SelectNone() { foreach (var row in Changes) row.IsTicked = false; }
    [RelayCommand] private void SortByColumn()
    {
        var sorted = Changes.OrderBy(c => c.Column, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Change.Row).ToList();
        Changes.ReplaceAll(sorted);
    }
    [RelayCommand] private void Apply()
    {
        var application = MeterImport.Apply(_plan, Changes.Where(c => c.IsTicked).Select(c => c.Index).ToHashSet());
        Result = application.Writes; LeftUnticked = application.LeftUnticked;
        Dialog?.Close(this, new CloseDialogOptions { Success = true });
    }
    [RelayCommand] private void Cancel()
    {
        Result = null;
        Dialog?.Close(this, new CloseDialogOptions { Success = false });
    }
}
