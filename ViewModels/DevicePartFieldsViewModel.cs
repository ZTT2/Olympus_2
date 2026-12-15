using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>One make's row: the DICOM fields its images name the detector and the X-ray tube in.</summary>
public sealed partial class DevicePartFieldsRow : ObservableObject
{
    private string _savedDetector, _savedTube;

    public DevicePartFieldsRow(string make, MakePartTags tags)
    {
        Make = make;
        _savedDetector = tags.Detector ?? "";
        _savedTube = tags.Tube ?? "";
        _detector = _savedDetector;
        _tube = _savedTube;
    }

    public string Make { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChanged))] private string _detector;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChanged))] private string _tube;

    public bool IsChanged => (Detector ?? "") != _savedDetector || (Tube ?? "") != _savedTube;

    internal void Saved()
    {
        _savedDetector = Detector = DevicePartTags.Normalise(Detector) ?? "";
        _savedTube = Tube = DevicePartTags.Normalise(Tube) ?? "";
        OnPropertyChanged(nameof(IsChanged));
    }
}

/// <summary>Administration › Practice › Detector and Tube Fields (Q13): per make, where its images name the part serials.</summary>
public sealed partial class DevicePartFieldsViewModel : ViewModelBase
{
    public BulkObservableCollection<DevicePartFieldsRow> Rows { get; } = new();

    public bool HasNoRows => Rows.Count == 0;

    [ObservableProperty] private string? _message;

    /// <summary>One row per make of the practice's units, plus the makes already set.</summary>
    internal void Show(IEnumerable<Units> units, IReadOnlyDictionary<string, MakePartTags> stored)
    {
        Rows.ReplaceAll(units.Where(u => !u.IsRetired).Select(u => u.Make?.Trim()).OfType<string>().Where(m => m.Length > 0).Concat(stored.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new DevicePartFieldsRow(m, stored.TryGetValue(m, out var tags) ? tags : new MakePartTags(null, null))));
        Message = null;
        OnPropertyChanged(nameof(HasNoRows));
    }

    [RelayCommand]
    private void Save(DevicePartFieldsRow? row)
    {
        if (row is null) return;
        Message = Attempt(() => DevicePartTags.Save(row.Make, row.Detector, row.Tube), "The fields could not be saved.");
        if (Message is not null) return;
        row.Saved();
        Message = $"Saved for {row.Make}. Images saved from now on are read this way.";
    }
}
