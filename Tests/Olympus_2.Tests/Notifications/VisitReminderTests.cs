using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Messages;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Notifications;

/// <summary>The visit reminder with a prep list (Q65): off by default, two days before, once per visit date, the most specific prep list wins.</summary>
public class VisitReminderTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0);

    private static (User Admin, int Site, int Task) Seed(TestDatabase db, DateTime start)
    {
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var task = new CalendarTask { Name = "Visit North", Kind = TaskKind.Visit, SiteId = north.SiteID, IsScheduled = true, StartAt = start, EndAt = start.AddHours(4),
            AssignedUserId = admin.UserId!.Value, AssignedUserName = admin.Username ?? "", CreatedByUserId = admin.UserId!.Value };
        var id = CalendarTaskRepository.SaveTask(task, [], [], admin);
        return (admin, north.SiteID!.Value, id);
    }

    [Fact]
    public void It_is_off_until_switched_on_then_sends_once_per_visit_date_two_days_before_with_the_most_specific_prep_list()
    {
        using var db = TestDatabase.Create();
        var (_, site, task) = Seed(db, Now.Date.AddDays(2).AddHours(9));
        try
        {
            Assert.False(VisitReminders.IsEnabled());
            Assert.Equal(0, VisitReminders.SendDue(Now));   // off by default: nothing is written to the client
            Assert.Null(ConversationLinks.ArrivalState(task));

            VisitReminders.SetPractice(true, ["Rooms free", "Phantom out"]);
            VisitReminders.SetPrep(VisitReminders.ScopeSite, site, ["Site list: keys at the desk"]);
            Assert.Equal(["Site list: keys at the desk"], VisitReminders.PrepFor(task, site));
            VisitReminders.SetPrep(VisitReminders.ScopeVisit, task, ["Visit list: park at the back"]);
            Assert.Equal(["Visit list: park at the back"], VisitReminders.PrepFor(task, site));
            VisitReminders.SetPrep(VisitReminders.ScopeVisit, task, []);   // cleared: the site's list again
            Assert.Equal(["Site list: keys at the desk"], VisitReminders.PrepFor(task, site));

            Assert.Equal(0, VisitReminders.SendDue(Now.AddDays(-1)));   // three days before: too early
            Assert.Equal(1, VisitReminders.SendDue(Now));
            var state = ConversationLinks.ArrivalState(task)!;
            Assert.NotNull(state);
            Assert.Equal(0, VisitReminders.SendDue(Now));   // never twice for one visit date
            Assert.Equal(0, VisitReminders.SendDue(Now.AddHours(5)));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_visit_that_is_later_or_already_noticed_by_hand_gets_no_reminder_and_the_text_lists_what_to_have_ready()
    {
        using var db = TestDatabase.Create();
        var (_, site, task) = Seed(db, Now.Date.AddDays(10).AddHours(9));
        try
        {
            VisitReminders.SetPractice(true, []);
            Assert.Equal(VisitReminders.DefaultPrep, VisitReminders.PracticePrep());   // an empty list keeps the built-in one
            Assert.Empty(VisitReminders.Due(Now));
            Assert.Single(VisitReminders.Due(Now.AddDays(8)));

            ConversationLinks.SendArrivalNotice(task, site, "Visit", "By hand", Now);
            Assert.Empty(VisitReminders.Due(Now.AddDays(8)));   // the physicist already sent the notice

            var text = VisitReminders.Text("North Clinic", Now.Date.AddDays(2).AddHours(9), ["Ysio"], ["Rooms free", "Phantom out"]);
            Assert.Contains("North Clinic", text);
            Assert.Contains("What to have ready:", text);
            Assert.Contains("- Rooms free", text);
            Assert.Contains("- Phantom out", text);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_client_account_cannot_switch_it_on_or_send_it()
    {
        using var db = TestDatabase.Create();
        var (_, site, _) = Seed(db, Now.Date.AddDays(2).AddHours(9));
        try
        {
            var id = UserManager.AddUser(new User { Username = "cli", FirstName = "Jo", AccessLevel = AccessLevels.Client }, "test-pass");
            ClientAccess.SetSites(id, [site]);
            GlobalConfig.currentUser = UserManager.GetUser(id)!;
            Assert.ThrowsAny<Exception>(() => VisitReminders.SetPractice(true, []));
            Assert.Equal(0, VisitReminders.SendDue(Now));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static (string? Message, string? Conversation, string? Marker, int Messages, int Markers) SendOnAnotherComputer(string taskUid)
    {
        using var db = TestDatabase.Create();
        var (_, _, task) = Seed(db, Now.Date.AddDays(2).AddHours(9));
        try
        {
            // The same visit as the other computer holds it after a sync: the same task Uid.
            Db.Execute("UPDATE CalendarTasks SET Uid = $u WHERE ID = $id", ("$u", taskUid), ("$id", task));
            VisitReminders.SetPractice(true, ["Rooms free"]);
            Assert.Equal(1, VisitReminders.SendDue(Now));
            return (Db.Query("SELECT Uid FROM Messages WHERE Notice IS NOT NULL", r => r.GetString(0)).Single(),
                Db.Query("SELECT Uid FROM Conversations", r => r.GetString(0)).Single(),
                Db.Query("SELECT Uid FROM VisitReminders WHERE Scope = 'Visit'", r => r.GetString(0)).Single(),
                Db.Query("SELECT COUNT(*) FROM Messages", r => r.GetInt32(0)).Single(), Db.Query("SELECT COUNT(*) FROM VisitReminders WHERE Scope = 'Visit'", r => r.GetInt32(0)).Single());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Two_computers_that_both_send_the_reminder_write_the_same_message_conversation_and_marker()
    {
        var taskUid = "0123456789abcdef0123456789abcdef";
        var first = SendOnAnotherComputer(taskUid);
        var second = SendOnAnotherComputer(taskUid);
        Assert.Equal(first, second);   // the same Uids on both: sync joins them into one message, one conversation and one marker
        Assert.Equal(1, first.Messages);
        Assert.Equal(1, first.Markers);
    }

    [Fact]
    public void A_taken_uid_does_not_stop_other_reminders_or_exports()
    {
        using var db = TestDatabase.Create();
        var day = Now.Date.AddDays(2);
        var (admin, site, first) = Seed(db, day.AddHours(9));
        var second = CalendarTaskRepository.SaveTask(new CalendarTask { Name = "Visit North again", Kind = TaskKind.Visit, SiteId = site, IsScheduled = true, StartAt = day.AddHours(13),
            EndAt = day.AddHours(15), AssignedUserId = admin.UserId!.Value, AssignedUserName = admin.Username ?? "", CreatedByUserId = admin.UserId!.Value }, [], [], admin);
        var service = ScheduledSends.HasService;
        var path = Path.Combine(Path.GetTempPath(), "olympus-export-tests", Guid.NewGuid().ToString("N"), ExportScheduleStore.FileName);
        var exports = new ExportScheduleStore(() => path);
        try
        {
            VisitReminders.SetPractice(true, ["Rooms free"]);
            ScheduledSends.HasService = () => true;
            var state = new ExportScheduleState();
            state.Schedules.Add(new ExportSchedule { Source = ExportSource.OpenFollowUps, Frequency = ExportFrequency.Daily, TimeOfDay = "08:00", Recipients = ["boss@practice.test"] });
            exports.Save(admin.UserId!.Value, state);

            // A message of another conversation already holds the Uid the first visit's reminder would take.
            var key = Db.Query("SELECT Uid FROM CalendarTasks WHERE ID = $t", r => r.GetString(0), ("$t", first)).Single() + ":" + day.ToString("yyyy-MM-dd");
            using (var connection = Db.Open())
            using (var transaction = Db.BeginWrite(connection))
            {
                var other = Conversations.StartIn(transaction, site, "Something else", Now, null);
                Conversations.SendIn(transaction, other, "A message that is no arrival notice", Now, null, SyncUid.Deterministic("Messages", "visit-reminder:" + key));
                transaction.Commit();
            }

            var problems = new List<string>();
            QolStartupJobs.Run(admin.UserId!.Value, Now, (what, _) => problems.Add(what), exports);

            Assert.NotNull(ConversationLinks.ArrivalState(first));    // the visit with the taken Uid is still reminded, under a random Uid
            Assert.NotNull(ConversationLinks.ArrivalState(second));   // the other visit is reminded
            Assert.Single(ScheduledSends.Queue(admin.UserId!.Value));   // the export was queued
            Assert.Equal(1, Db.Query("SELECT COUNT(*) FROM Messages WHERE Body = 'A message that is no arrival notice'", r => r.GetInt32(0)).Single());   // the other message is untouched
        }
        finally
        {
            ScheduledSends.HasService = service;
            GlobalConfig.currentUser = null;
        }
    }
}
