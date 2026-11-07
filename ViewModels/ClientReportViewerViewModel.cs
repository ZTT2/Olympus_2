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

    protected override IReadOnlySet<int>? VisibleSiteIds() => ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);

    /// <summary>True for client accounts (whose sites are limited); false for physicists and administrators.</summary>
    public bool IsClient => GlobalConfig.currentUser is { CanUsePhysicistApplications: false };

    public bool HasSites => SiteList.Count > 0;
    public bool HasNoSites => SiteList.Count == 0;

    /// <summary>What this page shows, at the top of the sites list.</summary>
    public string ScopeText => (IsClient, SiteList.Count) switch
    {
        (true, 0) => "No sites have been assigned to your account yet. Please contact your medical physicist.",
        (true, 1) => "Showing the site assigned to your account.",
        (true, var n) => $"Showing the {n} sites assigned to your account.",
        _ => "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page."
    };

    // ------------------------------------------------------------- units or dosimetry

    public const string UnitsMode = "Units";
    public const string DosimetryMode = "Dosimetry reports";
    public IReadOnlyList<string> ViewModes { get; } = new[] { UnitsMode, DosimetryMode };

    /// <summary>What the page shows for the selected site: its units, or its patients' dosimetry reports.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowUnits), nameof(ShowDosimetry))]
    private string _viewMode = UnitsMode;

    public bool ShowUnits => ViewMode != DosimetryMode;
    public bool ShowDosimetry => ViewMode == DosimetryMode;

    public ObservableCollection<DoseReportDisplay> DoseReports { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedDoseReport))]
    private DoseReportDisplay? _selectedDoseReport;

    public bool HasSelectedDoseReport => SelectedDoseReport is not null;
    public bool HasNoDoseReports => FacilitySelected && DoseReports.Count == 0;

    protected override void OnSiteSelected(Sites? site)
    {
        DoseReports.Clear();
        SelectedDoseReport = null;
        // Only sites this account may see are ever selectable, so the reports follow the same rule.
        if (site?.SiteID is { } siteId)
        {
            try
            {
                var units = UnitList.Where(u => u.SiteID == siteId && u.id is not null).ToDictionary(u => u.id!.Value);
                foreach (var r in Olympus_2.Models.Dosimetry.DoseReports.ForSites(new[] { siteId }))
                    DoseReports.Add(new DoseReportDisplay(r, site.Name, r.UnitIds.Where(units.ContainsKey).Select(id => units[id]).ToList()));
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Olympus] Could not load dosimetry reports: {e.Message}");
            }
        }

        SelectedDoseReport = DoseReports.FirstOrDefault();
        OnPropertyChanged(nameof(HasNoDoseReports));
    }

    [RelayCommand]
    private async Task ExportDoseReport(Control? anchor)
    {
        if (SelectedDoseReport is not { } d) return;
        await DosimetryViewModel.ExportDoseReport(anchor, d, m => Toast.CreateToast("Dosimetry").WithContent(m).DismissOnClick().Show());
    }

    /// <summary>Reloads (the toolbar's refresh button) and updates the scope text.</summary>
    [RelayCommand]
    private void Reload()
    {
        LoadSource();
        OnPropertyChanged(nameof(HasSites));
        OnPropertyChanged(nameof(HasNoSites));
        OnPropertyChanged(nameof(ScopeText));
    }
}
