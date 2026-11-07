using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EditSiteViewModel : PageViewModel
{
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _al1;
    [ObservableProperty] private string? _al2;
    [ObservableProperty] private string? _city;
    [ObservableProperty] private string? _state;
    [ObservableProperty] private string? _zip;
    [ObservableProperty] private string? _photoPath;
    [ObservableProperty] private string? _testStatus;
    [ObservableProperty] private string? _shortcode;
    [ObservableProperty] private string? _facilityName;
    [ObservableProperty] private string? _owner;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(isPhoto))]
    private Bitmap? _photo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public string[] StateOptions => UsStates.All;

    public bool isPhoto => Photo != null;
    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [ObservableProperty] private Sites _site = new();
    private readonly DialogManager _dialog;
    private bool _photoChanged;

    public EditSiteViewModel(Sites site, DialogManager dialog)
    {
        _dialog = dialog;
        Site = site;
        Name = site.Name;
        Al1 = site.AddressLine1;
        Al2 = site.AddressLine2;
        City = site.City;
        State = UsStates.Normalize(site.State);
        Zip = site.ZIP;
        PhotoPath = site.PhotoPath;
        TestStatus = site.CurrentTestStatus;
        Shortcode = site.Shortcode;
        FacilityName = site.FacilityName;
        Owner = site.Owner;

        // Show the current photo (previously the preview stayed empty when editing).
        Photo = ImageService.TryLoad(site.PhotoPath);
    }

    [RelayCommand]
    public void EditFacility()
    {
        var missing = SiteValidation.MissingFields(FacilityName, Name, Al1, City, State, Zip, Shortcode);
        if (missing is not null)
        {
            ValidationMessage = missing;
            return;
        }

        Site.Name = Name?.Trim();
        Site.AddressLine1 = Al1?.Trim();
        Site.AddressLine2 = string.IsNullOrWhiteSpace(Al2) ? null : Al2.Trim();
        Site.City = City?.Trim();
        Site.State = State;
        Site.ZIP = Zip?.Trim();
        Site.CurrentTestStatus = TestStatus;
        Site.Shortcode = Shortcode?.Trim();
        Site.FacilityName = FacilityName?.Trim();
        Site.Owner = Owner?.Trim();

        if (Photo != null && _photoChanged)
            Site.PhotoPath = ImageService.SavePng(Photo, GlobalConfig.assetPath_Sites, $"{Site.Name}_{Site.State}")
                             ?? Site.PhotoPath;

        try
        {
            new EquipmentManager().EditSite(Site);
        }
        catch (SqliteException e)
        {
            ValidationMessage = $"Could not save the site: {e.Message}";
            return;
        }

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

        Photo = bitmap;
        _photoChanged = true;
    }
}
