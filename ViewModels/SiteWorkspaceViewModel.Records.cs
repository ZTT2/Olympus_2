using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>The ⋯ menu's record tools of the QoL group D1: merge a duplicate site or unit (Q72).</summary>
public sealed partial class SiteWorkspaceViewModel
{
    private void MergeSite(Sites site) =>
        Try("Merge Duplicate Site", () => MergeRecordsViewModel.OpenForSite(Dialog, site, (message, kept) =>
        {
            NotifyUser("Merge Duplicate Site", message);
            OpenKept(kept, null);
        }));

    private void MergeUnit(Units unit) =>
        Try("Merge Duplicate Unit", () => MergeRecordsViewModel.OpenForUnit(Dialog, unit, (message, kept) =>
        {
            NotifyUser("Merge Duplicate Unit", message);
            if (EquipmentManager.GetUnits().Find(u => u.id == kept)?.SiteID is { } site) OpenKept(site, kept);
        }));

    /// <summary>Opens the record that stays and reads the tree again: the one on screen may be the one that left.</summary>
    private void OpenKept(int siteId, int? unitId)
    {
        Show(siteId, unitId);
        if (RecordKey == (siteId, unitId)) ReloadRecord();
        else Reload();
    }
}
