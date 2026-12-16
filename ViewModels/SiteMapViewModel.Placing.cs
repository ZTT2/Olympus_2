using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The site being placed on the Site Map: one without a location (Add Location), or one whose pin moves (Move Pin).</summary>
public sealed record SitePlacement(int SiteId, string Name, string AddressText, bool IsMove);

/// <summary>
/// Placing mode of the Site Map (glossary: Placing mode): Add Location and Move Pin. A click on the map sets the location marker,
/// the Latitude and Longitude fields show its place and the marker follows what is typed there; Find from Address sets it too, on
/// a click only. Nothing is written before Save Location, which goes through <see cref="EquipmentManager.SetSiteLocation"/> and
/// offers Undo; then the next site without a location is offered.
/// </summary>
public sealed partial class SiteMapViewModel
{
    /// <summary>How near the map goes to a place found from an address, when it isn't nearer already.</summary>
    private const double FoundZoom = 15;

    public const string NoMarker = "Click the map to set the marker, or enter the latitude and longitude.";

    /// <summary>The marker and the fields are being brought together: no answer to the change.</summary>
    private bool _syncing;

    /// <summary>The site Find from Address was clicked for; an answer that comes after another site was started is dropped.</summary>
    private SitePlacement? _findingFor;

    private bool _wasMissingOpen;

    /// <summary>Add Location and Move Pin are for administrators and physicists (they edit the site).</summary>
    public bool CanEditLocations => _viewer.CanUsePhysicistApplications && ClientAccess.CanEdit(_viewer);

