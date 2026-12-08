using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services.Maps;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Latitude and Longitude fields of a site (glossary: Site location), in the site editor and the Site Map's Add
/// location panel, with Find from Address: on a click only, the site's address (and nothing else) goes to OpenStreetMap
/// Nominatim; the place found is shown with Use This Location, and only then fills the fields.
/// </summary>
public partial class SiteLocationEditorViewModel : ViewModelBase
{
    public const string NoAddress = "Enter the site's address first.";
    public const string NothingFound = "No place was found for this address. Check it, or enter the coordinates.";
    public const string Unreachable = "Could not reach OpenStreetMap to look up the address.";

    private readonly Geocoder _geocoder;
    private readonly Func<string> _address;

    /// <param name="geocoder">The geocoder (the app's one, or a test's with a fake handler).</param>
    /// <param name="address">The address to look up, read when Find from Address is clicked.</param>
    public SiteLocationEditorViewModel(Geocoder geocoder, Func<string> address)
    {
        _geocoder = geocoder;
        _address = address;
    }

    [ObservableProperty] private string? _latitudeText;
    [ObservableProperty] private string? _longitudeText;
    [ObservableProperty] private string? _latitudeError;
    [ObservableProperty] private string? _longitudeError;

    /// <summary>Find from Address is waiting for an answer.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindFromAddressCommand))]
    private bool _isFinding;

    /// <summary>Why the last lookup gave nothing (no address, nothing found, no connection).</summary>
    [ObservableProperty] private string? _findMessage;

    /// <summary>The place the last lookup found, waiting for Use This Location or Discard.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFound))]
    [NotifyPropertyChangedFor(nameof(FoundText))]
    private GeocodeResult? _found;

    public bool HasFound => Found is not null;

    public string FoundText => Found is { } f
        ? $"Found: {f.DisplayName ?? "a place"} ({SiteLocation.Text(Math.Round(f.Latitude, 6))}, {SiteLocation.Text(Math.Round(f.Longitude, 6))})"
        : string.Empty;

    partial void OnLatitudeTextChanged(string? value) => LatitudeError = LongitudeError = null;
    partial void OnLongitudeTextChanged(string? value) => LatitudeError = LongitudeError = null;

    /// <summary>Shows stored coordinates in the fields.</summary>
    public void Fill(double? latitude, double? longitude)
    {
        LatitudeText = SiteLocation.Text(latitude);
        LongitudeText = SiteLocation.Text(longitude);
        Found = null;
        FindMessage = null;
    }

    /// <summary>Reads the fields; false (with the message under the field it is about) when they can't be saved.</summary>
    public bool TryRead(out double? latitude, out double? longitude)
    {
        var (lat, lon, problem, aboutLongitude) = SiteLocation.Read(LatitudeText, LongitudeText);
        latitude = lat;
        longitude = lon;
        LatitudeError = problem is not null && !aboutLongitude ? problem : null;
        LongitudeError = problem is not null && aboutLongitude ? problem : null;
        return problem is null;
    }

    private bool CanFind => !IsFinding;

    /// <summary>Looks the site's address up (one request, spaced by the geocoder) and shows what it found.</summary>
    [RelayCommand(CanExecute = nameof(CanFind))]
    public async Task FindFromAddress()
    {
        FindMessage = null;
        Found = null;
        var address = _address();
        if (string.IsNullOrWhiteSpace(address))
        {
            FindMessage = NoAddress;
            return;
        }

        IsFinding = true;
        GeocodeResult? result = null;
        var failure = await AttemptAsync(async () => result = await _geocoder.FindAsync(address), Unreachable);
        IsFinding = false;
        if (failure is not null) FindMessage = Unreachable;
        else if (result is null) FindMessage = NothingFound;
        else Found = result;
    }

    /// <summary>Puts the place found into the fields (saved with the site).</summary>
    [RelayCommand]
    public void UseFound()
    {
        if (Found is not { } found) return;
        LatitudeText = SiteLocation.Text(Math.Round(found.Latitude, 6));
        LongitudeText = SiteLocation.Text(Math.Round(found.Longitude, 6));
        Found = null;
    }

    [RelayCommand]
    public void DiscardFound() => Found = null;
}
