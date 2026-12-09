using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The redesigned Follow-ups page (the detail-pane rule): inbox folders, the insights strip and its filter chip, the Timeline view, the
/// pushed detail pane and its Mark Site Told · Assign · Resolve actions, and the Site Workspace links.
/// </summary>
public class FollowUpsRedesignTests
{
    /// <summary>Opens one Major follow-up (one failed result) at a new site, <paramref name="daysAgo"/> days ago.</summary>
    private static TestIssue OpenIssueAt(TestDatabase db, string siteName, string serial, int daysAgo = 40)
    {
        var (_, unit) = db.AddSiteAndUnit(siteName, serial);
        var opened = DateTime.UtcNow.AddDays(-daysAgo);
        var session = TestingTestData.CompleteSession(unit, opened.ToLocalTime().Date);
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, opened);
        return TestIssues.Get(includeResolved: true).First(i => i.SessionId == session.Id);
    }

    private static void SignInPhysicist() =>
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };

    private static FollowUpFolder FolderOf(FollowUpsViewModel page, string key) => page.Folders.Single(f => f.Key == key);

    [AvaloniaFact]
    public void Folders_count_their_follow_ups_and_add_one_per_site_with_open_ones()
    {
        using var db = TestDatabase.Create();
        var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var beta = OpenIssueAt(db, "Beta Clinic", "SN-B");
        TestIssues.Update(beta.Id, TestIssues.Critical, "Service", DateTime.Today);
        var resolved = OpenIssueAt(db, "Gamma Imaging", "SN-C");
        TestIssues.Resolve(resolved.Id, "Fixed", DateTime.UtcNow);

        var page = new FollowUpsViewModel();

        Assert.Equal(2, FolderOf(page, FollowUpFolder.Open).Count);
        Assert.Equal(1, FolderOf(page, FollowUpFolder.NeedsNotice).Count);
        Assert.True(FolderOf(page, FollowUpFolder.NeedsNotice).ShowsAlert);
        Assert.Equal(1, FolderOf(page, "critical").Count);
        Assert.Equal(1, FolderOf(page, FollowUpFolder.Resolved).Count);
        Assert.Equal(new[] { "Alpha Hospital", "Beta Clinic" }, page.Folders.Where(f => f.IsSite).Select(f => f.Label));
        Assert.Contains(page.Folders, f => f.IsHeader);

        page.SelectFolderCommand.Execute(FolderOf(page, FollowUpFolder.NeedsNotice));
        Assert.Equal(alpha.Id, page.Items.Single().Issue.Id);
        Assert.Equal("Needs site notice", page.ListTitle);

        page.SelectFolderCommand.Execute(FolderOf(page, FollowUpFolder.Resolved));
        Assert.Equal(resolved.Id, page.Items.Single().Issue.Id);
        Assert.Equal("Resolved", page.Items.Single().RowBadgeText);
    }

    [AvaloniaFact]
    public void Inbox_lists_follow_ups_the_site_was_not_told_about_first()
    {
        using var db = TestDatabase.Create();
        var told = OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 60);
        TestIssues.Update(told.Id, TestIssues.Major, null, DateTime.Today);
        var untold = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 3);

        var page = new FollowUpsViewModel();

        Assert.Equal(new[] { untold.Id, told.Id }, page.Items.Select(r => r.Issue.Id));
        Assert.True(page.Items[0].IsSiteNotTold);
        Assert.Equal("Site not told", page.Items[0].ToldText);
        Assert.StartsWith("Told ", page.Items[1].ToldText);
        Assert.Equal("2 follow-ups · 1 not told", page.ListCount);
    }

    [AvaloniaFact]
    public void Insights_count_open_follow_ups_by_age_and_site_and_a_bar_filters_until_its_chip_is_removed()
    {
        using var db = TestDatabase.Create();
        var recent = OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 3);
        OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 40);

        var page = new FollowUpsViewModel();

        Assert.Equal(4, page.AgeBands.Count);
        Assert.Equal(1, page.AgeBands[0].Total);
        Assert.Equal(1, page.AgeBands[3].Total);
        var segment = page.AgeBands[0].Segments.Single();
        Assert.Equal(TestIssues.Major, segment.Severity);
        Assert.Equal(FollowUpsViewModel.AgeBarMaxHeight, segment.Height);
        Assert.Equal(2, page.SiteBars.Count);

        page.ToggleInsightFilterCommand.Execute(segment.Key);

        Assert.True(page.HasInsightFilter);
        Assert.Equal("Major · 0–7 days", page.InsightFilterLabel);
        Assert.Equal(recent.Id, page.Items.Single().Issue.Id);
        Assert.True(page.AgeBands[0].Segments.Single().IsActive);
        Assert.True(page.AgeBands[3].Segments.Single().IsDimmed);
        // Dimmed, not removed, on the timeline
        Assert.Equal(1, page.Lanes.SelectMany(l => l.Items).Count(i => i.IsBar && i.IsDimmed));

        page.RemoveInsightFilterCommand.Execute(null);

        Assert.False(page.HasInsightFilter);
        Assert.Equal(2, page.Items.Count);

        page.ToggleInsightFilterCommand.Execute(page.SiteBars.Single(b => b.Site == "Beta Clinic").Key);
        Assert.Equal("Beta Clinic", page.Items.Single().SiteName);
        page.ToggleInsightFilterCommand.Execute(page.SiteBars.Single(b => b.Site == "Beta Clinic").Key);   // the same bar again
        Assert.False(page.HasInsightFilter);
    }

    [AvaloniaFact]
    public void Clear_filter_removes_the_typed_and_the_insights_filter()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var page = new FollowUpsViewModel();
        page.ToggleInsightFilterCommand.Execute(page.SiteBars.Single().Key);
        page.FilterText = "zzz-nothing";
        Assert.True(page.NoMatches);

        page.ClearFilterCommand.Execute(null);

        Assert.False(page.HasInsightFilter);
        Assert.False(page.NoMatches);
        Assert.Single(page.Items);
    }

    [AvaloniaFact]
    public void Timeline_has_a_lane_per_unit_and_a_bar_opens_the_follow_up_in_the_detail_pane()
    {
        using var db = TestDatabase.Create();
        var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 20);
        TestIssues.Update(alpha.Id, TestIssues.Major, null, DateTime.Today.AddDays(-10));
        var beta = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 10);
        TestIssues.Resolve(beta.Id, "Fixed", DateTime.UtcNow);

        var page = new FollowUpsViewModel { IsTimeline = true };

        Assert.False(page.IsInbox);
        Assert.Equal(2, page.Lanes.Count);
        Assert.Contains(page.Lanes.SelectMany(l => l.Items), i => i.IsToldMark);
        var bar = page.Lanes.SelectMany(l => l.Items).Single(i => i.IsBar && i.Row!.Issue.Id == beta.Id);
        Assert.True(bar.IsResolved);
        Assert.InRange(bar.Start, 0, bar.End);

        page.SelectRowCommand.Execute(bar.Row);
        Assert.Equal(beta.Id, page.Selected?.Issue.Id);
        Assert.True(page.HasSelected);
        Assert.True(bar.IsSelected);
        // A resolved follow-up isn't in the inbox's Open folder, but the timeline keeps it selected.
        Assert.Null(page.InboxSelected);

        page.SelectRowCommand.Execute(bar.Row);   // the same bar again closes the pane
        Assert.False(page.HasSelected);

        page.ShowResolved = false;
        Assert.Single(page.Lanes);

        page.IsRecentRange = true;
        Assert.Contains(page.Ticks, t => t.IsTodayTag);
    }

    [AvaloniaFact]
    public void Mark_site_told_saves_today_and_assign_saves_who_is_responsible()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();
        Assert.True(page.ShowSiteNotToldCallout);
        Assert.True(page.CanMarkSiteTold);
        Assert.Equal("Mark Site Told", page.MarkSiteToldLabel);

        page.MarkSiteToldCommand.Execute(null);

        var saved = TestIssues.Get(includeResolved: true).Single(i => i.Id == issue.Id);
        Assert.Equal(DateTime.Today, saved.NotifiedDate);
        Assert.False(page.CanMarkSiteTold);
        Assert.Equal("Site Told", page.MarkSiteToldLabel);
        Assert.Contains(page.History, h => h.IsTold);

        page.AssignCommand.Execute("Siemens service");

        Assert.Equal("Siemens service", TestIssues.Get(includeResolved: true).Single(i => i.Id == issue.Id).Responsible);
        Assert.Contains("Siemens service", page.KnownResponsibles);
        Assert.Contains(page.History, h => h.IsAssigned);
    }

    [AvaloniaFact]
    public void Assign_with_nothing_typed_asks_who_is_responsible()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();

        page.AssignCommand.Execute(null);

        Assert.True(page.HasValidationMessage);
    }

    [AvaloniaFact]
    public void Resolve_moves_the_follow_up_to_the_resolved_folder_and_the_pane_shows_it_resolved()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();
        page.Resolution = "Recalibrated";

        page.ResolveCommand.Execute(null);

        Assert.Empty(page.Items);
        Assert.Equal(1, FolderOf(page, FollowUpFolder.Resolved).Count);
        Assert.False(TestIssues.Get(includeResolved: true).Single(i => i.Id == issue.Id).IsOpen);
        // The pane stays on the follow-up, now read-only, so the user sees what was saved.
        Assert.Equal(issue.Id, page.Selected?.Issue.Id);
        Assert.False(page.CanChange);
        Assert.Contains(page.History, h => h.IsResolved);
    }

    [AvaloniaFact]
    public void Mark_site_told_and_assign_keep_the_resolution_typed_but_not_saved_yet()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();
        page.Resolution = "Recalibrated by service";

        page.MarkSiteToldCommand.Execute(null);
        Assert.Equal("Recalibrated by service", page.Resolution);

        page.AssignCommand.Execute("Siemens service");
        Assert.Equal("Recalibrated by service", page.Resolution);
        Assert.Equal("Siemens service", page.Selected?.Issue.Responsible);
    }

    [AvaloniaFact]
    public void An_insights_filter_from_the_resolved_folder_goes_back_to_open()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var page = new FollowUpsViewModel();
        page.SelectFolderCommand.Execute(FolderOf(page, FollowUpFolder.Resolved));

        page.ToggleInsightFilterCommand.Execute(page.SiteBars.Single().Key);

        Assert.Equal(FollowUpFolder.Open, page.Folder.Key);
        Assert.Single(page.Items);
        Assert.Equal("Alpha Hospital", page.InsightFilterLabel);
    }

    [AvaloniaFact]
    public void Site_and_unit_link_only_while_the_site_workspace_is_offered()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();
        var previous = SiteWorkspaceNavigator.OpenHandler;
        try
        {
            SiteWorkspaceNavigator.OpenHandler = null;
            Assert.False(page.CanOpenSite);
            Assert.False(page.CanOpenUnit);

            (int Site, int? Unit)? opened = null;
            SiteWorkspaceNavigator.OpenHandler = request => opened = (request.SiteId, request.UnitId);
            page.Selected = null;
            page.Selected = page.Items.Single();
            Assert.True(page.CanOpenSite);
            Assert.True(page.CanOpenUnit);

            page.OpenUnitCommand.Execute(null);
            Assert.Equal((page.Selected!.SiteId!.Value, page.Selected.Unit!.id), opened);
            page.OpenSiteCommand.Execute(null);
            Assert.Equal((page.Selected.SiteId!.Value, (int?)null), opened);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = previous;
        }
    }

    [AvaloniaFact]
    public void Close_details_clears_the_selection_and_hide_insights_toggles_the_strip()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();
        Assert.Same(page.Selected, page.InboxSelected);

        page.CloseDetailsCommand.Execute(null);
        Assert.False(page.HasSelected);

        var shown = page.ShowInsights;
        try
        {
            page.ToggleInsightsCommand.Execute(null);
            Assert.NotEqual(shown, page.ShowInsights);
            Assert.Equal(shown ? "Show Insights" : "Hide Insights", page.InsightsToggleLabel);
        }
        finally
        {
            page.ShowInsights = true;
        }
    }

    [AvaloniaFact]
    public void Page_renders_both_views_with_the_detail_pane_open()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 3);
        var resolved = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 50);
        TestIssues.Resolve(resolved.Id, "Fixed", DateTime.UtcNow);
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.First();
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 900, Content = new Olympus_2.Views.FollowUpsView { DataContext = page } };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        page.IsTimeline = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        page.IsRecentRange = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(page.HasSelected);
        window.Close();
    }
}
