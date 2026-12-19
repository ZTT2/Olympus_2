using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Client Report Viewer: the Equipment Manager's layout, read-only. Clients see only the sites
/// assigned to them on the Admin page, and only those sites' units, shielding designs and reports.
/// Administrators and physicists see every site (for checking what clients see).
/// <para>Wave 7 (CRV-01..10): the client page header (site scope chip, Request a visit Ctrl+N, Request a retest of the unit), the
/// only or last site opened straight away, site tabs (Units, Dose reports, Requests, Contacts), the units' filter bar, the client
/// unit tabs (Overview, Test reports, Documents, Images, Trends) read when opened, and requests in a side sheet.</para>
/// </summary>
public sealed partial class ClientReportViewerViewModel : EquipmentManagerViewModel, ITabShortcutPage
{
    public override bool IsReadOnly => true;

    /// <summary>True when embedded inside the unified Client Portal (hides the duplicate outer PageHeader).</summary>
    [ObservableProperty] private bool _isHostedInPortal;

    public ClientReportViewerViewModel()
    {
        SetUpUnitFilters();
        Contacts.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ContactCount));
        Testing.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UnitTestingViewModel.SessionCount)) OnPropertyChanged(nameof(TestReportCount));
        };
        Testing.ReportAcknowledged += () => LoadSiteData(_doseReportsSiteId);   // the summary changes
        PropertyChanged += (_, e) =>
        {
            // The site opened from the picker is the one to come back to (CRV-02).
            if (e.PropertyName != nameof(IsSiteOpen)) return;
            OnPropertyChanged(nameof(HeaderVisitCommand));
            if (IsSiteOpen && _doseReportsSiteId is { } id) ClientReportViewerStore.SaveLastSite(id);
        };
    }

    protected override IReadOnlySet<int>? VisibleSiteIds() => ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);

    /// <summary>True for client accounts (whose sites are limited); false for physicists and administrators.</summary>
    public bool IsClient => GlobalConfig.currentUser is { CanUsePhysicistApplications: false };

    /// <summary>The page header's lead (CRV-01, the same words as the Client Dashboard's).</summary>
    public const string Lead = "Reports and results for your units, from your medical physicist.";

    /// <summary>What this page shows, at the top of the sites list.</summary>
    public string ScopeText => (IsClient, SiteList.Count) switch
    {
        (true, 0) => "No sites have been assigned to your account yet. Please contact your medical physicist.",
        (true, 1) => "Showing the site assigned to your account.",
        (true, var n) => $"Showing the {n} sites assigned to your account.",
        _ => "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page."
    };

    /// <summary>"All my sites" in the header menu: only when there is more than one site to pick from.</summary>
    public bool HasSeveralSites => SiteList.Count > 1;

    // ------------------------------------------------------------- site tabs (CRV-03)

    public const int UnitsSiteTab = 0;
    public const int DoseReportsSiteTab = 1;
    public const int RequestsSiteTab = 2;
    public const int ContactsSiteTab = 3;

    /// <summary>The open site's tab: Units, Dose reports, Requests or Contacts.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowUnits), nameof(ShowDosimetry), nameof(ViewMode))]
    private int _siteTabIndex;

    partial void OnSiteTabIndexChanged(int value)
    {
        if (value == DoseReportsSiteTab) LoadDoseReports();
        if (value == DocumentsSiteTab) LoadSharedDocuments();
    }

    public const string UnitsMode = "Units";
    public const string DosimetryMode = "Dose reports";

    /// <summary>The older name of the Units and Dose reports tabs (kept for callers that set it).</summary>
    public string ViewMode
    {
        get => SiteTabIndex == DoseReportsSiteTab ? DosimetryMode : UnitsMode;
        set => SiteTabIndex = value == DosimetryMode ? DoseReportsSiteTab : UnitsSiteTab;
    }

    public bool ShowUnits => SiteTabIndex == UnitsSiteTab;
    public bool ShowDosimetry => SiteTabIndex == DoseReportsSiteTab;

    public int ContactCount => Contacts.Count;

    /// <summary>The header menu's Contacts: the site's Contacts tab.</summary>
    [RelayCommand]
    private void ShowContactsTab() => SiteTabIndex = ContactsSiteTab;

    public bool SelectTab(int index)
    {
        if (!IsSiteOpen || index < 0 || index > ContactsSiteTab) return false;
        SiteTabIndex = index;
        return true;
    }

    // ------------------------------------------------------------- dose reports, read when their tab opens (CRV-06)

    public BulkObservableCollection<DoseReportDisplay> DoseReports { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedDoseReport))]
    private DoseReportDisplay? _selectedDoseReport;

    public bool HasSelectedDoseReport => SelectedDoseReport is not null;

    /// <summary>The site's dose reports have been read (the tab's count and empty state wait for it).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNoDoseReports), nameof(DoseReportsLoading), nameof(DoseReportCount))]
    private bool _doseReportsRead;

    public bool HasNoDoseReports => FacilitySelected && DoseReportsRead && DoseReports.Count == 0;

    /// <summary>Skeleton rows while the dose reports are read.</summary>
    public bool DoseReportsLoading => FacilitySelected && !DoseReportsRead;

    /// <summary>The Dose reports tab's count; null (no number) until they are read.</summary>
    public int? DoseReportCount => DoseReportsRead ? DoseReports.Count : null;

    private int? _doseReportsSiteId;

    protected override void OnSiteSelected(Sites? site)
    {
        // Only sites this account may see are ever selectable, so the reports follow the same rule.
        var siteId = site?.SiteID;
        ResetSharedDocuments(siteId);   // RES.14: another site's shared documents never stay on screen
        if (_doseReportsSiteId != siteId)
        {
            _doseReportsSiteId = siteId;
            DoseReports.Clear();   // the reports of another site must never stay on screen
            SelectedDoseReport = null;
            DoseReportsRead = false;
        }

        if (siteId is not { } id)
        {
            Loading.Forget("the dose reports");
            LoadSiteData(null);
            return;
        }

        if (IsSiteOpen) ClientReportViewerStore.SaveLastSite(id);
        if (SiteTabIndex == DoseReportsSiteTab) LoadDoseReports();
        if (SiteTabIndex == DocumentsSiteTab) LoadSharedDocuments();
        LoadSiteData(id);
    }

    private void LoadDoseReports()
    {
        if (_doseReportsSiteId is not { } id || DoseReportsRead) return;
        _ = Loading.Run("the dose reports", () => Olympus_2.Models.Dosimetry.DoseReports.ForSites(new[] { id }), reports =>
        {
            if (_doseReportsSiteId != id || SwitcherSite is not { } current) return;
            var units = UnitList.Where(u => u.SiteID == id && u.id is not null).ToDictionary(u => u.id!.Value);
            DoseReports.ReplaceAll(reports.Select(r =>
                new DoseReportDisplay(r, current.Name, r.UnitIds.Where(units.ContainsKey).Select(unitId => units[unitId]).ToList())));
            SelectedDoseReport = DoseReports.FirstOrDefault();
            DoseReportsRead = true;
        });
    }

    [RelayCommand]
    private async Task ExportDoseReport(Control? anchor)
    {
        if (SelectedDoseReport is not { } d) return;
        await TryAsync("Dosimetry", async () =>
        {
            if (await DosimetryViewModel.SaveDoseReportAsync(anchor, d) is { } saved) NotifyUser("Dosimetry", $"Report saved to {saved}");
        }, failure: "Could not export the report.");
    }

    // ------------------------------------------------------------- opening a site (CRV-02)

    /// <summary>Reloads (the header's Refresh, F5) and updates the scope text.</summary>
    [RelayCommand]
    private void Reload()
    {
        DoseReportsRead = false;
        SharedDocumentsRead = false;
        LoadSource();
    }

    /// <summary>
    /// After every load: the scope text, and the site opened straight away when none is open yet: the only site, or the site this
    /// account opened last (the picker stays for an account with several sites and none kept).
    /// </summary>
    protected override void OnLoaded()
    {
        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(HasSeveralSites));
        UpdateModalityChoices();
        if (!IsSitePickerOpen || SiteList.Count == 0) return;
        var siteId = SiteList.Count == 1 ? SiteList[0].SiteID : ClientReportViewerStore.LoadLastSite();
        if (siteId is { } id && SiteList.Any(s => s.SiteID == id)) Reveal(id);
    }
}
