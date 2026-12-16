using System;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The record tabs (Q32): what is on screen goes to the strip, and a tab opens in the one live Site Workspace.</summary>
public partial class HomeViewModel
{
    private RecordTabsViewModel? _recordTabs;

    public RecordTabsViewModel RecordTabs => _recordTabs ??= new RecordTabsViewModel { Open = OpenRecordTab };

    /// <summary>The site, unit or test on screen, or null.</summary>
    private void FollowRecordTabs() => RecordTabs.Follow((CurrentView as SiteWorkspaceViewModel)?.ShownPlace);

    /// <summary>
    /// Shows a tab's record. The page on screen is asked first (its leave guard), then the Site Workspace: an open testing screen or
    /// another screen in it closes with its own question, and a side sheet with unsaved changes asks. Only then does the record change
    /// and <paramref name="opened"/> run; when the person keeps editing, nothing happens.
    /// </summary>
    internal void OpenRecordTab(ShellPlace place, Action? opened)
    {
        OpenSiteWorkspacePage(page => page.WhenRecordFree(() =>
        {
            opened?.Invoke();
            page.SetReturn(null, null);
            page.Show(place.Kind switch
            {
                SearchHit.Test when place.UnitId is { } unitId => SiteWorkspaceRequest.OpenTest(place.SiteId, unitId, place.Id),
                SearchHit.Unit => new SiteWorkspaceRequest(place.SiteId, place.UnitId ?? place.Id),
                _ => new SiteWorkspaceRequest(place.SiteId)
            });
        }));
    }
}