    /// <summary>The Latitude and Longitude fields of placing mode.</summary>
    public SiteLocationEditorViewModel Location { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlacing))]
    [NotifyPropertyChangedFor(nameof(PlacingTitle))]
    [NotifyPropertyChangedFor(nameof(PlacingAddress))]
    private SitePlacement? _placement;

    /// <summary>Where the marker stands; null until there is one.</summary>
    [ObservableProperty] private GeoPoint? _placingMarker;

    /// <summary>Why the location could not be saved.</summary>
    [ObservableProperty] private string? _locationMessage;

    /// <summary>The place Find from Address set the marker to, with the credit of its source.</summary>
    [ObservableProperty] private string? _placingNote;

    /// <summary>The next site without a location, offered after one was saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextToPlace))]
    [NotifyPropertyChangedFor(nameof(NextText))]
    private SiteWithoutLocation? _nextToPlace;

    public bool IsPlacing => Placement is not null;

    public string PlacingTitle => Placement switch
    {
        { IsMove: true } move => $"Click the map or drag the marker to move {move.Name}",
        { } add => $"Click the map to place {add.Name}",
        null => string.Empty
    };

    public string PlacingAddress => Placement?.AddressText ?? string.Empty;

    public bool HasNextToPlace => NextToPlace is not null;

    public string NextText => NextToPlace is { } next ? $"Place the next one: {next.Name}" : string.Empty;

    /// <summary>Add Location: the map starts near another site of the same city or state, else stays where it is.</summary>
    [RelayCommand]
    private void StartAddLocation(SiteWithoutLocation? site)
    {
        if (site?.Site.SiteID is not { } id || !CanEditLocations) return;
        StartPlacing(new SitePlacement(id, site.Name, site.AddressText, IsMove: false), default);
        if (SitePlacing.StartNear(site.Site, _sites) is { } near) Viewport.FitPoints(near.Places, near.MaxZoom);
    }

    private bool CanMovePin(SiteMapPin? pin) => CanEditLocations && !IsPlacing && pin is not null;

    /// <summary>Move Pin: placing mode with the marker on the pin's place.</summary>
    [RelayCommand(CanExecute = nameof(CanMovePin))]
    private void StartMovePin(SiteMapPin? pin)
    {
        if (pin is null || !CanEditLocations) return;
        var site = _sites.FirstOrDefault(s => s.SiteID == pin.SiteId);
        StartPlacing(new SitePlacement(pin.SiteId, pin.Name, site is null ? string.Empty : SiteLocation.Address(site), IsMove: true),
            new SiteCoordinates(pin.Latitude, pin.Longitude));
    }

    private void StartPlacing(SitePlacement placement, SiteCoordinates at)
    {
        if (!IsPlacing) _wasMissingOpen = IsMissingOpen;
        NextToPlace = null;
        LocationMessage = null;
        PlacingNote = null;
        Placement = placement;
        Location.Fill(at.Latitude, at.Longitude);
        IsMissingOpen = false;   // the map gets its room
    }

    private void EndPlacing()
    {
        Placement = null;
        LocationMessage = null;
        PlacingNote = null;
        Location.Fill(null, null);
        IsMissingOpen = _wasMissingOpen;
    }

    /// <summary>Ends placing mode and writes nothing.</summary>
    [RelayCommand]
    private void CancelPlacing()
    {
        if (IsPlacing) EndPlacing();
    }

    /// <summary>Esc: ends placing mode, else takes the offer of the next site away; false when there was neither.</summary>
    public bool StepBack()
    {
        if (IsPlacing) EndPlacing();
        else if (HasNextToPlace) NextToPlace = null;
        else return false;
        return true;
    }

    /// <summary>Saves the coordinates to the site (recorded in the audit trail), puts its pin on the map and offers Undo.</summary>
    [RelayCommand]
    private void SaveLocation()
    {
        LocationMessage = null;
        if (Placement is not { } placement) return;
        if (!Location.TryRead(out var latitude, out var longitude)) return;
        if (latitude is not { } lat || longitude is not { } lon)
        {
            LocationMessage = NoMarker;
            return;
        }

        var saved = new SiteCoordinates(SiteLocation.Rounded(lat), SiteLocation.Rounded(lon));
        SiteCoordinates before = default;
        LocationMessage = Attempt(() => before = EquipmentManager.SetSiteLocation(placement.SiteId, saved), "Could not save the site's location.");
        if (LocationMessage is not null) return;

        var place = Missing.ToList().FindIndex(m => m.Site.SiteID == placement.SiteId);
        EndPlacing();
        if (before.IsSameAs(saved)) return;
        Changed = true;
        ReadAgain();
        // The site after it in the list, and from the end back to the start.
        if (!placement.IsMove && Missing.Count > 0) NextToPlace = Missing[Math.Max(place, 0) % Missing.Count];
        OfferUndo(placement, saved, before);
    }

    /// <summary>
    /// Undo writes the earlier coordinates back through the same save, unless the location was changed since. It throws when it
    /// can't: the toast here and the Undo list in the header, which still has it after this window closed, both say why.
    /// </summary>
    private void OfferUndo(SitePlacement placement, SiteCoordinates saved, SiteCoordinates before) =>
        UndoOffers.Offer(new ReversibleAction(placement.IsMove ? $"Moved the pin of {placement.Name}" : $"Saved the location of {placement.Name}", () =>
        {
            EquipmentManager.SetSiteLocation(placement.SiteId, before, onlyIf: saved);
            Changed = true;
            NextToPlace = null;
            if (IsClosed) RecordsChanged?.Invoke();
            else ReadAgain();
        }, $"The location of {placement.Name} was already put back."), ShowUndo);

    /// <summary>The Undo toast in this window, as the main window's: an action that comes too late says so.</summary>
    private void ShowUndo(IUndoableAction action) =>
        Toast.CreateToast(action.Message)
            .DismissOnClick()
            .WithAction(MainViewModel.UndoLabel, () => Try("Not undone", () =>
            {
                if (!UndoJournal.Shared.Undo(action) && !action.Undo())
                    Toast.CreateToast("Too late to undo").WithContent(action.TooLateMessage).DismissOnClick().Show();
            }, failure: "Could not put the location back."))
            .WithDelay(UndoOffers.UndoWindow.TotalSeconds)
            .Show();

    [RelayCommand]
    private void PlaceNext() => StartAddLocation(NextToPlace);

    [RelayCommand]
    private void DismissNext() => NextToPlace = null;

    partial void OnPlacementChanged(SitePlacement? value) => StartMovePinCommand.NotifyCanExecuteChanged();

    /// <summary>The marker was set or dragged on the map: the fields show its place.</summary>
    partial void OnPlacingMarkerChanged(GeoPoint? value)
    {
        LocationMessage = null;
        if (_syncing || value is not { } place) return;
        _syncing = true;
        Location.LatitudeText = SiteLocation.Text(place.Latitude);
        Location.LongitudeText = SiteLocation.Text(place.Longitude);
        _syncing = false;
        PlacingNote = null;
        Location.FindMessage = null;
    }

    private void OnLocationChanged(string? property)
    {
        switch (property)
        {
            case nameof(SiteLocationEditorViewModel.LatitudeText) or nameof(SiteLocationEditorViewModel.LongitudeText) when !_syncing:
                FollowFields();
                break;
            case nameof(SiteLocationEditorViewModel.IsFinding) when Location.IsFinding:
                _findingFor = Placement;
                PlacingNote = null;
                break;
            case nameof(SiteLocationEditorViewModel.FindMessage) when Location.FindMessage is not null && IsForAnotherSite():
                Location.FindMessage = null;
                break;
            case nameof(SiteLocationEditorViewModel.Found) when Location.Found is not null:
                TakeFound();
                break;
        }
    }

    /// <summary>The marker stands where the fields say; there is none while they can't be read.</summary>
    private void FollowFields()
    {
        var (latitude, longitude, _, _) = SiteLocation.Read(Location.LatitudeText, Location.LongitudeText);
        PlacingNote = null;
        _syncing = true;
        PlacingMarker = IsPlacing && latitude is { } lat && longitude is { } lon ? new GeoPoint(lat, lon) : null;
        _syncing = false;
    }

    /// <summary>True once per answer when it belongs to a site that is no longer being placed.</summary>
    private bool IsForAnotherSite()
    {
        var askedFor = _findingFor;
        _findingFor = null;
        return askedFor is not null && askedFor != Placement;
    }

    /// <summary>Find from Address answered: the marker goes there and the map shows it. Still nothing is saved.</summary>
    private void TakeFound()
    {
        if (IsForAnotherSite() || !IsPlacing)
        {
            Location.DiscardFound();
            return;
        }

        var text = Location.FoundText;
        Location.UseFound();
        PlacingNote = $"{text}. Check the marker, then save. Geocoding {OsmHttp.Attribution} (Nominatim).";
        if (PlacingMarker is { } marker)
            Viewport.Show(new MapPosition(marker.Latitude, marker.Longitude, Math.Max(Viewport.Zoom, FoundZoom)));
    }

    /// <summary>Brings the marker into view when typed coordinates put it outside (on leaving a field or Enter, not on every key).</summary>
    public void ShowMarker()
    {
        if (PlacingMarker is not { } marker || Viewport.Width <= 0) return;
        var (x, y) = Viewport.ScreenOf(marker.Latitude, marker.Longitude, Viewport.Width, Viewport.Height);
        if (x < 0 || y < 0 || x > Viewport.Width || y > Viewport.Height)
            Viewport.Show(new MapPosition(marker.Latitude, marker.Longitude, Viewport.Zoom));
    }
}
