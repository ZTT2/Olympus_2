using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    // ------------------------------------------------------------- points of contact

    /// <summary>The selected site's contacts, primary first.</summary>
    public BulkObservableCollection<SiteContact> Contacts { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasContact), nameof(HasNoContact))]
    private SiteContact? _primaryContact;

    public bool HasContact => PrimaryContact is not null;
    public bool HasNoContact => FacilitySelected && PrimaryContact is null;

    [ObservableProperty] private string? _otherContactsText;

    /// <summary>The site the contacts were last loaded for.</summary>
    private int? _contactsSiteId;

    private void LoadContacts(Sites? site)
    {
        var siteId = site?.SiteID;
        if (_contactsSiteId != siteId)
        {
            _contactsSiteId = siteId;   // the contacts of another site must never stay on screen
            Contacts.Clear();
            ShowContacts();
        }

        if (siteId is not { } id)
        {
            Loading.Forget("the site's contacts");
            ShowContacts();
            return;
        }

        _ = Loading.Run("the site's contacts", () => SiteContacts.ForSite(id), contacts =>
        {
            Contacts.ReplaceAll(contacts);
            ShowContacts();
        });
    }

    private void ShowContacts()
    {
        PrimaryContact = Contacts.FirstOrDefault(c => c.IsPrimary) ?? Contacts.FirstOrDefault();
        OtherContactsText = Contacts.Count > 1 ? $"+{Contacts.Count - 1} more" : null;
        OnPropertyChanged(nameof(HasNoContact));
        UpdateBandContact();
    }

    /// <summary>Shows the site's contacts (editable on the Equipment Manager, read-only for clients).</summary>
    [RelayCommand]
    private void ManageContacts()
    {
        if (SelectedSite is not { } site) return;
        var contacts = new SiteContactsViewModel(Dialog, site, IsReadOnly);
        Dialog.CreateDialog(contacts)
            .WithSuccessCallback(_ => LoadContacts(site))
            .Dismissible()
            .Show();
    }

    // ------------------------------------------------------------- exports

    /// <summary>The selected site's units as a spreadsheet (CSV opens in Excel).</summary>
    [RelayCommand]
    private async Task ExportUnitsCsv(Control? anchor)
    {
        if (SelectedSite is not { } site) return;
        var units = UnitList.Where(u => u.SiteID == site.SiteID).ToList();
        await ExportCsv(anchor, "Export units", $"{GlobalConfig.SafeFileName(site.Name, "Site")}_units.csv",
            () => CsvWriter.UnitList(units));
    }

    /// <summary>Every completed result for the selected site's units (or the selected unit), one row per result.</summary>
    [RelayCommand]
    private async Task ExportResultsCsv(Control? anchor)
    {
        if (SelectedSite is not { } site) return;
        var unit = SelectedUnitItem;
        var ids = unit?.id is { } one ? new List<int> { one } : UnitList.Where(u => u.SiteID == site.SiteID && u.id is not null).Select(u => u.id!.Value).ToList();
        var name = unit is null ? GlobalConfig.SafeFileName(site.Name, "Site") : GlobalConfig.SafeFileName(ExportService.UnitLabel(unit), "Unit");
        await ExportCsv(anchor, "Export test results", $"{name}_results.csv", () => CsvWriter.Results(ids));
    }

    private async Task ExportCsv(Control? anchor, string title, string fileName, Func<string> build)
    {
        await TryAsync("Export", async () =>
        {
            // A byte-order mark lets Excel read accented names and units (µGy, °) correctly.
            var saved = await ExportService.SaveAsync(anchor, title, fileName, ExportService.CsvFile,
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(build())).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not export.");
    }

    /// <summary>Annual Summary… (site ⋯ menu): the annual summary PDF of the selected site.</summary>
    [RelayCommand]
    private void ShowAnnualSummary()
    {
        if (SelectedSite is not { } site) return;
        SiteAnnualExportViewModel.Show(Dialog, site, SiteAnnualExportKind.Summary, (t, m) => NotifyUser(t, m));
    }

    /// <summary>Regulatory Pack… is for physicists and administrators on the editable page (not the Client Report Viewer).</summary>
    public bool CanSaveRegulatoryPack => !IsReadOnly && ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>Regulatory Pack… (site ⋯ menu): the regulatory pack ZIP of the selected site.</summary>
    [RelayCommand]
    private void ShowRegulatoryPack()
    {
        if (!CanSaveRegulatoryPack || SelectedSite is not { } site) return;
        SiteAnnualExportViewModel.Show(Dialog, site, SiteAnnualExportKind.Pack, (t, m) => NotifyUser(t, m));
    }
}

public partial class EquipmentManagerViewModel
{
    /// <summary>
    /// The site band's "Open in Site Workspace" (the Site Workspace decision): shown while a shell listens and the page can edit
    /// (the Client Report Viewer has no workspace).
    /// </summary>
    public bool CanOpenSiteWorkspace => !IsReadOnly && SiteWorkspaceNavigator.IsAvailable;

    public string OpenSiteWorkspaceTip => UnitSelected
        ? "Open the selected unit in the Site Workspace: its tests, follow-ups and reports in one place"
        : "Open this site in the Site Workspace: its units, tests, follow-ups, dose reports and shielding in one place";

    partial void OnUnitSelectedChanged(bool value) => OnPropertyChanged(nameof(OpenSiteWorkspaceTip));

    /// <summary>Opens the open site, or its selected unit, in the Site Workspace.</summary>
    [RelayCommand]
    private void OpenInSiteWorkspace()
    {
        if (!CanOpenSiteWorkspace || SelectedSiteId is not { } siteId) return;
        SiteWorkspaceNavigator.Open(siteId, UnitSelected ? SelectedUnitItem?.id : null);
    }
}
