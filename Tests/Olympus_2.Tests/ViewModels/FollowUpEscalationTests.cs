using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Escalated follow-ups: the rule, the Follow-ups inbox's Escalated folder and the Dashboard worklist rows.</summary>
public class FollowUpEscalationTests
{
    [Theory]
    [InlineData(true, TestIssues.Major, false, 7, null)]                       // not told, but not over 7 days yet
    [InlineData(true, TestIssues.Major, false, 8, "Not told 8 days")]
    [InlineData(true, TestIssues.Minor, true, 200, null)]                      // told, and not Critical
    [InlineData(true, TestIssues.Critical, true, 30, null)]                    // Critical, but not over 30 days yet
    [InlineData(true, TestIssues.Critical, true, 41, "Open 41 days")]
    [InlineData(true, TestIssues.Critical, false, 41, "Not told 41 days")]     // both: telling the site comes first
    [InlineData(false, TestIssues.Critical, false, 90, null)]                  // resolved: never escalated
    public void A_follow_up_is_escalated_when_the_site_is_not_told_after_7_days_or_it_is_critical_and_open_over_30(
        bool isOpen, string severity, bool told, int days, string? expected)
    {
        var escalation = FollowUpEscalation.Of(isOpen, severity, told, days);

        Assert.Equal(expected, escalation?.Text);
        if (escalation is null) return;
        Assert.Equal(!told, escalation.SiteNotTold);
        Assert.Equal(severity == TestIssues.Critical && days > FollowUpEscalation.CriticalOpenDays, escalation.CriticalOpenTooLong);
        Assert.False(string.IsNullOrWhiteSpace(escalation.Reason));
    }

    [Fact]
    public void The_limits_are_7_and_30_days()
    {
        Assert.Equal(7, FollowUpEscalation.SiteNotToldDays);
        Assert.Equal(30, FollowUpEscalation.CriticalOpenDays);
    }

    /// <summary>Opens one Major follow-up (one failed result) at a new site, opened on <paramref name="opened"/>.</summary>
    private static TestIssue OpenIssueAt(TestDatabase db, string siteName, string serial, DateTime opened)
    {
        var (_, unit) = db.AddSiteAndUnit(siteName, serial);
        var session = TestingTestData.CompleteSession(unit, opened.Date);
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, opened);
        return TestIssues.Get(includeResolved: true).First(i => i.SessionId == session.Id);
    }

    [AvaloniaFact]
    public void The_Escalated_folder_lists_only_escalated_follow_ups_with_their_badge()
    {
        using var db = TestDatabase.Create();
        var now = DateTime.UtcNow;   // stored as written; the inbox counts days in local time from UTC
        var untoldOld = OpenIssueAt(db, "Alpha Hospital", "SN-A", now.AddDays(-12));          // not told for 12 days
        var toldOld = OpenIssueAt(db, "Beta Clinic", "SN-B", now.AddDays(-40));               // told: Major, so not escalated
        TestIssues.Update(toldOld.Id, TestIssues.Major, null, DateTime.Today.AddDays(-39));
        var critical = OpenIssueAt(db, "Gamma Centre", "SN-C", now.AddDays(-41));             // told, Critical and open 41 days
        TestIssues.Update(critical.Id, TestIssues.Critical, null, DateTime.Today.AddDays(-40));
        OpenIssueAt(db, "Delta Imaging", "SN-D", now.AddDays(-2));                            // new: not escalated yet

        var page = new FollowUpsViewModel();
        var escalated = page.Folders.Single(f => f.Key == FollowUpFolder.Escalated);
        Assert.Equal(2, escalated.Count);
        Assert.True(escalated.ShowsAlert);

        page.SelectFolderCommand.Execute(escalated);

        Assert.Equal(new[] { untoldOld.Id, critical.Id }, page.Items.Select(i => i.Issue.Id));   // site not told first
        Assert.All(page.Items, i => Assert.True(i.IsEscalated));
        Assert.Equal("Not told 12 days", page.Items[0].EscalationText);
        Assert.Equal("Open 41 days", page.Items[1].EscalationText);
        Assert.Equal("Escalated", page.ListTitle);

        page.SelectFolderCommand.Execute(page.Folders.Single(f => f.Key == FollowUpFolder.Open));
        Assert.Equal(4, page.Items.Count);
        Assert.False(page.Items.Single(i => i.Issue.Id == toldOld.Id).IsEscalated);
        Assert.Equal(string.Empty, page.Items.Single(i => i.Issue.Id == toldOld.Id).EscalationText);
    }

    [AvaloniaFact]
    public void The_Escalated_folder_is_empty_when_nothing_is_escalated()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A", DateTime.UtcNow.AddDays(-1));
        var page = new FollowUpsViewModel();

        page.SelectFolderCommand.Execute(page.Folders.Single(f => f.Key == FollowUpFolder.Escalated));

        Assert.Empty(page.Items);
        Assert.True(page.FolderIsEmpty);
        Assert.Equal("Nothing is escalated", page.FolderEmptyTitle);
    }

    [Fact]
    public void A_Dashboard_worklist_row_says_why_a_follow_up_is_escalated()
    {
        var today = new DateTime(2026, 12, 8);
        TestIssue Issue(string severity, DateTime opened, DateTime? told) =>
            new(1, 1, "t", "Tube output", severity, told, null, opened, null, null, null);

        var untold = WorkItem.For(Issue(TestIssues.Minor, today.AddDays(-9), null), null, today);
        Assert.Equal("Not told 9 days", untold.StateText);
        Assert.True(untold.IsFail);
        Assert.True(untold.IsEscalated);

        var critical = WorkItem.For(Issue(TestIssues.Critical, today.AddDays(-41), today.AddDays(-40)), null, today);
        Assert.Equal("Open 41 days", critical.StateText);
        Assert.True(critical.IsEscalated);

        var fresh = WorkItem.For(Issue(TestIssues.Major, today.AddDays(-3), null), null, today);
        Assert.Equal("Follow-up open", fresh.StateText);
        Assert.False(fresh.IsFail);
        Assert.False(fresh.IsEscalated);
    }
}
