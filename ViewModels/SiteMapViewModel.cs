using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>What the Site Map shows: every site, the due schedule of the units in use and their work states.</summary>
public sealed record SiteMapInput(IReadOnlyList<Sites> Sites, IReadOnlyList<DueItem> Schedule, IReadOnlyDictionary<int, WorkState> Work)
{
    /// <summary>The site groups to choose from.</summary>
    public HealthSystemTree Groups { get; init; } = HealthSystemTree.Empty;
}

/// <summary>
/// The Site Map dialog (glossary: Site Map; Dashboard, administrators and physicists; hidden from clients): a pin per site
/// with coordinates, coloured by its worst unit state, on OpenStreetMap tiles; filters by primary physicist and "Due within
/// 30 days"; a click on a pin opens the site in Site Workspace. Sites without coordinates are listed under the map with Add
/// Location, and administrators can Find All Missing (<see cref="SiteMapViewModel"/>.Locations.cs).
/// </summary>
public sealed partial class SiteMapViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User _viewer;
    private readonly Func<SiteMapInput> _read;
    private readonly Geocoder _geocoder;
    private List<SiteMapPin> _allPins = new();
    private List<SiteWithoutLocation> _allMissing = new();
    private (double Width, double Height)? _mapSize;

    /// <param name="read">Reads the sites and their units' states (again after a location is saved).</param>
    /// <param name="tiles">The map tiles (the app's disk cache; tests pass <see cref="NoMapTiles"/>).</param>
    /// <param name="geocoder">Find from Address and Find All Missing (tests pass one with a fake handler).</param>
    public SiteMapViewModel(DialogManager dialog, User viewer, Func<SiteMapInput> read, IMapTileSource tiles, Geocoder geocoder)
    {
        _dialog = dialog;
        _viewer = viewer;
        _read = read;
        _geocoder = geocoder;
        TileSource = tiles;
        GroupChoice.Changed += ApplyFilters;
        Location = new SiteLocationEditorViewModel(geocoder, () => LocatingSite?.AddressText ?? string.Empty);
        Reload();
    }

    /// <summary>Reads every site, the due schedule of the units in use and their work states.</summary>
    public static SiteMapInput ReadInput(DateTime today)
    {
        var sites = EquipmentManager.GetSites();
        var units = EquipmentManager.GetUnits().Where(u => !u.IsRetired).ToList();
        var schedule = TestSchedule.GetSchedule(units, sites, today);
        return new SiteMapInput(sites, schedule, UnitWork.For(schedule)) { Groups = HealthSystemTree.Read() };
    }

    /// <summary>The part of the world shown; the map control pans and zooms it.</summary>
    public MapViewport Viewport { get; } = new();

    public IMapTileSource TileSource { get; }

    /// <summary>The pins that pass the filters.</summary>
    [ObservableProperty] private IReadOnlyList<SiteMapPin> _pins = Array.Empty<SiteMapPin>();

    /// <summary>The sites without coordinates that pass the filters.</summary>
    public BulkObservableCollection<SiteWithoutLocation> Missing { get; } = new();

    [ObservableProperty] private IReadOnlyList<string> _physicistChoices = new[] { SiteMap.AllPhysicists };

    [ObservableProperty] private string _selectedPhysicist = SiteMap.AllPhysicists;

    /// <summary>Only the sites of one site group, and of the groups in it.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    /// <summary>Only sites with a unit overdue or due within 30 days.</summary>
    [ObservableProperty] private bool _dueWithin30Days;

    [ObservableProperty] private string _summary = string.Empty;

    public bool HasMissing => Missing.Count > 0;

    /// <summary>True once a site's location was saved here (the caller may read its sites again).</summary>
    public bool Changed { get; private set; }

    partial void OnSelectedPhysicistChanged(string value) => ApplyFilters();
    partial void OnDueWithin30DaysChanged(bool value) => ApplyFilters();

    /// <summary>Reads the sites again and keeps the filters.</summary>
    private void Reload()
    {
        var input = _read();
        GroupChoice.Use(input.Groups);
        (_allPins, _allMissing) = SiteMap.Build(input.Sites, input.Schedule, input.Work);
        var choices = SiteMap.PhysicistChoices(_allPins, _allMissing);
        PhysicistChoices = choices;
        if (!choices.Contains(SelectedPhysicist)) SelectedPhysicist = SiteMap.AllPhysicists;
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        Pins = _allPins.Where(p => GroupChoice.Keep(p.SiteId) && SiteMap.Passes(p.Physicists, p.NeedsVisitSoon, SelectedPhysicist, DueWithin30Days)).ToList();
        Missing.ReplaceAll(_allMissing.Where(m => GroupChoice.Keep(m.Site.SiteID) && SiteMap.Passes(m.Physicists, m.NeedsVisitSoon, SelectedPhysicist, DueWithin30Days)));
        OnPropertyChanged(nameof(HasMissing));
        Summary = $"{Pins.Count.Plural("site")} on the map" + (Missing.Count > 0 ? $" · {Missing.Count} without a location" : string.Empty);
    }

    /// <summary>The map's size in pixels (from the view); the first time it is known the map fits the pins.</summary>
    public void SetMapSize(double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        var first = _mapSize is null;
        _mapSize = (width, height);
        if (first) Fit();
    }

    /// <summary>Shows every pin that passes the filters.</summary>
    [RelayCommand]
    private void Fit()
    {
        var (width, height) = _mapSize ?? (800, 460);
        Viewport.Fit(Pins.Select(p => (p.Latitude, p.Longitude)).ToList(), width, height);
    }

    [RelayCommand]
    private void ZoomIn() => Viewport.ZoomBy(1);

    [RelayCommand]
    private void ZoomOut() => Viewport.ZoomBy(-1);

    /// <summary>A pin was clicked: the dialog closes and Site Workspace opens with the site.</summary>
    [RelayCommand]
    private void OpenSite(SiteMapPin? pin)
    {
        if (pin is null) return;
        CancelFindAll();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
        SiteWorkspaceNavigator.Open(pin.SiteId);
    }

    [RelayCommand]
    private void Close()
    {
        CancelFindAll();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }
}
