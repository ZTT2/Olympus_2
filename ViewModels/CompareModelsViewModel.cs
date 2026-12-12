using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Comparison;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A reference model offered in Compare Models, with its tick.</summary>
public sealed partial class CompareModelChoice : ObservableObject
{
    private readonly Action _changed;

    public CompareModelChoice(ReferenceModel model, bool isChecked, Action changed)
    {
        Model = model;
        _isChecked = isChecked;
        _changed = changed;
    }

    public ReferenceModel Model { get; }
    public string Name => Model.DisplayName;

    [ObservableProperty] private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _changed();
}

/// <summary>
/// Compare Models (RES.02): reference models of one modality side by side in the shared compare table (block #5), with Differences
/// only. Starts with the chosen model and the others of its product line (or its manufacturer); the list on the left adds or
/// removes models, at most <see cref="MaxModels"/>.
/// </summary>
public sealed partial class CompareModelsViewModel : ViewModelBase
{
    public const int MaxModels = 6;
    private readonly DialogManager _dialog;
    private bool _building;

    public CompareModelsViewModel(DialogManager dialog, ReferenceModel first, IReadOnlyList<ReferenceModel> models)
    {
        _dialog = dialog;
        var start = StartingSet(first, models);
        _building = true;
        Choices = models.OrderBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new CompareModelChoice(m, start.Contains(m), Rebuild)).ToList();
        _building = false;
        Rebuild();
    }

    public string DialogTitle => "Compare Models";
    public string Subtitle => "Reference models side by side. A shaded value differs from the first model's. Tick models on the left to add them.";

    public IReadOnlyList<CompareModelChoice> Choices { get; }

    [ObservableProperty] private CompareTableViewModel _table = new(Array.Empty<CompareItem>(), Array.Empty<CompareField>());

    [ObservableProperty] private string? _limitMessage;

    /// <summary>The model and the others of its product line, else of its manufacturer, at most <see cref="MaxModels"/>.</summary>
    public static List<ReferenceModel> StartingSet(ReferenceModel first, IReadOnlyList<ReferenceModel> models)
    {
        var line = ProductLines.Of(first.Make, first.Model);
        var brand = ProductLines.Manufacturer(first.Make);
        var same = models.Where(m => !ReferenceEquals(m, first) && line.Length > 0 &&
                                     string.Equals(ProductLines.Of(m.Make, m.Model), line, StringComparison.OrdinalIgnoreCase)).ToList();
        if (same.Count == 0)
            same = models.Where(m => !ReferenceEquals(m, first) &&
                                     string.Equals(ProductLines.Manufacturer(m.Make), brand, StringComparison.OrdinalIgnoreCase)).ToList();
        return new[] { first }.Concat(same.OrderBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase)).Take(MaxModels).ToList();
    }

    /// <summary>The compare table's columns and rows: the modality's fields with a value in at least one model, by section.</summary>
    public static (IReadOnlyList<CompareItem> Items, IReadOnlyList<CompareField> Fields) Build(IReadOnlyList<ReferenceModel> models)
    {
        var fields = new List<CompareField> { new("UnitType", "Unit type", "Details") };
        foreach (var field in models.SelectMany(m => ReferenceModelSchema.FieldsFor(m.Modality, m.UnitType)).DistinctBy(f => f.Key))
            if (models.Any(m => !string.IsNullOrWhiteSpace(m[field.Key])))
                fields.Add(new CompareField(field.Key, string.IsNullOrWhiteSpace(field.Unit) ? field.Label : $"{field.Label} ({field.Unit})", field.Section));
        var items = models.Select(m =>
        {
            var values = fields.ToDictionary(f => f.Key, f => f.Key == "UnitType" ? m.UnitType ?? m.Modality : m[f.Key]);
            return new CompareItem(m.DisplayName, values);
        }).ToList();
        return (items, fields);
    }

    private void Rebuild()
    {
        if (_building) return;
        var picked = Choices.Where(c => c.IsChecked).Select(c => c.Model).ToList();
        LimitMessage = picked.Count > MaxModels ? $"Showing the first {MaxModels} ticked models." : null;
        var (items, fields) = Build(picked.Take(MaxModels).ToList());
        var differencesOnly = Table.OnlyDifferences;
        Table = new CompareTableViewModel(items, fields) { OnlyDifferences = differencesOnly };
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
