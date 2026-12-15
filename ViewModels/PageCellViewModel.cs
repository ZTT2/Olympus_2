using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

public partial class PageCellViewModel : ViewModelBase, Olympus_2.Services.IReadingEntrySource
{
    private readonly Func<string?> _read;
    private readonly Action<string?> _write;
    private readonly Func<bool> _readOnly;
    public PageCellViewModel(string key, string label, string kind, string? unit, IReadOnlyList<string>? items,
        Func<string?> read, Action<string?> write, Func<bool> readOnly)
    {
        Key = key; Label = label; Kind = kind; Unit = unit ?? string.Empty;
        Items = items ?? Array.Empty<string>(); _read = read; _write = write; _readOnly = readOnly;
    }
    public string Key { get; }
    public string Label { get; }
    public string Kind { get; }
    public string Unit { get; }
    string? Olympus_2.Services.IReadingEntrySource.EntryUnit => Unit.Length == 0 ? null : Unit;
    double? Olympus_2.Services.IReadingEntrySource.EntryPrevious => null;
    public IReadOnlyList<string> Items { get; }
    public bool IsReading => Kind == PageColumn.Reading;
    public bool IsChoice => Kind == PageColumn.Choice;
    public bool IsText => Kind == PageColumn.Text;
    public bool IsCalculated => Kind == PageColumn.Calculated;

    /// <summary>A jagged row's missing cell (schema 6): drawn as an empty gap, never entered.</summary>
    public bool IsAbsent { get; init; }

    /// <summary>A fixed value set in the suite (schema 6): shown, never entered or stored.</summary>
    public bool IsFixed { get; init; }

    /// <summary>True for a cell the tester sees (not a missing cell).</summary>
    public bool IsPresent => !IsAbsent;

    public bool IsReadOnly => _readOnly() || IsCalculated || IsAbsent || IsFixed;
    public bool CanEdit => !IsReadOnly;
    public bool NotInList => IsChoice && !string.IsNullOrEmpty(_read()) && !Items.ContainsOrdinal(_read()!);
    public string ChoiceNotice => NotInList ? "not in list" : string.Empty;
    public string ChoiceItems => string.Join(", ", Items);
    public string? SelectedChoice
    {
        get => NotInList ? null : _read();
        set { if (value is not null) Text = value; }
    }
    public string? Text
    {
        get => IsCalculated ? CalculatedText : Draft ?? _read();
        set { if (!IsReadOnly) _write(value); Refresh(); }
    }
    [ObservableProperty] private string? _draft;
    [ObservableProperty] private bool _ambiguous;
    [ObservableProperty] private string _error = string.Empty;
    [ObservableProperty] private string _calculatedText = string.Empty;
    public bool HasError => Error.Length > 0;
    public bool HasDraft => Draft is not null;
    partial void OnDraftChanged(string? value) { OnPropertyChanged(nameof(Text)); OnPropertyChanged(nameof(HasDraft)); }
    partial void OnErrorChanged(string value) => OnPropertyChanged(nameof(HasError));
    partial void OnCalculatedTextChanged(string value) => OnPropertyChanged(nameof(Text));
    public void Leave() { Draft = null; Refresh(); }
    public void Clear() { if (!IsReadOnly) { Draft = null; _write(null); Refresh(); } }
    public void Pick(string prefix)
    {
        foreach (var item in Items)
            if (item.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { Text = item; return; }
    }
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Text)); OnPropertyChanged(nameof(NotInList)); OnPropertyChanged(nameof(ChoiceNotice));
        OnPropertyChanged(nameof(SelectedChoice));
        OnPropertyChanged(nameof(IsReadOnly)); OnPropertyChanged(nameof(CanEdit));
    }
    internal void Show(CellSlot slot, int decimals)
    {
        Error = slot.Error is { } e ? e.Code + ": " + e.Message : string.Empty;
        CalculatedText = slot.Error is { } error ? error.Code : slot.Value is { } v
            ? v.IsBoolean ? (v.Boolean ? "Yes" : "No") : v.IsText ? v.Text : Models.Testing.TestFormat.Number(v.Number, decimals) : string.Empty;
    }
}

internal static class PageChoiceItems
{
    internal static bool ContainsOrdinal(this IReadOnlyList<string> items, string value)
    {
        foreach (var item in items) if (string.Equals(item, value, StringComparison.Ordinal)) return true;
        return false;
    }
}
