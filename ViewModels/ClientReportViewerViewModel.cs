using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Client Report Viewer: the Equipment Manager's layout, read-only. Clients see only the sites
/// assigned to them on the Admin page, and only those sites' units, shielding designs and reports.
/// Administrators and physicists see every site (for checking what clients see).
/// </summary>
public sealed partial class ClientReportViewerViewModel : EquipmentManagerViewModel
{
    public override bool IsReadOnly => true;

    public ClientReportViewerViewModel()
    {
        Dialog.Register<ClientRequestView, ClientRequestViewModel>();
    }

    protected override IReadOnlySet<int>? VisibleSiteIds() => ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);

    // The unit tabs here: Details, Test Results, Performance, Reference Comparisons, Shielding Designs, Reports, Images, Protocols.
    protected override int ProtocolsTabIndex => 7;
    protected override int DesignsTabIndex => 4;
    protected override int ReportsTabIndex => 5;
    protected override int ServiceLogTabIndex => -1;
    protected override int ComponentsTabIndex => -1;
    protected override int TasksTabIndex => -1;

    /// <summary>True for client accounts (whose sites are limited); false for physicists and administrators.</summary>
    public bool IsClient => GlobalConfig.currentUser is { CanUsePhysicistApplications: false };

    /// <summary>What this page shows, at the top of the sites list.</summary>
    public string ScopeText => (IsClient, SiteList.Count) switch
    {
        (true, 0) => "No sites have been assigned to your account yet. Please contact your medical physicist.",
        (true, 1) => "Showing the site assigned to your account.",
        (true, var n) => $"Showing the {n} sites assigned to your account.",
        _ => "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page."
    };

    // ------------------------------------------------------------- units or dose reports

    public const string UnitsMode = "Units";
    public const string DosimetryMode = "Dose reports";
    public IReadOnlyList<string> ViewModes { get; } = new[] { UnitsMode, DosimetryMode };

    /// <summary>What the page shows for the selected site: its units, or its patients' dose reports.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowUnits), nameof(ShowDosimetry))]
    private string _viewMode = UnitsMode;

    public bool ShowUnits => ViewMode != DosimetryMode;
    public bool ShowDosimetry => ViewMode == DosimetryMode;

    public BulkObservableCollection<DoseReportDisplay> DoseReports { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedDoseReport))]
    private DoseReportDisplay? _selectedDoseReport;

    public bool HasSelectedDoseReport => SelectedDoseReport is not null;
    public bool HasNoDoseReports => FacilitySelected && DoseReports.Count == 0;

    private int? _doseReportsSiteId;

    protected override void OnSiteSelected(Sites? site)
    {
        // Only sites this account may see are ever selectable, so the reports follow the same rule.
        var siteId = site?.SiteID;
        if (_doseReportsSiteId != siteId)
        {
            _doseReportsSiteId = siteId;
            DoseReports.Clear();   // the reports of another site must never stay on screen
            SelectedDoseReport = null;
            OnPropertyChanged(nameof(HasNoDoseReports));
        }

        if (siteId is not { } id)
        {
            Loading.Forget("the dose reports");
            return;
        }

        _ = Loading.Run("the dose reports", () => Olympus_2.Models.Dosimetry.DoseReports.ForSites(new[] { id }), reports =>
        {
            if (Source.RowSelection?.SelectedItem?.Item is not { } current || current.SiteID != id) return;
            var units = UnitList.Where(u => u.SiteID == id && u.id is not null).ToDictionary(u => u.id!.Value);
            DoseReports.ReplaceAll(reports.Select(r =>
                new DoseReportDisplay(r, current.Name, r.UnitIds.Where(units.ContainsKey).Select(unitId => units[unitId]).ToList())));
            SelectedDoseReport = DoseReports.FirstOrDefault();
            OnPropertyChanged(nameof(HasNoDoseReports));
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

    // ------------------------------------------------------------- requests (#41, D305)

    /// <summary>Request a Visit: a client account asks for a visit to the open site.</summary>
    [RelayCommand]
    private void RequestVisit() => OpenRequest(null);

    /// <summary>Request a Retest: a client account asks for a retest of the selected unit.</summary>
    [RelayCommand]
    private void RequestRetest()
    {
        if (SourceUnit?.RowSelection?.SelectedItem?.Item is { } unit) OpenRequest(unit);
    }

    private void OpenRequest(Units? unit)
    {
        if (!IsClient || SwitcherSite is not { SiteID: { } siteId } site) return;
        Dialog.CreateDialog(new ClientRequestViewModel(Dialog, siteId, site.Name ?? string.Empty, unit))
            .WithSuccessCallback(_ => NotifyUser("Requests", "Request sent. Your medical physicist will schedule it or tell you why not."))
            .Dismissible()
            .Show();
    }

    /// <summary>Reloads (the toolbar's refresh button) and updates the scope text.</summary>
    [RelayCommand]
    private void Reload() => LoadSource();

    /// <summary>The scope text depends on the sites shown, so it is raised after every load, Retry included.</summary>
    protected override void OnLoaded() => OnPropertyChanged(nameof(ScopeText));
}
