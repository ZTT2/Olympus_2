using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Follow-ups list's own tools (round 2): the By site view groups the list under a heading per site, and Export List… writes
/// the follow-ups shown as a CSV in the list's order.
/// </summary>
public class FollowUpsListToolsTests
{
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
    public void The_By_site_view_groups_the_rows_under_a_heading_per_site()
    {
        using var db = TestDatabase.Create();
        var beta = OpenIssueAt(db, "Beta Clinic", "SN-B", daysAgo: 3);
        var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A", daysAgo: 60);
        var page = new FollowUpsViewModel();
        Assert.All(page.Items, r => Assert.Null(r.GroupHeading));

        page.Filters.ViewMode = FollowUpsViewModel.SiteGroupsMode;

        Assert.True(page.IsInbox);
        Assert.True(page.IsBySite);
        Assert.Equal(new[] { alpha.Id, beta.Id }, page.Items.Select(r => r.Issue.Id));
        Assert.Equal("Alpha Hospital · 1", page.Items[0].GroupHeading);
        Assert.Equal("Beta Clinic · 1", page.Items[1].GroupHeading);

        page.Filters.ViewMode = FollowUpsViewModel.ListMode;
        Assert.All(page.Items, r => Assert.Null(r.GroupHeading));
    }

    [AvaloniaFact]
    public void The_export_has_one_row_per_follow_up_shown_in_the_list_order()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Beta, Clinic", "SN-B");
        var page = new FollowUpsViewModel();

        var lines = FollowUpsViewModel.ListCsv(page.Items).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, lines.Length);
        Assert.StartsWith("Severity,Failed test,Unit,Site", lines[0]);
        Assert.Contains("\"Beta, Clinic\"", string.Join('\n', lines));   // a comma in a field is quoted
    }
}
