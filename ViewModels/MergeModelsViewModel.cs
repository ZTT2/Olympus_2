using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One model of a duplicate group, with its Keep choice.</summary>
public sealed partial class DuplicateEntry(ReferenceModel model, int units, string group, bool keep) : ObservableObject
{
    public ReferenceModel Model { get; } = model;
    public string Name => Model.DisplayName;
    public string Detail => $"{Model.UnitType ?? Model.Modality} · {units.Plural("unit")} · {Model.Values.Count(v => !string.IsNullOrWhiteSpace(v.Value)).Plural("value")} filled";
    public string GroupName { get; } = group;
    [ObservableProperty] private bool _keep = keep;
}

/// <summary>A group of duplicate reference models: which one to keep, Merge, and its two-step confirmation.</summary>
public sealed partial class DuplicateGroup : ObservableObject
{
    private readonly Func<DuplicateGroup, bool> _merge;

    public DuplicateGroup(IReadOnlyList<DuplicateEntry> entries, Func<DuplicateGroup, bool> merge)
    {
        Entries = entries;
        _merge = merge;
    }

    public IReadOnlyList<DuplicateEntry> Entries { get; }

    public string Title => string.Join(" · ", Entries.Select(e => e.Name));

    public DuplicateEntry Kept => Entries.FirstOrDefault(e => e.Keep) ?? Entries[0];

    public IEnumerable<DuplicateEntry> Merged => Entries.Where(e => !ReferenceEquals(e, Kept));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmText))]
    private bool _isConfirming;

    [ObservableProperty] private bool _isMerged;

    public string ConfirmText =>
        $"Merge {Merged.Count().Plural("model")} into {Kept.Name}? Their units, software versions and notes move to it, its empty fields take " +
        "their values, and they are deleted. This can't be undone.";

    [RelayCommand]
    private void Merge() => IsConfirming = true;

    [RelayCommand]
    private void CancelMerge() => IsConfirming = false;

    [RelayCommand]
    private void ConfirmMerge()
    {
        IsConfirming = false;
        IsMerged = _merge(this);
    }
}

/// <summary>
/// Find Duplicates (RES.08): the reference models of one tab that differ only by spelling or make alias, grouped; for each group the
/// user picks the entry to keep and merges the others into it (<see cref="ReferenceDataManager.MergeModels"/>), so fleet statistics
/// stop splitting.
/// </summary>
public sealed partial class MergeModelsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Func<int, IReadOnlyCollection<int>, ModelMergeResult> _mergeModels;

    public MergeModelsViewModel(DialogManager dialog, string modality, IReadOnlyList<ReferenceModel> models, Func<ReferenceModel, int> unitsOf,
        Func<int, IReadOnlyCollection<int>, ModelMergeResult>? mergeModels = null)
    {
        _dialog = dialog;
        _mergeModels = mergeModels ?? ReferenceDataManager.MergeModels;
        Modality = modality;
        var index = 0;
        foreach (var group in ReferenceModelDuplicates.Find(models, unitsOf))
        {
            var name = $"Keep{modality}{index++}";
            Groups.Add(new DuplicateGroup(group.Select((m, i) => new DuplicateEntry(m, unitsOf(m), name, i == 0)).ToList(), Merge));
        }
    }

    public string Modality { get; }

    public string DialogTitle => "Find Duplicates";

    public string Subtitle => $"{Modality} reference models whose make is the same manufacturer and whose model names differ only by spelling. " +
                              "Pick the entry to keep in each group, then Merge.";

    public ObservableCollection<DuplicateGroup> Groups { get; } = new();

    public bool HasGroups => Groups.Count > 0;

    public string EmptyText => "No duplicates found on this tab.";

    [ObservableProperty] private string? _message;

    /// <summary>How many models were merged away while the dialog was open (the page reloads when it is above 0).</summary>
    public int MergedCount { get; private set; }

    private bool Merge(DuplicateGroup group)
    {
        var kept = group.Kept.Model;
        var merged = group.Merged.Select(e => e.Model.Id).OfType<int>().ToList();
        if (kept.Id is not { } keptId || merged.Count == 0) return false;
        ModelMergeResult? result = null;
        Message = Attempt(() => result = _mergeModels(keptId, merged), "Could not merge the models.");
        if (result is null) return false;
        MergedCount += result.ModelsMerged;
        Message = $"Merged {result.ModelsMerged.Plural("model")} into {kept.DisplayName}: {result.UnitsMoved.Plural("unit")} and " +
                  $"{result.VersionsMoved.Plural("software version")} moved.";
        Groups.Remove(group);
        OnPropertyChanged(nameof(HasGroups));
        return true;
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = MergedCount > 0 });
}
