using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Follow-ups lens (wave 3, FUP-01..10): the filter bar's chips and scope chip, sort, the insights pills, the side sheet's one
/// Save and Resolve with Undo, bulk Mark Site Told with Undo, the hand-off to the Site Workspace, the empty state and the timeline.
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

    [AvaloniaFact]
    public void The_units_next_visit_and_last_signed_test_show_the_day_that_is_stored()
    {
        // Both are stored as local days: read as UTC, they showed one day early on a computer west of Greenwich.
        using var db = TestDatabase.Create();
        using var _ = AsPhysicist();
        var page = new FollowUpsViewModel { UnitSummary = new UnitContextSummary(1, [], 0, [], [], [], new DateTime(2026, 12, 20), new DateTime(2026, 6, 2)) };
        Assert.Equal("Next visit 2026-12-20 · last signed test 2026-06-02", page.UnitVisitText);
    }

    /// <summary>Signs in a physicist (who may edit follow-ups) until disposed.</summary>
    private static IDisposable AsPhysicist()
    {
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        return new Restore(() => GlobalConfig.currentUser = previous);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    [AvaloniaFact]
    public void The_list_puts_not_told_first_and_the_chips_count_and_filter()
    {
        using var db = TestDatabase.Create();
        var told = OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 60);
        TestIssues.Update(told.Id, TestIssues.Critical, null, DateTime.Today);
        var untold = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 3);

        var page = new FollowUpsViewModel();

        Assert.Equal(new[] { untold.Id, told.Id }, page.Items.Select(r => r.Issue.Id));
        Assert.True(page.Items[0].IsSiteNotTold);
        Assert.Equal(1, page.Filters.Chip(FollowUpsViewModel.NotToldChip)!.Count);
        Assert.Equal(1, page.Filters.Chip(FollowUpsViewModel.OldChip)!.Count);
        Assert.Equal("2 follow-ups", page.Filters.ResultText);
        Assert.Equal(Olympus_2.Controls.StatusBadgeCell.Bad, page.Items[1].SeverityTone);

        page.Filters.Chip(FollowUpsViewModel.NotToldChip)!.IsActive = true;
        Assert.Equal(untold.Id, page.Items.Single().Issue.Id);

        page.Filters.ClearAll();
        page.Filters.Chip(FollowUpsViewModel.SeverityChip)!.Choose(TestIssues.Critical);
        Assert.Equal(told.Id, page.Items.Single().Issue.Id);
    }

    [AvaloniaFact]
    public void Resolved_follow_ups_are_read_only_when_the_resolved_chip_asks_for_them()
    {
        using var db = TestDatabase.Create();
        var open = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var resolved = OpenIssueAt(db, "Beta Clinic", "SN-B");
        TestIssues.Resolve(resolved.Id, "Fixed", DateTime.UtcNow);

        var page = new FollowUpsViewModel();
        Assert.Equal(open.Id, page.Items.Single().Issue.Id);
        Assert.DoesNotContain(page.SiteOptions, s => s.Label == "Beta Clinic");   // resolved ones were not read

        page.Filters.Chip(FollowUpsViewModel.ResolvedChip)!.IsActive = true;

        Assert.Equal(resolved.Id, page.Items.Single().Issue.Id);
        Assert.Equal("Resolved", page.Items.Single().Status);
        Assert.Contains(page.SiteOptions, s => s.Label == "Beta Clinic");
    }

    [AvaloniaFact]
    public void The_scope_chip_and_the_insight_pills_narrow_the_list()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Alpha Hospital", "SN-A2");
        var beta = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 2);
        TestIssues.Update(beta.Id, TestIssues.Critical, null, DateTime.Today);

        var page = new FollowUpsViewModel();
        Assert.Equal(new[] { "All sites", "Alpha Hospital", "Beta Clinic" }, page.SiteOptions.Select(s => s.Label));

        page.SelectedSite = page.SiteOptions.Single(s => s.Label == "Beta Clinic");
        Assert.Equal(beta.Id, page.Items.Single().Issue.Id);
        page.SelectedSite = FollowUpSiteOption.All;

        Assert.Contains(page.Insights, i => i.Text == "1 critical");
        Assert.Contains(page.Insights, i => i.Text == "2 not told");
        var site = page.Insights.Single(i => i.Text == "Alpha Hospital 2");
        page.ApplyInsightCommand.Execute(FollowUpInsight.CriticalKey);
        Assert.Equal(TestIssues.Critical, page.Filters.ValueOf(FollowUpsViewModel.SeverityChip));
        Assert.Equal(beta.Id, page.Items.Single().Issue.Id);
        Assert.True(page.Insights.Single(i => i.Key == FollowUpInsight.CriticalKey).IsActive);

        page.ApplyInsightCommand.Execute(FollowUpInsight.CriticalKey);
        page.ApplyInsightCommand.Execute(site.Key);
        Assert.Equal("Alpha Hospital", page.ScopeText);
        Assert.All(page.Items, r => Assert.Equal("Alpha Hospital", r.SiteText));
        Assert.Equal(2, page.Items.Count);
    }

    [AvaloniaFact]
    public void A_column_heading_sorts_the_list()
    {
        using var db = TestDatabase.Create();
        var old = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 50);
        TestIssues.Update(old.Id, TestIssues.Major, null, DateTime.Today);
        var young = OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 1);

        var page = new FollowUpsViewModel();
        Assert.Equal(young.Id, page.Items[0].Issue.Id);   // not told first

        page.SortByCommand.Execute(FollowUpsViewModel.SortAge);
        Assert.Equal(old.Id, page.Items[0].Issue.Id);

        page.SortByCommand.Execute(FollowUpsViewModel.SortSite);
        Assert.Equal(young.Id, page.Items[0].Issue.Id);
    }

    [AvaloniaFact]
    public void The_sheet_saves_once_and_patches_the_row()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        using var _ = AsPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();
        Assert.True(page.IsSheetOpen);
        Assert.False(page.IsDirty);

        page.Responsible = "Siemens engineer";
        page.ToldTodayCommand.Execute(null);
        page.Severity = TestIssues.Critical;
        Assert.True(page.IsDirty);

        page.SaveCommand.Execute(null);

        var stored = TestIssues.Get().Single(i => i.Id == issue.Id);
        Assert.Equal("Siemens engineer", stored.Responsible);
        Assert.Equal(DateTime.Today, stored.NotifiedDate);
        Assert.Equal(TestIssues.Critical, stored.Severity);
        Assert.Equal("Siemens engineer", page.Selected!.ResponsibleText);
        Assert.False(page.IsDirty);
        Assert.Contains("Siemens engineer", page.KnownResponsibles);
    }

    [AvaloniaFact]
    public void Mark_site_told_on_several_rows_is_one_write_with_undo()
    {
        using var db = TestDatabase.Create();
        var a = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var b = OpenIssueAt(db, "Alpha Hospital", "SN-A2");
        using var _ = AsPhysicist();
        using var undo = new PendingDeletesScope();
        var page = new FollowUpsViewModel();

        page.SetSelectedRows(page.Items);
        Assert.True(page.Filters.IsBulkMode);
        Assert.False(page.IsSheetOpen);
        Assert.Equal("Mark Site Told (2)", page.MarkSiteToldLabel);

        page.MarkSiteToldCommand.Execute(null);

        Assert.All(TestIssues.Get(), i => Assert.Equal(DateTime.Today, i.NotifiedDate));
        Assert.All(page.Items, r => Assert.False(r.IsSiteNotTold));
        Assert.Equal("Marked 2 follow-ups site told", undo.Toasts.Single().Name);

        undo.Toasts.Single().Undo();
        Assert.All(TestIssues.Get(), i => Assert.Null(i.NotifiedDate));
        Assert.Equal(new[] { a.Id, b.Id }.Order(), page.Items.Where(r => r.IsSiteNotTold).Select(r => r.Issue.Id).Order());
    }

    [AvaloniaFact]
    public void Resolve_asks_what_was_done_and_undo_opens_it_again()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        using var _ = AsPhysicist();
        using var undo = new PendingDeletesScope();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();

        page.ResolveCommand.Execute(null);
        Assert.True(page.HasValidationMessage);
        Assert.True(TestIssues.Get().Single().IsOpen);

        page.Resolution = "Collimator recalibrated; retest passed";
        page.ResolveCommand.Execute(null);

        Assert.Empty(TestIssues.Get());
        Assert.Empty(page.Items);
        Assert.False(page.IsSheetOpen);
        Assert.Equal("Follow-up resolved", undo.Toasts.Single().Name);

        undo.Toasts.Single().Undo();
        Assert.Equal(issue.Id, TestIssues.Get().Single().Id);
        Assert.Equal(issue.Id, page.Items.Single().Issue.Id);
    }

    [AvaloniaFact]
    public void Assign_with_nothing_typed_asks_who_is_responsible()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        using var _ = AsPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single();

        page.AssignCommand.Execute(null);

        Assert.True(page.HasValidationMessage);
        Assert.Null(TestIssues.Get().Single().Responsible);
    }

    [AvaloniaFact]
    public void Rows_open_in_the_site_workspace_follow_ups_tab_only_while_it_is_offered()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var previous = SiteWorkspaceNavigator.OpenHandler;
        try
        {
            SiteWorkspaceNavigator.OpenHandler = null;
            var hidden = new FollowUpsViewModel();
            hidden.Selected = hidden.Items.Single();
            Assert.False(hidden.CanOpenInSiteWorkspace);

            var opened = new List<SiteWorkspaceRequest>();
            SiteWorkspaceNavigator.OpenHandler = opened.Add;
            var page = new FollowUpsViewModel();
            var row = page.Items.Single();
            page.Selected = row;
            Assert.True(page.CanOpenInSiteWorkspace);
            Assert.True(page.CanOpenFailedTest);

            page.OpenInSiteWorkspaceCommand.Execute(null);
            page.OpenFailedTestCommand.Execute(null);

            var expected = SiteWorkspaceRequest.FollowUp(row.SiteId!.Value, row.Unit!.id, issue.Id);
            Assert.Equal(WorkspaceTabKind.FollowUps, opened[0].Tab);
            Assert.Equal(expected.Row, opened[0].Row);
            Assert.Equal(row.Unit.id, opened[0].UnitId);
            Assert.Equal("Follow-ups · 1 open", opened[0].ReturnLabel);
            Assert.Equal(SiteWorkspaceRequest.Test(row.SiteId.Value, row.Unit.id!.Value, issue.SessionId).Row, opened[1].Row);
        }
        finally
        {
            SiteWorkspaceNavigator.OpenHandler = previous;
        }
    }

    [AvaloniaFact]
    public void One_empty_state_offers_one_next_action_per_case()
    {
        using var db = TestDatabase.Create();
        var page = new FollowUpsViewModel();
        Assert.True(page.ShowsEmpty);
        Assert.True(page.HasNoItems);
        Assert.Equal("No open follow-ups", page.EmptyTitle);
        Assert.Equal("Show Resolved", page.EmptyActionText);

        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        page.Refresh();
        page.Filters.SearchText = "nothing like it";
        page.Filters.CommitSearch();
        Assert.True(page.NoMatches);
        Assert.Equal("No follow-ups match the filters", page.EmptyTitle);
        Assert.Equal("Clear all", page.EmptyActionText);

        page.EmptyActionCommand.Execute(null);
        Assert.Single(page.Items);
        Assert.False(page.ShowsEmpty);
    }

    [AvaloniaFact]
    public void The_timeline_has_a_lane_per_unit_and_a_bar_opens_the_sheet()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var resolved = OpenIssueAt(db, "Beta Clinic", "SN-B");
        TestIssues.Resolve(resolved.Id, "Fixed", DateTime.UtcNow);
        var page = new FollowUpsViewModel();

        page.Filters.ViewMode = FollowUpsViewModel.TimelineMode;

        Assert.True(page.IsTimeline);
        Assert.Equal(2, page.Lanes.Count);   // Show Resolved reads the resolved one
        var bar = page.Lanes.SelectMany(l => l.Items).First(i => i.IsBar && i.Row!.Issue.IsOpen);
        page.SelectRowCommand.Execute(bar.Row);
        Assert.Same(bar.Row, page.Selected);
        Assert.True(bar.IsSelected);
    }

    [AvaloniaFact]
    public void A_saved_view_keeps_the_chips_the_scope_and_the_view()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Beta Clinic", "SN-B");
        var page = new FollowUpsViewModel();
        page.Filters.Chip(FollowUpsViewModel.NotToldChip)!.IsActive = true;
        page.SelectedSite = page.SiteOptions.Single(s => s.Label == "Beta Clinic");
        page.Filters.Sort = FollowUpsViewModel.SortAge;
        var saved = page.CaptureListView();

        var other = new FollowUpsViewModel();
        other.ApplyListView(saved);

        Assert.True(other.Filters.IsOn(FollowUpsViewModel.NotToldChip));
        Assert.Equal("Beta Clinic", other.ScopeText);
        Assert.Equal(FollowUpsViewModel.SortAge, other.Filters.Sort);
        Assert.Single(other.Items);
    }

    [AvaloniaFact]
    public void Page_renders_the_list_the_sheet_and_the_timeline()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 3);
        var resolved = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 50);
        TestIssues.Resolve(resolved.Id, "Fixed", DateTime.UtcNow);
        using var _ = AsPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.First();
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 900, Content = new Olympus_2.Views.FollowUpsView { DataContext = page } };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        page.Filters.ViewMode = FollowUpsViewModel.TimelineMode;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        page.IsRecentRange = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(page.HasSelected);
        window.Close();
    }
}
