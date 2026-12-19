using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>Unified Client Portal switch: Overview (Waiting on you, visits, follow-ups) vs Units &amp; Reports (embedded report viewer).</summary>
public partial class ClientDashboardViewModel
{
    /// <summary>True when the portal shows the embedded Client Report Viewer (Units &amp; Reports).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPortalOverview))]
    private bool _isPortalReports;

    public bool IsPortalOverview => !IsPortalReports;

    /// <summary>The embedded report viewer instance, created lazily when Units &amp; Reports is first opened.</summary>
    [ObservableProperty] private ClientReportViewerViewModel? _reportViewer;

    [RelayCommand]
    private void ShowPortalOverview() => IsPortalReports = false;

    [RelayCommand]
    private void ShowPortalReports()
    {
        EnsurePortalViewer();
        if (SelectedSite?.Id is { } siteId) ReportViewer?.Reveal(siteId, null);
        IsPortalReports = true;
    }

    internal void OpenInPortalReports(ClientDashboardDestination destination)
    {
        EnsurePortalViewer();
        ReportViewer?.Reveal(destination.SiteId, destination.UnitId, destination.UnitTab);
        IsPortalReports = true;
    }

    private void EnsurePortalViewer()
    {
        if (ReportViewer is not null) return;
        ReportViewer = new ClientReportViewerViewModel { IsHostedInPortal = true };
    }
}
