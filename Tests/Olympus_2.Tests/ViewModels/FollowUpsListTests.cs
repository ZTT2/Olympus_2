using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Follow-ups list: the filter, its "no match" state and the status tone.</summary>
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

    /// <summary>Types into the filter bar's search and applies it at once (no 200 ms pause in a test).</summary>
    private static void Type(FollowUpsViewModel page, string text)
    {
        page.Filters.SearchText = text;
        page.Filters.CommitSearch();
    }

    [AvaloniaFact]
    public void Filter_narrows_the_list_ignores_case_and_clears_back_to_the_full_list()
    {
        using var db = TestDatabase.Create();
        var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Beta Clinic", "SN-B");
        var page = new FollowUpsViewModel();
        Assert.Equal(2, page.Items.Count);

        Type(page, "aLPHA");

        Assert.Equal(alpha.Id, page.Items.Single().Issue.Id);
        Assert.True(page.Filters.HasActiveFilters);
        Assert.False(page.HasNoItems);
        Assert.False(page.NoMatches);

        page.ClearFilterCommand.Execute(null);

        Assert.Equal(string.Empty, page.Filters.SearchText);
        Assert.False(page.Filters.HasActiveFilters);
        Assert.Equal(2, page.Items.Count);
    }

    [AvaloniaFact]
    public void Typing_in_the_filter_keeps_unsaved_edits_of_a_follow_up_that_is_still_shown()
    {
        using var db = TestDatabase.Create();
        var alpha = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        OpenIssueAt(db, "Beta Clinic", "SN-B");
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single(i => i.Issue.Id == alpha.Id);
        page.Resolution = "Collimator recalibrated";
        page.Severity = TestIssues.Critical;

        Type(page, "alpha");

        Assert.Equal(alpha.Id, page.Selected?.Issue.Id);
        Assert.Equal("Collimator recalibrated", page.Resolution);
        Assert.Equal(TestIssues.Critical, page.Severity);
    }

    [AvaloniaFact]
    public void NoMatches_is_true_only_when_a_filter_hides_everything()
    {
        using var db = TestDatabase.Create();
        OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var page = new FollowUpsViewModel();
        Assert.False(page.NoMatches);

        Type(page, "zzz-nothing");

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

        Type(page, "anything");
        Assert.True(page.HasNoItems);
        Assert.False(page.NoMatches);
    }

    [AvaloniaFact]
    public void Status_tone_is_info_when_open_and_ok_when_resolved()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssueAt(db, "Alpha Hospital", "SN-A");
        var open = new FollowUpsViewModel().Items.Single();
        Assert.Equal(StatusBadgeCell.Info, open.StatusTone);

        TestIssues.Resolve(issue.Id, "Fixed by service", DateTime.UtcNow);
        var page = new FollowUpsViewModel();
        page.Filters.Chip(FollowUpsViewModel.ResolvedChip)!.IsActive = true;
        var resolved = page.Items.Single(i => i.Issue.Id == issue.Id);

        Assert.Equal("Resolved", resolved.Status);
        Assert.Equal(StatusBadgeCell.Ok, resolved.StatusTone);
    }
}
