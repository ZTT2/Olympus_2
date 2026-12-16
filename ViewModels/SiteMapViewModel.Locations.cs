using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services.Maps;

namespace Olympus_2.ViewModels;

/// <summary>Find All Missing on the Site Map (administrators): every site without a location looked up from its address.</summary>
public sealed partial class SiteMapViewModel
{
    private CancellationTokenSource? _findAll;

    /// <summary>Find All Missing is for administrators: it looks up every site without coordinates, one a second.</summary>
    public bool CanFindAllMissing => _viewer.IsAdministrator;

    /// <summary>Find All Missing is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindAllMissingCommand))]
    private bool _isFindingAll;

    /// <summary>"Looking up 3 of 12…" while Find All Missing runs, then what it found.</summary>
    [ObservableProperty] private string? _findAllProgress;

    /// <summary>The idle lock ended the run under way.</summary>
    private bool _stoppedByLock;

    private bool CanFindAll => !IsFindingAll;

    /// <summary>
    /// Looks up every site without coordinates that has an address, one request a second (the geocoder spaces them), and
    /// saves each place found; a site that got a location meanwhile keeps it. Stop and the idle lock end it; what was found stays saved.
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

        CancelPlacing();
        NextToPlace = null;
        IsFindingAll = true;
        _stoppedByLock = false;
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
                if (result is null || token.IsCancellationRequested) continue;
                if (SaveFound(site.Site, result)) found++;
            }
        }, SiteLocationEditorViewModel.Unreachable);

        IsFindingAll = false;
        _findAll.Dispose();
        _findAll = null;
        var notFound = done - found;
        FindAllProgress = failure
                          ?? $"Found {found} of {sites.Count} sites" + (notFound > 0 ? $"; {notFound} not found (check the address, or add the location by hand)" : string.Empty)
                          + (done < sites.Count ? _stoppedByLock ? "; stopped because Olympus locked" : "; stopped" : string.Empty) + ".";
        if (failure is not null && found > 0) FindAllProgress = $"{failure} {found.Plural("site")} found before that were saved.";
        if (found > 0 && !IsClosed) ReadAgain();
    }

    /// <summary>Saves a place found; false when the site got a location from somebody else meanwhile (that one stays).</summary>
    private bool SaveFound(Sites site, GeocodeResult place)
    {
        try
        {
            EquipmentManager.SetSiteLocation(site.SiteID!.Value,
                new SiteCoordinates(SiteLocation.Rounded(place.Latitude), SiteLocation.Rounded(place.Longitude)), onlyIf: default(SiteCoordinates));
        }
        catch (InvalidOperationException e) when (e.Message == EquipmentManager.LocationChangedSince)
        {
            return false;
        }
        Changed = true;
        return true;
    }

    [RelayCommand]
    private void CancelFindAll() => _findAll?.Cancel();

    /// <summary>The idle lock has hidden the window: nothing is looked up or saved for an account that is not there.</summary>
    public void OnCovered()
    {
        if (_findAll is null || IsClosed) return;
        _stoppedByLock = true;
        _findAll.Cancel();
    }
}
