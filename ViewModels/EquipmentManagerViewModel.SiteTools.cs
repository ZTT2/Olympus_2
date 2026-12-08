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

    // ------------------------------------------------------------- site visits

    /// <summary>
    /// The site whose visit plan comes back after the test started from it (null otherwise). Set only when the plan starts a
    /// test and cleared when the plan is shown again, so a plan closed without a test stays closed (A17-20).
    /// </summary>
    private int? _visitSiteId;

    /// <summary>Opens today's visit plan for the selected site.</summary>
    [RelayCommand]
    private void PlanSiteVisit()
    {
        if (IsReadOnly || SelectedSite is not { } site) return;
        ShowVisit(site);
    }

    private bool _watchingCancelledTests;

    private void ShowVisit(Sites site)
    {
        _visitSiteId = null;
        if (!_watchingCancelledTests)
        {
            // A test started from the plan and then cancelled ends the visit too: a later change elsewhere must not bring the plan back.
            Testing.EditorCancelled += () => _visitSiteId = null;
            _watchingCancelledTests = true;
        }
        var visit = new SiteVisitViewModel(Dialog, site, unit =>
        {
            _visitSiteId = site.SiteID;
            Reveal(unit.SiteID, unit.id, 1);
            if (unit.id is { } unitId) Testing.StartNewTest(unitId);
        }, changed: Testing.Refresh, startSurvey: () => ShowSurvey(site));
        Dialog.CreateDialog(visit).WithCancelCallback(() => { }).Dismissible().Show();
    }

    /// <summary>Start Survey (the site visit plan, the Site Workspace, the search box): the survey of the selected site.</summary>
    [RelayCommand]
    private void StartSurvey()
    {
        if (IsReadOnly || !ClientAccess.CanEdit(Olympus_2.Data.GlobalConfig.currentUser) || SelectedSite is not { } site) return;
        ShowSurvey(site);
    }

    /// <summary>Test seam: the survey last opened.</summary>
    internal SiteSurveyViewModel? Survey { get; private set; }

    /// <summary>Shows the survey of a site over the page; the unit on screen re-reads its tests when it closes.</summary>
    private void ShowSurvey(Sites site)
    {
        _visitSiteId = null;
        var survey = new SiteSurveyViewModel(Dialog, site, closed: () =>
        {
            Survey = null;
            if (Testing.HasUnit) Testing.Refresh();
        });
        Survey = survey;
        Dialog.CreateDialog(survey).WithCancelCallback(() => { }).Show();
    }

    /// <summary>After a test started from the plan, the plan comes back with what is left (or ends when nothing is).</summary>
    private void ContinueVisit()
    {
        if (_visitSiteId is not { } siteId || SelectedSite?.SiteID != siteId ||
            SiteList.FirstOrDefault(s => s.SiteID == siteId) is not { } site) return;
        _visitSiteId = null;   // once per test: the plan shown next arms it again when it starts the next test
        if (SiteVisit.Plan(siteId, DateTime.Today).Count == 0)
        {
            NotifyUser("Site visit", $"Every unit due at {site.Name} has been tested. Export the visit report from Plan Visit.");
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowVisit(site), Avalonia.Threading.DispatcherPriority.Background);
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
