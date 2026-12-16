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
/// The Site Map window (glossary: Site Map; Dashboard, administrators and physicists; hidden from clients): a pin per site
/// with coordinates, coloured by its worst unit state, on OpenStreetMap tiles; filters by primary physicist, site group and "Due
/// within 30 days"; a click on a pin opens the site in Site Workspace. Placing mode (Add Location, Move Pin) is in
/// <c>.Placing.cs</c>, Find All Missing in <c>.Locations.cs</c>, Plan a Route in <c>.Route.cs</c>.
/// </summary>
public sealed partial class SiteMapViewModel : ViewModelBase
{
    private readonly User _viewer;
    private readonly Func<SiteMapInput> _read;
    private readonly Geocoder _geocoder;
    private IReadOnlyList<Sites> _sites = [];
    private List<SiteMapPin> _allPins = [];
    private List<SiteWithoutLocation> _allMissing = [];

    /// <summary>The sites are read again after a change made here: the map stays where it is.</summary>
    private bool _keepsView;

    /// <param name="read">Reads the sites and their units' states (again after a location is saved).</param>
    /// <param name="tiles">The map tiles (the app's disk cache; tests pass <see cref="NoMapTiles"/>).</param>
    /// <param name="geocoder">Find from Address and Find All Missing (tests pass one with a fake handler).</param>
    public SiteMapViewModel(User viewer, Func<SiteMapInput> read, IMapTileSource tiles, Geocoder geocoder)
    {
        _viewer = viewer;
        _read = read;
        _geocoder = geocoder;
        TileSource = tiles;
        GroupChoice.Changed += ApplyFilters;
        Location = new SiteLocationEditorViewModel(geocoder, () => Placement?.AddressText ?? string.Empty);
        Location.PropertyChanged += (_, e) => OnLocationChanged(e.PropertyName);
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

    /// <summary>The window's own toasts (the main window's are behind it).</summary>
    public ToastManager Toast { get; } = new();

    protected override ToastManager? Toasts => Toast;

    /// <summary>The window closes itself: a pin was opened in Site Workspace.</summary>
    public event Action? CloseRequested;

    /// <summary>A location was saved or taken back here: raised once when the window closes, and by an Undo after that.</summary>
    public event Action? RecordsChanged;

    public bool IsClosed { get; private set; }

    /// <summary>True once a site's location was saved here.</summary>
    public bool Changed { get; private set; }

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

    /// <summary>"Sites without a location (12)".</summary>
    public string MissingHeading => $"Sites without a location ({Missing.Count})";

    /// <summary>The list of the sites without a location is unfolded (folded when the window opens).</summary>
    [ObservableProperty] private bool _isMissingOpen;

    partial void OnSelectedPhysicistChanged(string value) => ApplyFilters();
    partial void OnDueWithin30DaysChanged(bool value) => ApplyFilters();

    /// <summary>Reads the sites again and keeps the filters.</summary>
    private void Reload()
    {
        var input = _read();
        _sites = input.Sites;
        GroupChoice.Use(input.Groups);
        (_allPins, _allMissing) = SiteMap.Build(input.Sites, input.Schedule, input.Work);
        var choices = SiteMap.PhysicistChoices(_allPins, _allMissing);
        PhysicistChoices = choices;
        if (!choices.Contains(SelectedPhysicist)) SelectedPhysicist = SiteMap.AllPhysicists;
        ApplyFilters();
    }

    /// <summary>Reads the sites again without moving the map (after a save, an Undo, or when the open window is asked for again).</summary>
    public void ReadAgain()
    {
        _keepsView = true;
        Try("Site Map", Reload, failure: "Could not read the sites.");
        _keepsView = false;
    }

    /// <summary>Shows the sites that pass the filters, and fits the map to them.</summary>
    private void ApplyFilters()
    {
        Pins = _allPins.Where(p => GroupChoice.Keep(p.SiteId) && SiteMap.Passes(p.Physicists, p.NeedsVisitSoon, SelectedPhysicist, DueWithin30Days)).ToList();
        Missing.ReplaceAll(_allMissing.Where(m => GroupChoice.Keep(m.Site.SiteID) && SiteMap.Passes(m.Physicists, m.NeedsVisitSoon, SelectedPhysicist, DueWithin30Days)));
        OnPropertyChanged(nameof(HasMissing));
        OnPropertyChanged(nameof(MissingHeading));
        Summary = $"{Pins.Count.Plural("site")} on the map" + (Missing.Count > 0 ? $" · {Missing.Count} without a location" : string.Empty);
        if (!_keepsView && Pins.Count > 0) Viewport.FitPoints(Pins.Select(p => (p.Latitude, p.Longitude)));
    }

    /// <summary>A pin was clicked: the window closes and Site Workspace opens with the site.</summary>
    [RelayCommand]
    private void OpenSite(SiteMapPin? pin)
    {
        if (pin is null) return;
        CloseRequested?.Invoke();
        SiteWorkspaceNavigator.Open(pin.SiteId);
    }

    /// <summary>The window has closed: Find All Missing stops, and whoever opened it reads its sites again when one was changed.</summary>
    public void Close()
    {
        if (IsClosed) return;
        IsClosed = true;
        CancelFindAll();
        if (Changed) RecordsChanged?.Invoke();
    }
}
