using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Follow-ups page's board (FUP.11), bulk resolve (FUP.18), root-cause groups (FUP.04) and fix-by day (FUP.01).</summary>
public class FollowUpIdeasViewModelTests
{
    private static void SignIn() =>
        GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.ideas", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static FollowUpsViewModel PageWithIssues(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit("Ideas Hospital", "SN-I");
        TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-40), scale: 3.0);
        // A second open follow-up of the same session, so the bulk and group actions have two rows of one unit.
        using (var connection = Db.Open())
            Db.Execute(connection, """
                                   INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate)
                                   SELECT SessionID, TestID || '-b', TestName || ' (second)', Severity, OpenedDate FROM TestIssues ORDER BY ID LIMIT 1
                                   """);
        SignIn();
        return new FollowUpsViewModel();
    }

    [AvaloniaFact]
    public void The_board_puts_untold_follow_ups_in_Not_told_and_Move_to_Told_records_the_day()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = PageWithIssues(db);
            page.Filters.ViewMode = FollowUpsViewModel.BoardMode;
            Assert.True(page.IsBoard);
            var notTold = page.BoardLanes.Single(l => l.Stage == FollowUpStages.NotTold);
            Assert.NotEmpty(notTold.Cards);

            var card = notTold.Cards[0];
            var move = card.Moves.Single(m => m.Stage == FollowUpStages.Told);
            page.MoveCardCommand.Execute(move);

            Assert.NotNull(TestIssues.Get(card.Row.Issue.UnitId).Single(i => i.Id == card.Row.Issue.Id).NotifiedDate);
            Assert.Contains(page.BoardLanes.Single(l => l.Stage == FollowUpStages.Told).Cards, c => c.Row.Issue.Id == card.Row.Issue.Id);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Bulk_resolve_closes_every_selected_follow_up_with_the_one_note()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = PageWithIssues(db);
            var rows = page.Items.ToList();
            Assert.True(rows.Count >= 2);
            page.SetSelectedRows(rows);

            page.ResolveSelectedCommand.Execute(null);
            Assert.True(page.HasBulkMessage);   // no note yet

            page.BulkResolution = "Tube replaced; retest passed";
            page.ResolveSelectedCommand.Execute(null);
            var unitId = rows[0].Issue.UnitId;
            Assert.Empty(TestIssues.Get(unitId));
            Assert.All(TestIssues.Get(unitId, includeResolved: true), i => Assert.Equal("Tube replaced; retest passed", i.Resolution));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Resolving_a_root_cause_resolves_the_follow_ups_grouped_under_it()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = PageWithIssues(db);
            var rows = page.Items.ToList();
            Assert.True(rows.Count >= 2);
            page.SetSelectedRows(rows);
            page.GroupSelectedCommand.Execute(null);

            var root = page.Items.Single(r => r.HasLinked);
            Assert.Equal(rows.Count - 1, root.LinkedCount);
            page.Selected = root;
            page.Resolution = "Generator board replaced";
            page.ResolveCommand.Execute(null);

            Assert.Empty(TestIssues.Get(root.Issue.UnitId));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void An_open_follow_up_past_its_severity_default_is_overdue()
    {
        using var db = TestDatabase.Create();
        try
        {
            var page = PageWithIssues(db);
            var row = page.Items.First();
            var days = FollowUpDue.DefaultDays(row.Issue.Severity);
            Assert.Equal(row.DaysOpen > days, row.IsOverdue);

            page.Selected = row;
            page.DueDate = DateTime.Today.AddDays(-1);
            page.SaveCommand.Execute(null);
            Assert.True(page.Items.Single(r => r.Issue.Id == row.Issue.Id).IsOverdue);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
