using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A room the New Design dialog offers: one shielded, in-service unit of the chosen site.</summary>
public sealed record ShieldingRoomChoice(Units Unit)
{
    public string Label
    {
        get
        {
            var room = string.IsNullOrWhiteSpace(Unit.Room) ? "No room" : Unit.Room.Trim();
            return $"{room} · {Modalities.Normalize(Unit.Modality) ?? Unit.Modality} · {Units.MakeModelLabel(Unit)}";
        }
    }
}

/// <summary>
/// New Design when no room is chosen yet (no design selected in the lens, no unit selected in the site view): asks for the site and
/// the room, then <paramref name="start"/> opens the design editor for them. The site is filled in when the page already has one.
/// </summary>
public partial class ShieldingNewDesignViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<Units> _units;
    private readonly Action<Sites, Units> _start;

    public ShieldingNewDesignViewModel(DialogManager dialog, IEnumerable<Sites> sites, IEnumerable<Units> units, Sites? site, Units? unit,
        Action<Sites, Units> start)
    {
        _dialog = dialog;
        _start = start;
        _units = units.Where(u => !u.IsRetired && u.SiteID is not null && ShieldingOptions.IsShielded(u.Modality)).ToList();
        SiteChoices = sites.Where(s => s.SiteID is not null)
            .OrderBy(s => s.Name?.Trim(), StringComparer.CurrentCultureIgnoreCase).ToList();
        SelectedSite = site is null ? null : SiteChoices.FirstOrDefault(s => s.SiteID == site.SiteID);
        if (unit is not null && Rooms.FirstOrDefault(r => r.Unit.id == unit.id) is { } room) SelectedRoom = room;
    }

    public IReadOnlyList<Sites> SiteChoices { get; }

    public bool HasSites => SiteChoices.Count > 0;

    [ObservableProperty] private Sites? _selectedSite;
    [ObservableProperty] private IReadOnlyList<ShieldingRoomChoice> _rooms = [];
    [ObservableProperty] private ShieldingRoomChoice? _selectedRoom;
    [ObservableProperty] private string? _siteError;
    [ObservableProperty] private string? _roomError;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The chosen site has no shielded room (no unit of a shielded modality in service).</summary>
    public bool SiteHasNoRooms => SelectedSite is not null && Rooms.Count == 0;

    public bool HasSiteChosen => SelectedSite is not null;

    public bool HasRooms => Rooms.Count > 0;

    partial void OnSelectedSiteChanged(Sites? value)
    {
        SiteError = null;
        Rooms = value is null
            ? []
            : _units.Where(u => u.SiteID == value.SiteID)
                .Select(u => new ShieldingRoomChoice(u))
                .OrderBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        SelectedRoom = Rooms.Count == 1 ? Rooms[0] : null;
        OnPropertyChanged(nameof(SiteHasNoRooms));
        OnPropertyChanged(nameof(HasSiteChosen));
        OnPropertyChanged(nameof(HasRooms));
    }

    partial void OnSelectedRoomChanged(ShieldingRoomChoice? value) => RoomError = null;

    [RelayCommand]
    private void Confirm()
    {
        ValidationMessage = SiteError = RoomError = null;
        if (SelectedSite is not { } site)
        {
            ValidationMessage = SiteError = "Choose a site.";
            return;
        }

        if (SelectedRoom is not { } room)
        {
            ValidationMessage = RoomError = SiteHasNoRooms
                ? "This site has no shielded room. Add the unit in the Equipment Manager first."
                : "Choose a room.";
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
        _start(site, room.Unit);
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
