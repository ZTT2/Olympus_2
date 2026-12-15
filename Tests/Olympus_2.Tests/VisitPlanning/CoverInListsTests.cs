using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using Olympus_2.ViewModels.Notifications;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>A covered colleague's work in the lists of the person who covers (Q16): marked, read when the list is read, gone after the last day.</summary>
public class CoverInListsTests
{
    private static (User Dana, User Lee, Units Unit, int Cover) Covered(TestDatabase db)
    {
        CalendarTaskRepository.EnsureTables();
        User admin = Admin, dana = Account("dreyes", "Dana", "Reyes"), lee = Account("lcho", "Lee", "Cho");
        GlobalConfig.currentUser = admin;
        var (site, unit) = db.AddSiteAndUnit();
        Db.Execute("UPDATE Units SET Owner = 'Dana Reyes' WHERE ID = $id", ("$id", unit.id));
        unit.Owner = "Dana Reyes";
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "X-Ray", TestDate = DateTime.Today.AddYears(-2), TestType = TestSession.TestTypes[0], Physicist = "Dana Reyes",
            Status = TestSession.Complete, Results = { new Models.Testing.TestResult { TestId = "a", TestName = "HVL", Status = TestStatus.Fail, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);
        if (TestIssues.Get().Count == 0) TestIssues.OpenForFailures(session, DateTime.Now);
        Task(dana, DateTime.Today, DateTime.Today.AddDays(1), "Survey Cedar Ridge", siteId: site.SiteID, actor: admin);
        RecordComments.Add("Unit", unit.id.Value, CommentKind.Comment, "@Dana Reyes please call the site", admin);
        var cover = WorkCoverStore.Add(dana.UserId!.Value, lee.UserId!.Value, DateTime.Today, DateTime.Today.AddDays(2), admin);
        GlobalConfig.currentUser = lee;
        return (dana, lee, unit, cover);
    }

    [AvaloniaFact]
    public void A_weather_warning_on_a_covered_visit_reschedules_the_colleagues_day()
    {
        using var db = TestDatabase.Create();
        var (dana, _, _, _) = Covered(db);
        var admin = Admin;
        GlobalConfig.currentUser = admin;
        WorkCoverStore.Add(dana.UserId!.Value, admin.UserId!.Value, DateTime.Today, DateTime.Today.AddDays(2), admin);
        var page = new DashboardViewModel();
        page.SelectedScope = page.Scopes.Single(s => s.Label == DashboardScope.MyUnitsLabel);
        var visit = page.NextVisit!.Visit;
        Assert.Equal("Cover for Dana Reyes", visit.CoverMark);
        var row = new VisitForecastRow(visit, new DayForecast(DateTime.Today, "Snow Likely", 18, 30, 0, "Snow", [], true), "Tomorrow", "Snow", true);

        var dialog = page.RescheduleFor(row);

        Assert.Equal("Cover for Dana Reyes · Snow", row.DetailText);
        Assert.Equal(dana.UserId, dialog.Person!.UserId);
        Assert.Equal("Survey Cedar Ridge", Assert.Single(dialog.Moves).Name);
    }

    private static void EndCover(int id)
    {
        var me = GlobalConfig.currentUser;
        GlobalConfig.currentUser = Admin;
        WorkCoverStore.Delete(id, Admin);
        GlobalConfig.currentUser = me;
    }

    [AvaloniaFact]
    public void The_dashboard_lists_the_sites_and_units_with_the_mark_until_cover_ends()
    {
        using var db = TestDatabase.Create();
        var (_, lee, unit, cover) = Covered(db);
        var page = new DashboardViewModel();
        Assert.StartsWith("You cover for Dana Reyes until", page.CoverSummary);
        var mine = page.Scopes.Single(s => s.Label == DashboardScope.MyUnitsLabel);
        Assert.True(mine.Includes(unit));
        page.SelectedScope = mine;
        Assert.Equal("Cover for Dana Reyes", Assert.Single(page.SiteRows).CoverText);
        Assert.Equal("Cover for Dana Reyes", page.NextVisit!.Visit.CoverMark);

        Assert.Equal("Dana Reyes", EquipmentManager.GetUnits().Single().Owner);   // nothing was rewritten
        EndCover(cover);
        page = new DashboardViewModel();
        Assert.Null(page.CoverSummary);
        Assert.False(page.Scopes.Single(s => s.Label == DashboardScope.MyUnitsLabel).Includes(unit));
        Assert.Null(page.NextVisit);
        Assert.Equal(lee.UserId, GlobalConfig.currentUser!.UserId);
    }

    [AvaloniaFact]
    public void Notices_follow_ups_and_tasks_carry_the_mark_and_the_task_stays_read_only()
    {
        using var db = TestDatabase.Create();
        var (_, lee, _, cover) = Covered(db);
        var items = NotificationBuilder.Build(NotificationSources.Read(lee.UserId!.Value, DateTime.Now), DateTime.Now);
        Assert.Contains(items, i => i.Kind == NotificationKind.Mention && i.Title.EndsWith("mentioned Dana Reyes", StringComparison.Ordinal) && i.Detail.StartsWith("Cover for", StringComparison.Ordinal));
        Assert.Contains(items, i => i.Title == "Survey Cedar Ridge" && i.Detail.Contains("Cover for Dana Reyes", StringComparison.Ordinal));

        var followUps = new FollowUpsViewModel();
        Assert.Equal("Cover for Dana Reyes", Assert.Single(followUps.Items).CoverText);
        Assert.NotNull(followUps.Filters.Chip(FollowUpsViewModel.CoverChip));

        var boards = new BoardsViewModel();
        boards.SelectedTab = boards.Tabs.Single(t => t.Kind == BoardTabKind.MyTasks);
        var card = boards.Board.Columns.SelectMany(c => c.Cards).Single(c => c.Title == "Survey Cedar Ridge");
        Assert.Contains(card.Pills, p => p.Text == "Cover for Dana Reyes");
        Assert.False(card.CanMove);   // cover shows the work; the right to change it is the role's

        EndCover(cover);
        Assert.Null(Assert.Single(new FollowUpsViewModel().Items).CoverText);
        Assert.Null(new FollowUpsViewModel().Filters.Chip(FollowUpsViewModel.CoverChip));
        Assert.DoesNotContain(NotificationBuilder.Build(NotificationSources.Read(lee.UserId.Value, DateTime.Now), DateTime.Now), i => i.Kind == NotificationKind.Mention || i.Title == "Survey Cedar Ridge");
    }

    [AvaloniaFact]
    public void Plan_week_offers_the_covered_units_and_gives_the_task_to_the_person_who_goes()
    {
        using var db = TestDatabase.Create();
        var (_, lee, unit, cover) = Covered(db);
        var input = WeekPlanInput.Read(lee, DateTime.Today);
        Assert.True(input.Cover.Covers(unit.Owner));
        Assert.Equal(lee.UserId, Assert.Single(input.Physicists).UserId);
        EndCover(cover);
        Assert.True(WeekPlanInput.Read(lee, DateTime.Today).Cover.IsEmpty);
    }
}
