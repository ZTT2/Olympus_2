using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Add Site / Edit Site dialog: <c>site</c> null adds a site, otherwise that site is edited on a copy that is written back only after the save succeeded. Both cases
/// check the same required fields; an edit also keeps the site's current test status and replaces its photo only when
/// a new one was chosen.
/// </summary>
public partial class SiteEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Sites? _existing;
    private string? _testStatus;
    private bool _photoChanged;

    /// <param name="geocoder">Find from Address's geocoder; default the app's (tests pass one with a fake handler).</param>
    public SiteEditorViewModel(DialogManager dialog, Sites? site, Geocoder? geocoder = null)
    {
        _dialog = dialog;
        _existing = site;
        Location = new SiteLocationEditorViewModel(geocoder ?? Geocoder.ForApp(), () => SiteLocation.Address(Al1, Al2, City, State, Zip));
        ChangedBanner = new RecordChangedBannerViewModel("Sites", site?.SiteID, ReloadFromDatabase);
        if (site is not null) Fill(site);
    }

    /// <summary>"Changed on another computer by …. Reload" while this site is open (3b W6).</summary>
    public RecordChangedBannerViewModel ChangedBanner { get; }

    /// <summary>The Latitude and Longitude fields with Find from Address (the Site Map's pins).</summary>
    public SiteLocationEditorViewModel Location { get; }

    private void Fill(Sites site)
    {
        Name = site.Name;
        Al1 = site.AddressLine1;
        Al2 = site.AddressLine2;
        City = site.City;
        Country = Models.Compliance.RegulationLibrary.FindCode(site.Country)?.Code;
        State = UsStates.Normalize(site.State);
        Zip = site.ZIP;
        _testStatus = site.CurrentTestStatus;
        Shortcode = site.Shortcode;
        FacilityName = site.FacilityName;
        Owner = site.Owner;
        Location.Fill(site.Latitude, site.Longitude);

        // Show the current photo.
        var previous = Photo;
        Photo = ImageService.TryLoad(site.PhotoPath);
        _photoChanged = false;
        if (!ReferenceEquals(previous, Photo)) previous?.Dispose();
    }

    /// <summary>Reload (the banner): the site as it is now in the database; unsaved edits here are dropped.</summary>
    private void ReloadFromDatabase()
    {
        if (_existing?.SiteID is not { } id || EquipmentManager.GetSite(id) is not { } fresh) return;
        _existing.CopyFrom(fresh);
        Fill(fresh);
        ValidationMessage = null;
        FacilityNameError = NameError = Al1Error = CityError = StateError = ZipError = ShortcodeError = null;
    }

    public bool IsNew => _existing is null;
    public bool IsEditing => !IsNew;
    public string DialogTitle => IsNew ? "Add Site" : "Edit Site";

    public string DialogDescription => IsNew
        ? "Enter the site details below."
        : "Update the site details below.";

    public string SaveText => IsNew ? "Add Site" : "Save Changes";
    public LucideIconKind SaveIcon => IsNew ? LucideIconKind.Plus : LucideIconKind.Save;

    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _al1;
    [ObservableProperty] private string? _al2;
    [ObservableProperty] private string? _city;
    [ObservableProperty] private string? _state;
    [ObservableProperty] private string? _zip;
    [ObservableProperty] private string? _shortcode;
    [ObservableProperty] private string? _facilityName;
    [ObservableProperty] private string? _owner;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(isPhoto))]
    private Bitmap? _photo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _facilityNameError;
    [ObservableProperty] private string? _nameError;
    [ObservableProperty] private string? _al1Error;
    [ObservableProperty] private string? _cityError;
    [ObservableProperty] private string? _stateError;
    [ObservableProperty] private string? _zipError;
    [ObservableProperty] private string? _shortcodeError;

    partial void OnFacilityNameChanged(string? value) => FacilityNameError = null;
    partial void OnNameChanged(string? value) { NameError = null; ClearMatches(); }
    partial void OnAl1Changed(string? value) { Al1Error = null; ClearMatches(); }
    partial void OnCityChanged(string? value) => CityError = null;
    partial void OnStateChanged(string? value) => StateError = null;
    partial void OnZipChanged(string? value) { ZipError = null; ClearMatches(); }
    partial void OnShortcodeChanged(string? value) => ShortcodeError = null;

    /// <summary>The site's country as a jurisdiction code; null is the United States (<see cref="Models.Compliance.RegulationLibrary.DefaultCountry"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateOptions), nameof(StateLabel), nameof(CountryTitle), nameof(HasRegions))]
    private string? _country;

    partial void OnCountryChanged(string? value)
    {
        StateError = null;
        if (State is { } state && !StateOptions.Contains(state, StringComparer.OrdinalIgnoreCase)) State = null;
    }

    /// <summary>The countries a site can be in; the picker shows only when there is more than one.</summary>
    public string[] CountryOptions { get; } = Models.Compliance.RegulationLibrary.Countries.Select(c => c.CountryTitle).ToArray();

    public bool HasCountryChoice => CountryOptions.Length > 1;

    /// <summary>The country picker's choice, by its name.</summary>
    public string? CountryTitle
    {
        get => Models.Compliance.RegulationLibrary.FindCode(Country ?? Models.Compliance.RegulationLibrary.DefaultCountry)?.CountryTitle;
        set => Country = Models.Compliance.RegulationLibrary.Countries.FirstOrDefault(c => c.CountryTitle == value)?.Code;
    }

    /// <summary>The states or regions of the site's country (the states and the District of Columbia for the United States).</summary>
    public string[] StateOptions => Models.Compliance.RegulationLibrary.RegionsOf(Country).Select(r => r.Name).ToArray();

    /// <summary>True when the country has regions: then one must be chosen.</summary>
    public bool HasRegions => StateOptions.Length > 0;

    public string StateLabel => (Country ?? Models.Compliance.RegulationLibrary.DefaultCountry) == Models.Compliance.RegulationLibrary.DefaultCountry ? "State *" : "Region *";

    private bool _addAnyway;

    // A lookup that fails must not stop the save: the save reports its own failure.
    private IReadOnlyList<SiteMatch> FindMatches()
    {
        try { return SiteDuplicates.Find(Name, Al1, Zip, EquipmentManager.GetSites()); }
        catch (Microsoft.Data.Sqlite.SqliteException) { return Array.Empty<SiteMatch>(); }
        catch (InvalidOperationException) { return Array.Empty<SiteMatch>(); }
    }

    /// <summary>Existing sites that look like the one being added (Q36); empty when there are none or the user chose Add anyway.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDuplicateMatches), nameof(CanAddAnyway), nameof(DuplicateTitle))]
    private IReadOnlyList<SiteMatch> _duplicateMatches = Array.Empty<SiteMatch>();

    public bool HasDuplicateMatches => DuplicateMatches.Count > 0;

    /// <summary>A site with exactly the same name cannot be added (the name is unique), so Add anyway is hidden then.</summary>
    public bool CanAddAnyway => !DuplicateMatches.Any(m => m.SameName);

    public string DuplicateTitle => DuplicateMatches.Count == 1 ? "This looks like a site you already have" : "These look like sites you already have";

    /// <summary>Set by the Site Workspace: close the dialog and open this existing site (Open it).</summary>
    public Action<int>? OpenExisting { get; set; }

    private void ClearMatches()
    {
        if (DuplicateMatches.Count > 0) DuplicateMatches = Array.Empty<SiteMatch>();
        _addAnyway = false;
    }

    /// <summary>Open it: leave this dialog and show the matching site.</summary>
    [RelayCommand]
    private void OpenMatch(SiteMatch? match)
    {
        if (match?.Site.SiteID is not { } id) return;
        ChangedBanner.Dispose();
        _dialog.Close(this);
        OpenExisting?.Invoke(id);
    }

    /// <summary>Add anyway: save the new site as typed.</summary>
    [RelayCommand]
    private void AddAnyway()
    {
        _addAnyway = true;
        DuplicateMatches = Array.Empty<SiteMatch>();
        Save();
    }

    public bool isPhoto => Photo != null;
    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [RelayCommand]
    public void Save()
    {
        FacilityNameError = NameError = Al1Error = CityError = StateError = ZipError = ShortcodeError = null;
        // The NOT NULL columns of the Sites table.
        var required = new RequiredFields()
            .Need("Parent Facility", FacilityName, e => FacilityNameError = e)
            .Need("Site Name", Name, e => NameError = e)
            .Need("Address Line 1", Al1, e => Al1Error = e)
            .Need("City", City, e => CityError = e);
        if (HasRegions) required.Need(StateLabel.TrimEnd('*', ' '), State, e => StateError = e);   // a country without regions has no state to choose
        required.Need("ZIP", Zip, e => ZipError = e)
            .Need("Shortcode", Shortcode, e => ShortcodeError = e);
        if (required.Message is { } missing)
        {
            ValidationMessage = missing;
            required.ShowFieldErrors();
            return;
        }

        if (!Location.TryRead(out var latitude, out var longitude))
        {
            ValidationMessage = Location.LatitudeError ?? Location.LongitudeError;
            return;
        }

        // Q36: a new site that looks like one already there is shown first; Add anyway goes on, it never blocks.
        if (IsNew && !_addAnyway)
        {
            var matches = FindMatches();
            if (matches.Count > 0)
            {
                DuplicateMatches = matches;
                if (matches.FirstOrDefault(m => m.SameName) is { } same) ValidationMessage = NameError = $"A site named {same.Site.Name} already exists.";   // the name is unique: it cannot be added anyway
                return;
            }
        }

        // Work on a copy: the site in the list changes only after the save succeeded.
        var site = _existing?.Clone() ?? new Sites();
        site.Name = Name?.Trim();
        site.AddressLine1 = Al1?.Trim();
        site.AddressLine2 = Al2.NullIfBlank();
        site.City = City?.Trim();
        site.State = HasRegions ? State : null;
        site.Country = Country is null || Country == Models.Compliance.RegulationLibrary.DefaultCountry ? null : Country;
        site.ZIP = Zip?.Trim();
        site.Shortcode = Shortcode?.Trim();
        site.FacilityName = FacilityName?.Trim();
        site.Owner = Owner?.Trim();
        site.Latitude = latitude;
        site.Longitude = longitude;
        if (!IsNew) site.CurrentTestStatus = _testStatus;

        // A new file name for each new photo: a refused or failed save never replaces another site's photo file.
        var previousPhoto = site.PhotoPath;
        string? newPhoto = null;
        if (Photo != null && _photoChanged)
        {
            // A photo that can't be saved keeps the old one and stops the save, so the user knows.
            var photoFailure = Attempt(() => site.PhotoPath = newPhoto = ImageService.SavePng(Photo, GlobalConfig.assetPath_Sites,
                    $"{site.Name}_{site.State}_{Guid.NewGuid().ToString("N")[..8]}"),
                "Could not save the site photo.");
            if (photoFailure is not null)
            {
                ValidationMessage = photoFailure;
                return;
            }
        }

        var duplicate = false;
        ValidationMessage = Attempt(() =>
        {
            duplicate = IsNew ? !EquipmentManager.AddSite(site) : !EquipmentManager.EditSite(site);
        }, "Could not save the site.");
        if (duplicate) ValidationMessage = NameError = $"A site named {site.Name} already exists.";
        if (ValidationMessage is not null)
        {
            ImageService.DeleteStored(newPhoto, GlobalConfig.assetPath_Sites);
            return;
        }

        _existing?.CopyFrom(site);

        // The replaced photo's file goes, unless another site still shows it.
        if (newPhoto is not null && previousPhoto is not null && previousPhoto != newPhoto
            && !EquipmentManager.GetSites().Any(s => s.SiteID != site.SiteID && s.PhotoPath == previousPhoto))
            ImageService.DeleteStored(previousPhoto, GlobalConfig.assetPath_Sites);

        ChangedBanner.Dispose();
        if (SheetClose is { } close) close(true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    public void Cancel()
    {
        ChangedBanner.Dispose();
        if (SheetClose is { } close) close(false);
        else _dialog.Close(this);
    }

    /// <summary>
    /// Set when the editor is shown in the Site Workspace's side sheet (SWS-01) instead of as a dialog: it closes the sheet, true
    /// after a save.
    /// </summary>
    public Action<bool>? SheetClose { get; set; }

    [RelayCommand]
    public async Task LoadImage(Control? anchor)
    {
        var bitmap = await ImageService.PickImageAsync(anchor, "Select Site Image");
        if (bitmap is null)
            return;

        SetPhoto(bitmap);
    }

    /// <summary>A new photo chosen for the site (saved with the site).</summary>
    internal void SetPhoto(Bitmap bitmap)
    {
        var previous = Photo;
        Photo = bitmap;
        _photoChanged = true;
        if (!ReferenceEquals(previous, bitmap)) previous?.Dispose();   // the view shows the new one by now
    }
}
