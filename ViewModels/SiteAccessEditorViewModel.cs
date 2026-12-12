using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Edit Access and Rules… (SWS.02): a site's parking, badge or escort, PPE, MRI zone rules, best contact hours, door codes and room
/// availability, shown on the site's Overview, the visit's Choose units step and the pre-visit briefing sheet.
/// </summary>
public partial class SiteAccessEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _siteId;

    public SiteAccessEditorViewModel(DialogManager dialog, Sites site, SiteAccessInfo current)
    {
        _dialog = dialog;
        _siteId = site.SiteID ?? 0;
        Lead = site.Name ?? "Site";
        _parking = current.Parking;
        _entry = current.Entry;
        _ppe = current.Ppe;
        _mriRules = current.MriRules;
        _contactHours = current.ContactHours;
        _doorCodes = current.DoorCodes;
        _roomHours = current.RoomHours;
    }

    public string Lead { get; }

    [ObservableProperty] private string? _parking;
    [ObservableProperty] private string? _entry;
    [ObservableProperty] private string? _ppe;
    [ObservableProperty] private string? _mriRules;
    [ObservableProperty] private string? _contactHours;
    [ObservableProperty] private string? _doorCodes;
    [ObservableProperty] private string? _roomHours;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>What was saved (the caller shows it at once).</summary>
    public SiteAccessInfo Result => new(_siteId, Parking, Entry, Ppe, MriRules, ContactHours, DoorCodes, RoomHours);

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (Attempt(() => SiteAccess.Save(Result), "Could not save the access and rules.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
