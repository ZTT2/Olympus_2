using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One problem of the Check Data panel with its fixes: Show units (selects them in the list), Merge (rooms), Set physicist.</summary>
public sealed class RegisterDataProblem(UnitDataProblem problem, IRelayCommand show, IRelayCommand? merge,
    System.Collections.Generic.IReadOnlyList<RegisterChoice> physicistChoices)
{
    public UnitDataProblem Problem { get; } = problem;
    public string Title => Problem.Title;
    public string Detail => Problem.Detail;
    public string ShowText => $"Show {Problem.Count.Plural("unit")}";
    public IRelayCommand Show { get; } = show;
    public IRelayCommand? Merge { get; } = merge;
    public bool CanMerge => Merge is not null;

    /// <summary>No primary physicist: the names to set on these units (empty for other problems).</summary>
    public System.Collections.Generic.IReadOnlyList<RegisterChoice> PhysicistChoices { get; } = physicistChoices;

    public bool CanSetPhysicist => PhysicistChoices.Count > 0;
}

/// <summary>
/// Check Data (EQM.06): a panel above the list with the register's data problems (<see cref="UnitDataCheck"/>) and one-click fixes.
/// Show selects the units in the list (filters cleared, list view); Merge sets the most used spelling of a room on all its units;
/// Set physicist sets a primary physicist on the units without one. Both fixes are bulk edits with Undo (EQM.04).
/// </summary>
public sealed partial class EquipmentRegisterViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoDataProblems))]
    private bool _showDataCheck;

    public ObservableCollection<RegisterDataProblem> DataProblems { get; } = new();

    public bool HasNoDataProblems => ShowDataCheck && DataProblems.Count == 0;

    [ObservableProperty] private string _dataCheckSummary = string.Empty;

    [RelayCommand]
    private void CheckData()
    {
        RunDataCheck();
        ShowDataCheck = true;
    }

    [RelayCommand]
    private void CloseDataCheck() => ShowDataCheck = false;

    private void RunDataCheck()
    {
        var siteNames = _sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? "(unnamed site)");
        var found = UnitDataCheck.Find(_all.Select(r => r.Unit).ToList(), siteNames, DateTime.Today);
        DataProblems.Clear();
        foreach (var p in found)
        {
            var merge = CanEdit && p is { Kind: UnitDataProblemKind.RoomSpelledTwoWays, MergeTo: { } to }
                ? new RelayCommand(() => SetRoomOf(p.UnitIds, to)) : null;
            var names = CanEdit && p.Kind == UnitDataProblemKind.NoPhysicist
                ? PhysicistChoices.Skip(1).Select(c => new RegisterChoice(c.Label, new RelayCommand(() => SetPhysicistOf(p.UnitIds, c.Label)))).ToList()
                : [];
            DataProblems.Add(new RegisterDataProblem(p, new RelayCommand(() => ShowUnits(p.UnitIds)), merge, names));
        }
        DataCheckSummary = found.Count == 0 ? "No data problems found." : $"{found.Count.Plural("problem")} found in the units in use.";
        OnPropertyChanged(nameof(HasNoDataProblems));
    }

    /// <summary>Shows exactly these units: clears the filters, switches to the list and selects them.</summary>
    private void ShowUnits(System.Collections.Generic.IReadOnlyList<int> ids)
    {
        Filters.ClearAll();
        if (!IsListView) Filters.ViewMode = ListMode;
        _pendingSelect = ids.ToHashSet();
        _ = ApplyFilters();
    }

    /// <summary>The units the next <see cref="ApplyFilters"/> selects in place of the current selection (Show units).</summary>
    private System.Collections.Generic.HashSet<int>? _pendingSelect;

    partial void OnShowDataCheckChanged(bool value)
    {
        if (!value) DataProblems.Clear();
    }
}
