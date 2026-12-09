using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

// The QC tab (QC-02): the QC page's view model made for the record's site (QualityControlViewModel.ForSite) shows its floor plan,
// overview, day grid and check details here. One per site: moving to another unit of the same site opens that unit in it; another
// site makes a new one. The view is only in the tree while the tab is shown (QcContent), so its keys never act from a hidden tab.
public partial class SiteWorkspaceViewModel
{
    /// <summary>The site's QC, made when the QC tab is first shown for the site.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(QcContent))]
    private QualityControlViewModel? _qcHost;

    public bool IsQc => !IsHostingEditor && SelectedTab?.Kind == WorkspaceTabKind.Qc;

    /// <summary>What the QC tab shows: the site's QC while the tab is selected, nothing otherwise.</summary>
    public QualityControlViewModel? QcContent => IsQc ? QcHost : null;

    private void ShowQc(WorkspaceRecordData record)
    {
        if (record.Site.SiteID is not { } siteId) return;
        if (QcHost?.HostedSiteId == siteId) QcHost.ShowUnit(record.Unit?.id);
        else QcHost = QualityControlViewModel.ForSite(siteId, record.Unit?.id);
    }
}
