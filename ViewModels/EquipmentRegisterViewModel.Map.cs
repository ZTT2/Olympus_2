using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Maps;

namespace Olympus_2.ViewModels;

/// <summary>
/// The register's Map view (EQM.17, shared block #19): the sites of the units the filters show as Site Map pins in their worst
/// due-state colour (<see cref="SiteMap"/>, <c>SiteMapCanvas</c>), and the picked site's floor maps with their unit markers (the
/// Site Workspace's own <see cref="FloorMapsViewModel"/> and <c>FloorMapsView</c>, view only here: floors are added and markers
/// placed in the Site Workspace). No drawing code of its own.
/// </summary>
public sealed partial class EquipmentRegisterViewModel
{
    /// <summary>The map's part of the world (the canvas pans and zooms it).</summary>
    public MapViewport MapViewport { get; } = new();

    /// <summary>The map tiles (the app's tile cache; tests none).</summary>
    public IMapTileSource MapTiles => _host.MapTiles;

    /// <summary>A pin per shown site with a location.</summary>
    [ObservableProperty] private IReadOnlyList<SiteMapPin> _mapPins = [];

    /// <summary>The shown sites, for the site choice beside the map (sites without a location are reached here).</summary>
    public ObservableCollection<RegisterMapSite> MapSites { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMapSite))]
    private RegisterMapSite? _mapSite;

    public bool HasMapSite => MapSite is not null;

    /// <summary>"3 of 5 sites on the map; 2 have no location (add it in Edit Site)."</summary>
    [ObservableProperty] private string _mapSummary = string.Empty;

    /// <summary>The picked site's floor maps; null until a site is picked.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFloorMaps))]
    private FloorMapsViewModel? _floorMaps;

    public bool HasFloorMaps => FloorMaps is not null;

    private (double Width, double Height)? _mapSize;

    /// <summary>The canvas size (the view sets it); the first one fits the map to the pins.</summary>
    public void SetMapSize(double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        var first = _mapSize is null;
        _mapSize = (width, height);
        if (first) FitMap();
    }

    /// <summary>Shows every pin (Show all, and whenever the filters change the sites shown).</summary>
    [RelayCommand]
    private void FitMap()
    {
        if (MapPins.Count == 0 || _mapSize is not { } size) return;
        MapViewport.Fit(MapPins.Select(p => (p.Latitude, p.Longitude)).ToList(), size.Width, size.Height);
    }

    [RelayCommand]
    private void ZoomMapIn() => MapViewport.ZoomBy(1);

    [RelayCommand]
    private void ZoomMapOut() => MapViewport.ZoomBy(-1);

    private void UpdateMap()
    {
        if (!IsMapView) return;
        var bySite = _shown.GroupBy(r => r.SiteId).ToDictionary(g => g.Key, g => g.ToList());
        var sites = _sites.Where(s => s.SiteID is { } id && bySite.ContainsKey(id)).ToList();
        var schedule = _shown.Where(r => r.Due is not null && !r.Unit.IsRetired).Select(r => r.Due!).ToList();
        var (pins, missing) = SiteMap.Build(sites, schedule, new Dictionary<int, WorkState>());
        var refit = !pins.Select(p => p.SiteId).SequenceEqual(MapPins.Select(p => p.SiteId));
        MapPins = pins;
        if (refit) FitMap();
        var keep = MapSite?.SiteId;
        MapSites.Clear();
        foreach (var site in sites.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            MapSites.Add(new RegisterMapSite(site.SiteID!.Value, site.Name ?? "(unnamed site)", site.Latitude is not null && site.Longitude is not null,
                bySite[site.SiteID!.Value].Count));
        MapSummary = sites.Count == 0 ? "No units shown."
            : $"{pins.Count} of {sites.Count.Plural("site")} on the map" + (missing.Count > 0 ? $"; {missing.Count} without a location (add it in Edit Site or on the Dashboard's Site Map)." : ".")
              + " Pick a site to see its floor maps.";
        MapSite = MapSites.FirstOrDefault(s => s.SiteId == keep);
        if (MapSite is null) FloorMaps = null;
        else UpdateFloorMaps();
    }

    partial void OnMapSiteChanged(RegisterMapSite? value) => UpdateFloorMaps();

    /// <summary>A pin's click: shows that site's floor maps.</summary>
    [RelayCommand]
    private void PickMapSite(int siteId)
    {
        if (MapSites.FirstOrDefault(s => s.SiteId == siteId) is { } site) MapSite = site;
    }

    private void UpdateFloorMaps()
    {
        if (MapSite is not { } site)
        {
            FloorMaps = null;
            return;
        }

        var rows = _shown.Where(r => r.SiteId == site.SiteId && !r.Unit.IsRetired && r.Due is not null).ToList();
        var units = rows.Select(r => MapUnit.From(r.Due!, r.OpenFollowUps ?? 0)).Where(u => u.UnitId > 0).ToList();
        if (FloorMaps?.SiteId == site.SiteId)
        {
            FloorMaps.Update(units);
            return;
        }

        FloorMaps = _host.FloorMapsFor(site.SiteId, site.Name, units, unitId =>
        {
            if (_all.FirstOrDefault(r => r.UnitId == unitId) is { } row) _host.OpenInSiteWorkspace(row, siteOnly: false);
        });
    }
}

/// <summary>A site of the Map view's site choice: its name, whether it is on the map and how many shown units it has.</summary>
public sealed record RegisterMapSite(int SiteId, string Name, bool IsOnMap, int Units)
{
    public override string ToString() => IsOnMap ? $"{Name} ({Units})" : $"{Name} ({Units}, not on the map)";
}
