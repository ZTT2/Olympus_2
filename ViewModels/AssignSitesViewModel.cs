using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Assign Sites to Group: choose a group, search and tick any number of sites, and put them all in it in one step (the Site Groups page,
/// and the unit register with the sites of the selected units ticked). Sites that are not ticked stay where they are.
/// </summary>
public sealed partial class AssignSitesViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public AssignSitesViewModel(DialogManager dialog, int? groupId = null, IReadOnlyCollection<int>? ticked = null)
    {
        _dialog = dialog;
        var tree = HealthSystemTree.Read();
        Places = [.. SiteGroupPlace.Of(tree, tree.Nodes), new SiteGroupPlace(null, "No group")];
        _place = groupId is null ? null : Places.FirstOrDefault(p => p.Id == groupId);
        Sites = new SiteTickList(tree, ticked ?? [], onlyLoose: ticked is null);
        Sites.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SiteTickList.Count)) OnPropertyChanged(nameof(PrimaryText));
        };
    }

    public SiteTickList Sites { get; }

    public IReadOnlyList<SiteGroupPlace> Places { get; }

    [ObservableProperty] private SiteGroupPlace? _place;
    [ObservableProperty] private string? _validationMessage;

    public string PrimaryText => Sites.Count == 0 ? "Assign Sites" : $"Assign {Sites.Count.Plural("Site")}";

    /// <summary>"12 sites are in North Region now"; null until it is saved.</summary>
    public string? Result { get; private set; }

    /// <summary>The group that took the sites; null for No group.</summary>
    public int? AssignedTo { get; private set; }

    [RelayCommand]
    private void Assign()
    {
        ValidationMessage = Place is null ? "Choose a group." : Sites.Count == 0 ? "Tick the sites to assign." : null;
        if (ValidationMessage is not null || Place is not { } place) return;
        ValidationMessage = Attempt(() =>
        {
            var changed = HealthSystems.Assign(Sites.Ticked, place.Id);
            Result = changed == 0 ? "The sites were there already; nothing changed" : place.Id is null ? $"{changed.Plural("site")} taken out of their group" : $"{changed.Plural("site")} moved to {place.Label}";
            AssignedTo = place.Id;
        }, "Could not assign the sites.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, int? groupId, IReadOnlyCollection<int>? ticked, Action<AssignSitesViewModel> done)
    {
        UnitTabDialogs.Ensure<Views.AssignSitesView, AssignSitesViewModel>(dialog);
        var assign = new AssignSitesViewModel(dialog, groupId, ticked);
        dialog.CreateDialog(assign).Dismissible().WithSuccessCallback(_ => done(assign)).Show();
    }
}
