using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The time machine on the Site Workspace (B4.12): "As Of…" in a unit's or site's ⋯ menu, for staff.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>As Of…: the record as it stood at the end of a day, read-only; none for a client account.</summary>
    private WorkspaceAction? TimeMachineAction(WorkspaceRecordData record)
    {
        if (ClientAccess.IsClient(GlobalConfig.currentUser)) return null;
        if (record.Unit is { id: { } unitId } unit)
            return WorkspaceAction.Of("As Of…", () => ShowTimeMachine(Units.MakeModelLabel(unit), day => TimeMachineData.Unit(unitId, day)));
        if (record.Site.SiteID is not { } siteId) return null;
        return WorkspaceAction.Of("As Of…", () => ShowTimeMachine(record.Site.Name ?? "Site", day => TimeMachineData.Site(siteId, day)));
    }

    private void ShowTimeMachine(string title, System.Func<System.DateTime, RecordAsOf> read) =>
        Dialog.CreateDialog(new TimeMachineViewModel(Dialog, title, read)).Dismissible().Show();
}
