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

public partial class AddSiteViewModel(DialogManager dialogManager) : PageViewModel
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

    public Action? RequestClose { get; set; }

    [RelayCommand]
    public void AddFacility()
    {
        var missing = SiteValidation.MissingFields(FacilityName, Name, Al1, City, State, Zip, Shortcode);
        if (missing is not null)
        {
            ValidationMessage = missing;
            return;
        }

        var site = new Sites
        {
            Name = Name?.Trim(),
            FacilityName = FacilityName?.Trim(),
            AddressLine1 = Al1?.Trim(),
            AddressLine2 = string.IsNullOrWhiteSpace(Al2) ? null : Al2.Trim(),
            City = City?.Trim(),
            State = State,
            ZIP = Zip?.Trim(),
            Shortcode = Shortcode?.Trim(),
            Owner = Owner?.Trim()
        };

        if (Photo != null)
            site.PhotoPath = ImageService.SavePng(Photo, GlobalConfig.assetPath_Sites, $"{site.Name}_{site.State}");

        try
        {
            new EquipmentManager().AddSite(site);
        }
        catch (SqliteException e)
        {
            ValidationMessage = $"Could not save the site: {e.Message}";
            return;
        }

        dialogManager.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    public void Cancel()
    {
        dialogManager.Close(this);
    }

    [RelayCommand]
    public async Task LoadImage(Control? anchor)
    {
        var bitmap = await ImageService.PickImageAsync(anchor, "Select Site Image");
        if (bitmap is null)
            return;

        Photo = bitmap;
        PhotoPath = "selected";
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
