using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Duplicate Design (SHD.01): copies the selected design to another room (any site's shielded unit in service), with chips for
/// what comes along (floor plan, workload, areas). <paramref name="create"/> writes the copy and returns null, or the sentence
/// saying why not.
/// </summary>
public partial class ShieldingDuplicateDesignViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<Units> _units;
    private readonly Func<Sites, Units, string?, DuplicateDesignOptions, string?> _create;

    public ShieldingDuplicateDesignViewModel(DialogManager dialog, string sourceLabel, string? sourceName, IEnumerable<Sites> sites,
        IEnumerable<Units> units, Sites? site, Func<Sites, Units, string?, DuplicateDesignOptions, string?> create)
    {
        _dialog = dialog;
        _create = create;
        SourceLabel = sourceLabel;
        Name = sourceName;
        _units = units.Where(u => !u.IsRetired && u.SiteID is not null && ShieldingOptions.IsShielded(u.Modality)).ToList();
        SiteChoices = sites.Where(s => s.SiteID is not null).OrderBy(s => s.Name?.Trim(), StringComparer.CurrentCultureIgnoreCase).ToList();
        SelectedSite = site is null ? null : SiteChoices.FirstOrDefault(s => s.SiteID == site.SiteID);
    }

    /// <summary>"From: CT 1 · Room 104 · Rev 2".</summary>
    public string SourceLabel { get; }

    public IReadOnlyList<Sites> SiteChoices { get; }

    [ObservableProperty] private Sites? _selectedSite;
    [ObservableProperty] private IReadOnlyList<ShieldingRoomChoice> _rooms = [];
    [ObservableProperty] private ShieldingRoomChoice? _selectedRoom;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private bool _copyFloorplan = true;
    [ObservableProperty] private bool _copyWorkload = true;
    [ObservableProperty] private bool _copyAreas = true;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>Areas live on the floor plan: without the plan there are none to copy.</summary>
    public bool CanCopyAreas => CopyFloorplan;

    partial void OnCopyFloorplanChanged(bool value) => OnPropertyChanged(nameof(CanCopyAreas));

    partial void OnSelectedSiteChanged(Sites? value)
    {
        Rooms = value is null
            ? []
            : _units.Where(u => u.SiteID == value.SiteID).Select(u => new ShieldingRoomChoice(u))
                .OrderBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        SelectedRoom = null;
    }

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = null;
        if (SelectedSite is not { } site)
        {
            ValidationMessage = "Choose the site to copy to.";
            return;
        }

        if (SelectedRoom is not { } room)
        {
            ValidationMessage = Rooms.Count == 0 ? "This site has no shielded room in service." : "Choose the room to copy to.";
            return;
        }

        var problem = _create(site, room.Unit, Name, new DuplicateDesignOptions(CopyFloorplan, CopyWorkload, CopyFloorplan && CopyAreas));
        if (problem is not null)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
