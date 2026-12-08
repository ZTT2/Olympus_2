using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Not synced badges in the pages: a record saved on this computer shows the badge while sync is set up (the triggers
/// put it in the outbox), and no record shows it in standalone mode.
/// </summary>
public class NotSyncedBadgeViewModelTests
{
    private static TestIssue OpenIssue(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit("Alpha Hospital", "SN-A");
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 2));
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, new DateTime(2026, 2, 2, 12, 0, 0, DateTimeKind.Utc));
        return TestIssues.Get(includeResolved: true).First(i => i.SessionId == session.Id);
    }

    private static FollowUpsViewModel FollowUpsPage(bool syncSetUp)
    {
        PendingSyncChanges.SetUpForTests.Value = (_, _) => syncSetUp;
        try
        {
            return new FollowUpsViewModel();
        }
        finally
        {
            PendingSyncChanges.SetUpForTests.Value = null;
        }
    }

    [AvaloniaFact]
    public void A_follow_up_saved_here_shows_the_badge_while_sync_is_set_up()
    {
        using var db = TestDatabase.Create();
        var issue = OpenIssue(db);

        var page = FollowUpsPage(syncSetUp: true);

        Assert.True(page.Items.Single(i => i.Issue.Id == issue.Id).NotSynced);
    }

    [AvaloniaFact]
    public void Standalone_shows_no_badge()
    {
        using var db = TestDatabase.Create();
        OpenIssue(db);

        var page = FollowUpsPage(syncSetUp: false);

        Assert.All(page.Items, row => Assert.False(row.NotSynced));
    }

    [Fact]
    public void A_site_workspace_row_key_names_its_record()
    {
        Assert.Equal(("SiteDocuments", 12L), SiteWorkspaceViewModel.RecordOf("doc12"));
        Assert.Equal(("ShieldingDesigns", 3L), SiteWorkspaceViewModel.RecordOf("sh3"));
        Assert.Equal(("TestSessions", 7L), SiteWorkspaceViewModel.RecordOf("s7"));
        Assert.Equal(("Units", 5L), SiteWorkspaceViewModel.RecordOf("u5"));
        Assert.Equal(("SiteContacts", 9L), SiteWorkspaceViewModel.RecordOf("c9"));
        Assert.Null(SiteWorkspaceViewModel.RecordOf("g:X-ray"));
    }

    [Fact]
    public void A_task_card_carries_its_badge()
    {
        var user = new User { UserId = 1, Username = "admin", AccessLevel = AccessLevels.Administrator };
        var task = new CalendarTask { Id = 4, Name = "Annual survey" };

        Assert.True(TaskCards.Create(task, user, showBoard: false, null, null, notSynced: true).NotSynced);
        Assert.False(TaskCards.Create(task, user, showBoard: false, null, null).NotSynced);
    }
}
