using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Planning;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.VisitPlanning;

/// <summary>Reschedule Day (Q15): one transaction, one undo, clashes named, and a draft for each site that nobody sends.</summary>
public class DayRescheduleTests
{
    private static readonly DateTime Thursday = new(2026, 12, 17), Friday = new(2026, 12, 18);

    private static (User Dana, User Lee, Sites Site, CalendarTask Visit, CalendarTask Call) Day(TestDatabase db)
    {
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = Admin;
        User dana = Account("dreyes", "Dana", "Reyes"), lee = Account("lcho", "Lee", "Cho");
        var (site, _) = db.AddSiteAndUnit("Mercy Hospital");
        GlobalConfig.currentUser = dana;
        var visit = Task(dana, Thursday.AddHours(9), Thursday.AddHours(12), siteId: site.SiteID);
        var call = Task(dana, Thursday.AddHours(13), Thursday.AddHours(14), "Call the vendor", TaskKind.Task);
        return (dana, lee, site, visit, call);
    }

    private static (int User, DateTime Start, DateTime End) Place(CalendarTask task)
    {
        var t = CalendarTaskRepository.GetTask(task.Id)!;
        return (t.AssignedUserId, t.StartAt, t.EndAt);
    }

    [Fact]
    public void The_whole_day_moves_with_its_times_and_one_undo_puts_it_back()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, _, visit, call) = Day(db);
        Task(dana, Thursday, Thursday.AddDays(1), "Dentist", TaskKind.Away);
        Task(lee, Friday.AddHours(10), Friday.AddHours(11), "Lee's meeting", TaskKind.Task, actor: lee);

        var plan = DayReschedule.Preview(dana, Thursday, Friday, lee);

        Assert.Equal([visit.Id, call.Id], plan.Moves.Select(m => m.Task.Id));
        Assert.Contains("time away does not move", Assert.Single(plan.Staying));
        Assert.Contains("Lee Cho has Lee's meeting then", Assert.Single(plan.Moves[0].Clashes));
        Assert.Equal(1, plan.Clashes);

        DayReschedule.Apply(plan, dana);
        Assert.Equal((lee.UserId!.Value, Friday.AddHours(9), Friday.AddHours(12)), Place(visit));
        Assert.Equal((lee.UserId!.Value, Friday.AddHours(13), Friday.AddHours(14)), Place(call));
        Assert.Contains(AuditTrail.For("CalendarTask", visit.Id.ToString()), e => e.Field == "AssignedTo");

        DayReschedule.Undo(plan, dana);
        Assert.Equal((dana.UserId!.Value, Thursday.AddHours(9), Thursday.AddHours(12)), Place(visit));
        Assert.Equal((dana.UserId!.Value, Thursday.AddHours(13), Thursday.AddHours(14)), Place(call));
    }

    /// <summary>A day given to a colleague (D85): the colleague gets one notice that names the tasks, and Undo takes it back.</summary>
    [Fact]
    public void The_colleague_who_gets_the_day_gets_one_notice()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, _, _, _) = Day(db);
        string[] Notices(User who) => Olympus_2.ViewModels.Notifications.NotificationBuilder
            .Build(Olympus_2.Services.Notifications.NotificationSources.Read(who.UserId!.Value, DateTime.Now), DateTime.Now)
            .Where(n => n.Kind == Olympus_2.ViewModels.Notifications.NotificationKind.Mention).Select(n => n.Detail).ToArray();

        DayReschedule.Apply(DayReschedule.Preview(dana, Thursday, Friday, dana), dana);
        Assert.Empty(Notices(dana));   // the same person: nobody to tell
        var plan = DayReschedule.Apply(DayReschedule.Preview(dana, Friday, Thursday, lee), dana);
        var text = Assert.Single(Notices(lee));
        Assert.Contains("Site visit, Call the vendor", text);
        Assert.Contains("Thu 17 Dec", text);
        Assert.DoesNotContain("dreyes", text);
        Assert.Empty(Notices(dana));

        DayReschedule.Undo(plan, dana);
        Assert.Empty(Notices(lee));
        GlobalConfig.currentUser = Admin;
        DayReschedule.Apply(DayReschedule.Preview(dana, Friday, Friday, Admin), Admin);   // an administrator who takes the day over knows it
        Assert.Empty(Notices(Admin));
    }

    [Fact]
    public void A_task_that_changed_since_the_preview_stops_the_whole_move()
    {
        using var db = TestDatabase.Create();
        var (dana, _, _, visit, call) = Day(db);
        var plan = DayReschedule.Preview(dana, Thursday, Friday, dana);
        CalendarTaskRepository.MovePlaces([(plan.Moves[1].From, plan.Moves[1].From with { StartAt = Thursday.AddHours(15), EndAt = Thursday.AddHours(16) })], dana);

        Assert.Equal(CalendarTaskRepository.ChangedSince, Assert.Throws<InvalidOperationException>(() => DayReschedule.Apply(plan, dana)).Message);
        Assert.Equal(Thursday.AddHours(9), Place(visit).Start);   // the first task did not move on its own
        Assert.Equal(Thursday.AddHours(15), Place(call).Start);
    }

    [Fact]
    public void Nobody_moves_a_colleagues_day_but_an_administrator_and_a_client_moves_none()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, _, visit, _) = Day(db);
        var client = Account("site", "Site", "Person", AccessLevels.Client);
        var plan = DayReschedule.Preview(dana, Thursday, Friday, lee);

        Assert.Throws<UnauthorizedAccessException>(() => DayReschedule.Apply(plan, lee));
        Assert.Throws<UnauthorizedAccessException>(() => DayReschedule.Apply(plan, client));
        Assert.Throws<InvalidOperationException>(() => DayReschedule.Apply(DayReschedule.Preview(dana, Thursday, Friday, client), dana));
        Assert.Equal(dana.UserId, Place(visit).User);
        DayReschedule.Apply(plan, Admin);
        Assert.Equal(lee.UserId, Place(visit).User);
    }

    [Fact]
    public void Each_affected_site_gets_one_draft_that_names_people_and_no_login()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, site, _, _) = Day(db);
        Task(dana, Thursday.AddHours(15), Thursday.AddHours(16), siteId: site.SiteID);

        var draft = Assert.Single(DayReschedule.Drafts(DayReschedule.Preview(dana, Thursday, Friday, lee)));

        Assert.Contains("Thursday 17 December 2026", draft.Body);
        Assert.Contains("Friday 18 December 2026", draft.Body);
        Assert.Contains("Lee Cho will come in place of Dana Reyes", draft.Body);
        Assert.DoesNotContain("Call the vendor", draft.Body + draft.Subject);
        Assert.DoesNotContain("dreyes", draft.Body + draft.Subject);
        Assert.Contains("The time does not change", DayReschedule.Drafts(DayReschedule.Preview(dana, Thursday, Thursday, lee))[0].Body);
    }

    [AvaloniaFact]
    public void The_dialog_offers_only_your_own_day_and_then_shows_the_drafts()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, _, visit, _) = Day(db);
        var dialog = new RescheduleDayViewModel(null, dana, CalendarTaskRepository.GetUsers(), Thursday);
        DayReschedulePlan? moved = null;
        dialog.OnMoved = p => moved = p;
        Assert.False(dialog.CanChoosePerson);
        Assert.Equal(dana.UserId, Assert.Single(dialog.People).UserId);
        Assert.Equal("2 tasks to Fri 18 Dec · no clashes", dialog.Summary);

        dialog.NewDay = Thursday;
        Assert.False(dialog.MoveCommand.CanExecute(null));   // same day, same person
        dialog.ToPerson = dialog.Colleagues.First(u => u.UserId == lee.UserId);
        dialog.MoveCommand.Execute(null);

        Assert.NotNull(moved);
        Assert.True(dialog.IsMoved);
        Assert.Single(dialog.Drafts);
        Assert.Equal(lee.UserId, Place(visit).User);
    }

    [AvaloniaFact]
    public void Time_off_says_what_is_booked_and_offers_the_same_days_for_cover()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, _, _, _) = Day(db);
        var dialog = new TimeOffViewModel(null, dana, CalendarTaskRepository.GetUsers(), Thursday.AddDays(-2)) { From = Thursday, To = Friday, Note = "private" };
        dialog.SaveTimeOffCommand.Execute(null);

        Assert.Null(dialog.ErrorMessage);
        Assert.Contains("2 tasks are already booked", dialog.BookedText);
        Assert.Equal("private", Assert.Single(dialog.Entries).Note);
        Assert.Equal((Thursday, Friday), (dialog.CoverFrom, dialog.CoverTo));
        dialog.CoverPerson = dialog.CoverChoices.First(u => u.UserId == lee.UserId);
        dialog.AddCoverCommand.Execute(null);
        Assert.Equal("Lee Cho", Assert.Single(dialog.Covers).CoverName);
        Assert.True(dialog.Changed);
        dialog.EndCoverCommand.Execute(dialog.Covers[0]);
        dialog.DeleteCommand.Execute(dialog.Entries[0]);
        Assert.True(dialog is { HasNoCovers: true, HasNoEntries: true });
    }

    [AvaloniaFact]
    public void A_booking_check_stops_once_for_the_same_warnings()
    {
        using var db = TestDatabase.Create();
        var (dana, _, _, _, _) = Day(db);
        PublicHolidaysSave(Friday);
        var check = new BookingCheck();
        check.Show([Booking.Visit(dana, null, [], Friday)]);
        Assert.Contains("public holiday", check.Text);
        Assert.True(check.Stops());
        Assert.False(check.Stops());
        check.Show([Booking.Visit(dana, null, [], Thursday)]);
        Assert.False(check.HasWarnings || check.Stops());
        check.Show([Booking.Visit(dana, null, [], Friday)]);
        Assert.False(check.Stops());   // the same warning was read before

        Db.Execute("ALTER TABLE TimeOff RENAME COLUMN FromDate TO Broken");   // a check that fails is not "nothing in the way"
        check.Show([Booking.Visit(dana, null, [], Thursday)]);
        Assert.Equal(BookingWarningKind.NotChecked, Assert.Single(check.Warnings).Kind);
        Assert.True(check.Stops());

        static void PublicHolidaysSave(DateTime day)
        {
            var before = GlobalConfig.currentUser;
            GlobalConfig.currentUser = Admin;
            PublicHolidays.Save(0, day, "Founders Day");
            GlobalConfig.currentUser = before;
        }
    }
}
