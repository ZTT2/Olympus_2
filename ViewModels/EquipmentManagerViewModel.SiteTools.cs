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
    }

    /// <summary>Shows the site's contacts (editable on the Equipment Manager, read-only for clients).</summary>
    [RelayCommand]
    private void ManageContacts()
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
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
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var units = UnitList.Where(u => u.SiteID == site.SiteID).ToList();
        await ExportCsv(anchor, "Export units", $"{GlobalConfig.SafeFileName(site.Name, "Site")}_units.csv",
            () => CsvWriter.UnitList(units));
    }

    /// <summary>Every completed result for the selected site's units (or the selected unit), one row per result.</summary>
    [RelayCommand]
    private async Task ExportResultsCsv(Control? anchor)
    {
        if (Source.RowSelection?.SelectedItem is not { } site) return;
        var unit = SelectedUnitItem;
        var ids = unit?.id is { } one ? new List<int> { one } : UnitList.Where(u => u.SiteID == site.SiteID && u.id is not null).Select(u => u.id!.Value).ToList();
        var name = unit is null ? GlobalConfig.SafeFileName(site.Name, "Site") : GlobalConfig.SafeFileName(ExportService.UnitLabel(unit), "Unit");
        await ExportCsv(anchor, "Export test results", $"{name}_results.csv", () => CsvWriter.Results(ids));
    }

    private async Task ExportCsv(Control? anchor, string title, string fileName, Func<string> build)
    {
        try
        {
            // A byte-order mark lets Excel read accented names and units (µGy, °) correctly.
            var saved = await ExportService.SaveAsync(anchor, title, fileName, ExportService.CsvFile,
                () => Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(build())).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }
        catch (Exception e)
        {
            // Async, so it can't go through Try: same logging and message rules as Attempt.
            const string fallback = "Could not export.";
            LogService.Error($"{nameof(EquipmentManagerViewModel)}: {fallback}", e);
            NotifyUser("Export", UserMessages.For(e, fallback), false);
        }
    }

    // ------------------------------------------------------------- site visits

    /// <summary>The site whose visit plan comes back after each test (null when no visit is under way).</summary>
    private int? _visitSiteId;

    /// <summary>Opens today's visit plan for the selected site.</summary>
    [RelayCommand]
    private void PlanSiteVisit()
    {
        if (IsReadOnly || Source.RowSelection?.SelectedItem is not { } site) return;
        _visitSiteId = site.SiteID;
        ShowVisit(site);
    }

    private void ShowVisit(Sites site)
    {
        var visit = new SiteVisitViewModel(Dialog, site, unit =>
        {
            Reveal(unit.SiteID, unit.id, 1);
            if (Testing.NewTestCommand.CanExecute(null)) Testing.NewTestCommand.Execute(null);
        });
        Dialog.CreateDialog(visit).WithCancelCallback(() => { }).Dismissible().Show();
    }

    /// <summary>After a test during a visit, the plan comes back with what is left (or ends when nothing is).</summary>
    private void ContinueVisit()
    {
        if (_visitSiteId is not { } siteId || SiteList.FirstOrDefault(s => s.SiteID == siteId) is not { } site) return;
        if (SiteVisit.Plan(siteId, DateTime.Today).Count == 0)
        {
            _visitSiteId = null;
            NotifyUser("Site visit", $"Every unit due at {site.Name} has been tested. Export the visit report from Plan Visit.");
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowVisit(site), Avalonia.Threading.DispatcherPriority.Background);
    }
}
