using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services.Maps;

namespace Olympus_2.ViewModels;

/// <summary>The Site Map's sites without coordinates: Add Location (one site) and Find All Missing (administrators).</summary>
public sealed partial class SiteMapViewModel
{
    private CancellationTokenSource? _findAll;

    /// <summary>Add Location is for administrators and physicists (it edits the site).</summary>
    public bool CanEditLocations => _viewer.CanUsePhysicistApplications;

    /// <summary>Find All Missing is for administrators: it looks up every site without coordinates, one a second.</summary>
    public bool CanFindAllMissing => _viewer.IsAdministrator;

    /// <summary>The Latitude and Longitude fields of the Add Location panel.</summary>
    public SiteLocationEditorViewModel Location { get; }

    /// <summary>The site Add Location was clicked on; its panel shows under the list until Save or Cancel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocating))]
    [NotifyPropertyChangedFor(nameof(LocatingTitle))]
    private SiteWithoutLocation? _locatingSite;

    [ObservableProperty] private string? _locationMessage;

    /// <summary>Find All Missing is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindAllMissingCommand))]
    private bool _isFindingAll;

    /// <summary>"Looking up 3 of 12…" while Find All Missing runs, then what it found.</summary>
    [ObservableProperty] private string? _findAllProgress;

    public bool IsLocating => LocatingSite is not null;

    public string LocatingTitle => LocatingSite is { } site
        ? $"Location of {site.Name}" + (site.AddressText.Length > 0 ? $" ({site.AddressText})" : string.Empty)
        : string.Empty;

    [RelayCommand]
    private void StartAddLocation(SiteWithoutLocation? site)
    {
        if (site is null || !CanEditLocations) return;
        LocationMessage = null;
        LocatingSite = site;
        Location.Fill(site.Site.Latitude, site.Site.Longitude);
    }

    [RelayCommand]
    private void CancelAddLocation()
    {
        LocatingSite = null;
        LocationMessage = null;
    }

    /// <summary>Saves the coordinates to the site (recorded in the audit trail) and puts its pin on the map.</summary>
    [RelayCommand]
    private void SaveLocation()
    {
        LocationMessage = null;
        if (LocatingSite is not { } missing) return;
        if (!Location.TryRead(out var latitude, out var longitude)) return;
        if (latitude is not { } lat || longitude is not { } lon)
        {
            LocationMessage = SiteLocation.BothOrNeither;
            return;
        }

        LocationMessage = Attempt(() =>
        {
            SaveCoordinates(missing.Site, lat, lon);
            LocatingSite = null;
            Reload();
        }, "Could not save the site's location.");
    }

    /// <summary>Writes a site's coordinates through the site editor's save (the other fields as stored).</summary>
    private void SaveCoordinates(Sites site, double latitude, double longitude)
    {
        var copy = site.Clone();
        copy.Latitude = latitude;
        copy.Longitude = longitude;
        if (!EquipmentManager.EditSite(copy)) throw new InvalidOperationException($"The site {site.Name} could not be saved.");
        site.CopyFrom(copy);
        Changed = true;
    }

    private bool CanFindAll => !IsFindingAll;

    /// <summary>
    /// Looks up every site without coordinates that has an address, one request a second (the geocoder spaces them), and
    /// saves each place found. Cancel stops after the current site.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanFindAll))]
    private async Task FindAllMissing()
    {
        if (!CanFindAllMissing) return;
        var sites = _allMissing.Where(m => m.AddressText.Length > 0).ToList();
        if (sites.Count == 0)
        {
            FindAllProgress = "No site without a location has an address to look up.";
            return;
        }

        LocatingSite = null;
        IsFindingAll = true;
        _findAll = new CancellationTokenSource();
        var token = _findAll.Token;
        var found = 0;
        var done = 0;
        var failure = await AttemptAsync(async () =>
        {
            foreach (var site in sites)
            {
                if (token.IsCancellationRequested) break;
                FindAllProgress = $"Looking up {done + 1} of {sites.Count}: {site.Name}…";
                GeocodeResult? result;
                try
                {
                    result = await _geocoder.FindAsync(site.AddressText, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                done++;
                if (result is null) continue;
                SaveCoordinates(site.Site, Math.Round(result.Latitude, 6), Math.Round(result.Longitude, 6));
                found++;
            }
        }, SiteLocationEditorViewModel.Unreachable);

        IsFindingAll = false;
        _findAll.Dispose();
        _findAll = null;
        var notFound = done - found;
        FindAllProgress = failure
                          ?? $"Found {found} of {sites.Count} sites" + (notFound > 0 ? $"; {notFound} not found (check the address, or add the location by hand)" : string.Empty)
                          + (done < sites.Count ? "; stopped" : string.Empty) + ".";
        if (failure is not null && found > 0) FindAllProgress = $"{failure} {found.Plural("site")} found before that were saved.";
        if (found > 0) Reload();
    }

    [RelayCommand]
    private void CancelFindAll() => _findAll?.Cancel();
}
