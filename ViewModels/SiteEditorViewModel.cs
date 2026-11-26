using System;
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
    private readonly string? _testStatus;
    private bool _photoChanged;

    public SiteEditorViewModel(DialogManager dialog, Sites? site)
    {
        _dialog = dialog;
        _existing = site;
        if (site is null) return;

        _name = site.Name;
        _al1 = site.AddressLine1;
        _al2 = site.AddressLine2;
        _city = site.City;
        _state = UsStates.Normalize(site.State);
        _zip = site.ZIP;
        _testStatus = site.CurrentTestStatus;
        _shortcode = site.Shortcode;
        _facilityName = site.FacilityName;
        _owner = site.Owner;

        // Show the current photo.
        _photo = ImageService.TryLoad(site.PhotoPath);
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
    partial void OnNameChanged(string? value) => NameError = null;
    partial void OnAl1Changed(string? value) => Al1Error = null;
    partial void OnCityChanged(string? value) => CityError = null;
    partial void OnStateChanged(string? value) => StateError = null;
    partial void OnZipChanged(string? value) => ZipError = null;
    partial void OnShortcodeChanged(string? value) => ShortcodeError = null;

    public string[] StateOptions => UsStates.All;

    public bool isPhoto => Photo != null;
    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [RelayCommand]
    public void Save()
    {
        FacilityNameError = NameError = Al1Error = CityError = StateError = ZipError = ShortcodeError = null;
        var missing = SiteValidation.MissingFields(FacilityName, Name, Al1, City, State, Zip, Shortcode);
        if (missing is not null)
        {
            ValidationMessage = missing;
            if (string.IsNullOrWhiteSpace(FacilityName)) FacilityNameError = "Required: Parent Facility";
            if (string.IsNullOrWhiteSpace(Name)) NameError = "Required: Site Name";
            if (string.IsNullOrWhiteSpace(Al1)) Al1Error = "Required: Address Line 1";
            if (string.IsNullOrWhiteSpace(City)) CityError = "Required: City";
            if (string.IsNullOrWhiteSpace(State)) StateError = "Required: State";
            if (string.IsNullOrWhiteSpace(Zip)) ZipError = "Required: ZIP";
            if (string.IsNullOrWhiteSpace(Shortcode)) ShortcodeError = "Required: Shortcode";
            return;
        }

        // Work on a copy: the site in the list changes only after the save succeeded.
        var site = _existing?.Clone() ?? new Sites();
        site.Name = Name?.Trim();
        site.AddressLine1 = Al1?.Trim();
        site.AddressLine2 = string.IsNullOrWhiteSpace(Al2) ? null : Al2.Trim();
        site.City = City?.Trim();
        site.State = State;
        site.ZIP = Zip?.Trim();
        site.Shortcode = Shortcode?.Trim();
        site.FacilityName = FacilityName?.Trim();
        site.Owner = Owner?.Trim();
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
            ImageService.DeleteStored(newPhoto);
            return;
        }

        _existing?.CopyFrom(site);

        // The replaced photo's file goes, unless another site still shows it.
        if (newPhoto is not null && previousPhoto is not null && previousPhoto != newPhoto
            && !EquipmentManager.GetSites().Any(s => s.SiteID != site.SiteID && s.PhotoPath == previousPhoto))
            ImageService.DeleteStored(previousPhoto);

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    public void Cancel()
    {
        _dialog.Close(this);
    }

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
        Photo = bitmap;
        _photoChanged = true;
    }
}

/// <summary>Required-field checks matching the NOT NULL columns of the Sites table.</summary>
internal static class SiteValidation
{
    public static string? MissingFields(string? facility, string? name, string? address1, string? city,
        string? state, string? zip, string? shortcode)
    {
        var missing = new System.Collections.Generic.List<string>();
        if (string.IsNullOrWhiteSpace(facility)) missing.Add("Parent Facility");
        if (string.IsNullOrWhiteSpace(name)) missing.Add("Site Name");
        if (string.IsNullOrWhiteSpace(address1)) missing.Add("Address Line 1");
        if (string.IsNullOrWhiteSpace(city)) missing.Add("City");
        if (string.IsNullOrWhiteSpace(state)) missing.Add("State");
        if (string.IsNullOrWhiteSpace(zip)) missing.Add("ZIP");
        if (string.IsNullOrWhiteSpace(shortcode)) missing.Add("Shortcode");
        return missing.Count == 0 ? null : "Required: " + string.Join(", ", missing);
    }
}
