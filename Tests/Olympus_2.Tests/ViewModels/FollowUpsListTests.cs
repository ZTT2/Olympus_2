using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Follow-ups list: the filter, its "no match" state and the status badge class.</summary>
public class FollowUpsListTests
{
    /// <summary>Opens one Major follow-up (one failed result) at a new site.</summary>
    private static TestIssue OpenIssueAt(TestDatabase db, string siteName, string serial)
    {
        var (_, unit) = db.AddSiteAndUnit(siteName, serial);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 2));
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, new DateTime(2026, 2, 2, 12, 0, 0, DateTimeKind.Utc));
        return TestIssues.Get(includeResolved: true).First(i => i.SessionId == session.Id);
    }

    [AvaloniaFact]
    public void Filter_narrows_the_list_and_ignores_case()
    {
        using var db = TestDatabase.Create();
        var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Beta Clinic", "SN-B");
        var page = new FollowUpsViewModel();
        Assert.Equal(2, page.Items.Count);

        page.FilterText = "aLPHA";

        Assert.Equal(alpha.Id, page.Items.Single().Issue.Id);
        Assert.True(page.IsFiltering);
        Assert.False(page.HasNoItems);
        Assert.False(page.NoMatches);
    }

    [AvaloniaFact]
    public void ClearFilter_restores_the_list()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Beta Clinic", "SN-B");
        var page = new FollowUpsViewModel();
        page.FilterText = "alpha";
        Assert.Single(page.Items);

        page.ClearFilterCommand.Execute(null);

        Assert.Equal(string.Empty, page.FilterText);
        Assert.False(page.IsFiltering);
        Assert.Equal(2, page.Items.Count);
    }

    [AvaloniaFact]
    public void NoMatches_is_true_only_when_a_filter_hides_everything()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var page = new FollowUpsViewModel();
        Assert.False(page.NoMatches);

        page.FilterText = "zzz-nothing";

        Assert.Empty(page.Items);
        Assert.True(page.NoMatches);
        Assert.False(page.HasNoItems);

        page.ClearFilterCommand.Execute(null);
        Assert.False(page.NoMatches);
    }

    [AvaloniaFact]
    public void HasNoItems_is_true_with_no_follow_ups()
    {
        using var db = TestDatabase.Create();
        var page = new FollowUpsViewModel();

        Assert.True(page.HasNoItems);
        Assert.False(page.NoMatches);

        page.FilterText = "anything";
        Assert.True(page.HasNoItems);
        Assert.False(page.NoMatches);
    }

    [AvaloniaFact]
    public void Status_badge_class_is_neutral_when_open_and_pass_when_resolved()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var open = new FollowUpsViewModel().Items.Single();
        Assert.Equal(StatusBadgeCell.Neutral, open.StatusBadgeClass);

        TestIssues.Resolve(issue.Id, "Fixed by service", DateTime.UtcNow);
        var page = new FollowUpsViewModel { ShowResolved = true };
        var resolved = page.Items.Single(i => i.Issue.Id == issue.Id);

        Assert.Equal("Resolved", resolved.Status);
        Assert.Equal(StatusBadgeCell.Pass, resolved.StatusBadgeClass);
    }
}
