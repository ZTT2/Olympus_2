using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Physicist Workload dialog (administrators): a row per primary physicist (<see cref="PhysicistWorkload"/>) and the
/// sites with their primary physicists, each with Reassign… to give every unit of the site one physicist
/// (<see cref="EquipmentManager.ReassignSite"/>). <see cref="Changed"/> is true once a site was reassigned.
/// </summary>
public partial class WorkloadViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User _viewer;
    private readonly Func<DateTime> _today;

    public WorkloadViewModel(DialogManager dialog, User viewer, IReadOnlyList<string> physicistNames, Func<DateTime>? today = null)
    {
        _dialog = dialog;
        _viewer = viewer;
        _today = today ?? (() => DateTime.Today);
        PhysicistNames = new[] { PhysicistWorkload.Unassigned }.Concat(physicistNames).ToList();
        Reload();
    }

    public BulkObservableCollection<WorkloadRow> Rows { get; } = new();
    public BulkObservableCollection<WorkloadSite> Sites { get; } = new();

    /// <summary>The names Reassign offers, "No primary physicist" first (it clears the field).</summary>
    public IReadOnlyList<string> PhysicistNames { get; }

    public bool CanReassign => Permissions.Has(_viewer, Permission.ReassignUnits);
    public bool HasRows => Rows.Count > 0;

    /// <summary>The site Reassign… was clicked on; its panel shows under the list until Reassign or Cancel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReassigning))]
    [NotifyPropertyChangedFor(nameof(ReassignTitle))]
    private WorkloadSite? _reassignSite;

    [ObservableProperty] private string? _reassignTo;
    [ObservableProperty] private string? _errorMessage;

    public bool IsReassigning => ReassignSite is not null;

    public string ReassignTitle => ReassignSite is { } site ? $"Reassign the {site.Units.Plural("unit")} of {site.SiteName} to" : string.Empty;

    public bool Changed { get; private set; }

    private void Reload()
    {
        var (rows, sites) = PhysicistWorkload.Load(_today());
        Rows.ReplaceAll(rows);
        Sites.ReplaceAll(sites);
        OnPropertyChanged(nameof(HasRows));
    }

    [RelayCommand]
    private void StartReassign(WorkloadSite? site)
    {
        if (site is null || !CanReassign) return;
        ErrorMessage = null;
        ReassignSite = site;
        ReassignTo = PhysicistNames.FirstOrDefault(n => string.Equals(n, site.PhysicistText, StringComparison.CurrentCultureIgnoreCase));
    }

    [RelayCommand]
    private void CancelReassign()
    {
        ReassignSite = null;
        ErrorMessage = null;
    }

    /// <summary>Gives every unit of the site (and the site) the chosen primary physicist; "No primary physicist" clears it.</summary>
    [RelayCommand]
    private void ApplyReassign()
    {
        ErrorMessage = null;
        if (ReassignSite is not { } site) return;
        if (string.IsNullOrWhiteSpace(ReassignTo))
        {
            ErrorMessage = "Choose the physicist.";
            return;
        }

        var physicist = ReassignTo == PhysicistWorkload.Unassigned ? null : ReassignTo;
        ErrorMessage = Attempt(() =>
        {
            EquipmentManager.ReassignSite(site.SiteId, physicist, _viewer);
            Changed = true;
            ReassignSite = null;
            Reload();
        }, "Could not reassign the site's units.");
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = true });
}
