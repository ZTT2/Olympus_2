using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.ViewModels;

// The Floor Maps tab (glossary: Floor map): FloorMapsViewModel made for the record's site, given the site's units with their
// due states and follow-ups, and how to open a unit. One per site, like the QC tab; the view is only in the tree while the tab
// is shown (FloorMapsContent).
public partial class SiteWorkspaceViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(FloorMapsContent))]
    private FloorMapsViewModel? _floorMapsHost;

    public bool IsFloorMaps => !IsHostingEditor && SelectedTab?.Kind == WorkspaceTabKind.FloorMaps;

    /// <summary>What the Floor Maps tab shows: the site's floor maps while the tab is selected, nothing otherwise.</summary>
    public FloorMapsViewModel? FloorMapsContent => IsFloorMaps ? FloorMapsHost : null;

    private void ShowFloorMaps(WorkspaceRecordData record)
    {
        if (record.Site.SiteID is not { } siteId) return;
        var units = record.Units.Select(d => MapUnit.From(d, OpenCount(record, d.Unit))).Where(u => u.UnitId > 0).ToList();
        if (FloorMapsHost?.SiteId == siteId)
        {
            FloorMapsHost.Update(units);
            return;
        }

        FloorMapsHost = new FloorMapsViewModel(siteId, record.Site.Name ?? "Site", units, ClientAccess.CanEdit(GlobalConfig.currentUser),
            unitId =>
            {
                if (_record?.UnitById(unitId) is { } unit) OpenUnit(unit);
            },
            (title, message, success) => NotifyUser(title, message, success));
        FloorMapsHost.UseShieldingOpener(designId => GoTo(WorkspaceTabKind.Shielding, designId is { } id ? Services.SiteWorkspaceRequest.DesignKey(id) : null));
    }
}
