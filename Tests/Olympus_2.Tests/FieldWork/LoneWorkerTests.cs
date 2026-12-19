using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.FieldWork;

/// <summary>Lone-worker check-in (B3.02): start, I'm out, add 30 minutes, the buddy's notice, the queued email, and off by default.</summary>
public class LoneWorkerTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0, DateTimeKind.Utc);

    private static void SettingsTable()
    {
        using var connection = Db.Open();
        Db.Execute(connection, AppSettings.TableSql);
        Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
    }

    private static (User Me, User Buddy) People()
    {
        var me = Account("dreyes", "Dana", "Reyes");
        var buddy = Account("lcho", "Lee", "Cho");
        return (me, buddy);
    }

    [Fact]
    public void It_is_off_until_turned_on()
    {
        using var db = TestDatabase.Create();
        SettingsTable();
        GlobalConfig.currentUser = Admin;
        Assert.False(LoneWorkerCheckIns.IsOn());
        SiteWorkspaceViewStore.SaveLoneWorker(true);
        Assert.True(LoneWorkerCheckIns.IsOn());
    }

    [Fact]
    public void A_check_in_needs_a_place_a_buddy_who_is_someone_else_and_sensible_minutes_and_only_one_at_a_time()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = People();
        Assert.Null(LoneWorkerCheckIns.Problem(me, buddy.UserId, 60, "Mercy North", false));
        Assert.NotNull(LoneWorkerCheckIns.Problem(me, null, 60, "Mercy North", false));
        Assert.NotNull(LoneWorkerCheckIns.Problem(me, me.UserId, 60, "Mercy North", false));
        Assert.NotNull(LoneWorkerCheckIns.Problem(me, buddy.UserId, 60, " ", false));
        Assert.NotNull(LoneWorkerCheckIns.Problem(me, buddy.UserId, 0, "Mercy North", false));
        Assert.NotNull(LoneWorkerCheckIns.Problem(me, buddy.UserId, 60, "Mercy North", true));
        GlobalConfig.currentUser = me;
        LoneWorkerCheckIns.Start(me, buddy, null, "Mercy North", 60, false, Now);
        Assert.ThrowsAny<Exception>(() => LoneWorkerCheckIns.Start(me, buddy, null, "Elsewhere", 30, false, Now));
    }

    [Fact]
    public void The_time_runs_out_for_both_the_person_and_the_buddy_and_checking_out_ends_it()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = People();
        GlobalConfig.currentUser = me;
        var check = LoneWorkerCheckIns.Start(me, buddy, null, "Mercy North", 60, false, Now);
        Assert.Empty(LoneWorkerCheckIns.Overdue(buddy.UserId!.Value, Now.AddMinutes(59)));
        Assert.Single(LoneWorkerCheckIns.Overdue(buddy.UserId.Value, Now.AddMinutes(61)));
        Assert.Single(LoneWorkerCheckIns.Overdue(me.UserId!.Value, Now.AddMinutes(61)));
        Assert.Contains("over", check.LeftText(Now.AddMinutes(65)));
        LoneWorkerCheckIns.CheckOut(check.Id, me, Now.AddMinutes(50));
        Assert.Null(LoneWorkerCheckIns.ActiveOf(me.UserId.Value));
        Assert.Empty(LoneWorkerCheckIns.Overdue(buddy.UserId.Value, Now.AddMinutes(90)));
    }

    [Fact]
    public void Adding_time_moves_the_end_and_only_the_person_can_do_it()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = People();
        GlobalConfig.currentUser = me;
        var check = LoneWorkerCheckIns.Start(me, buddy, null, "Mercy North", 60, false, Now);
        LoneWorkerCheckIns.Extend(check.Id, me, 30, Now.AddMinutes(10));
        Assert.Equal(Now.AddMinutes(90), LoneWorkerCheckIns.ActiveOf(me.UserId!.Value)!.ExpectedEndUtc);
        Assert.Empty(LoneWorkerCheckIns.Overdue(buddy.UserId!.Value, Now.AddMinutes(70)));
        Assert.Throws<UnauthorizedAccessException>(() => LoneWorkerCheckIns.Extend(check.Id, buddy, 30, Now));
        Assert.Throws<UnauthorizedAccessException>(() => LoneWorkerCheckIns.CheckOut(check.Id, buddy, Now));
    }

    [Fact]
    public void The_email_is_queued_for_the_end_moved_with_it_and_cancelled_on_check_out()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = People();
        GlobalConfig.currentUser = Admin;
        buddy.EMail = "lee@practice.test";
        UserManager.UpdateUser(buddy);
        var service = ScheduledSends.HasService;
        try
        {
            ScheduledSends.HasService = () => true;
            GlobalConfig.currentUser = me;
            var check = LoneWorkerCheckIns.Start(me, buddy, null, "Mercy North", 60, true, Now);
            Assert.True(LoneWorkerCheckIns.HasQueuedEmail(me, check.SendToken));
            LoneWorkerCheckIns.Extend(check.Id, me, 30, Now);
            Assert.True(LoneWorkerCheckIns.HasQueuedEmail(me, check.SendToken));
            LoneWorkerCheckIns.CheckOut(check.Id, me, Now);
            Assert.False(LoneWorkerCheckIns.HasQueuedEmail(me, check.SendToken));
        }
        finally
        {
            ScheduledSends.HasService = service;
        }
    }

    [Fact]
    public void An_overdue_check_in_is_a_notice_for_the_buddy_that_names_the_person_and_one_for_the_person_to_check_out()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = People();
        GlobalConfig.currentUser = me;
        LoneWorkerCheckIns.Start(me, buddy, null, "Mercy North", 30, false, Now);
        var late = LoneWorkerCheckIns.Overdue(buddy.UserId!.Value, Now.AddMinutes(45));
        var forBuddy = NotificationBuilder.Build(NotificationSources.Empty with { LoneWorkers = late, ForUserId = buddy.UserId.Value }, Now.AddMinutes(45)).Single(i => i.Kind == NotificationKind.LoneWorker);
        Assert.Contains("Dana Reyes has not checked out", forBuddy.Title);
        var forMe = NotificationBuilder.Build(NotificationSources.Empty with { LoneWorkers = late, ForUserId = me.UserId!.Value }, Now.AddMinutes(45)).Single(i => i.Kind == NotificationKind.LoneWorker);
        Assert.StartsWith("Check out", forMe.Title);
    }

    [AvaloniaFact]
    public void The_dialog_starts_a_check_in_and_then_shows_the_time_left_with_I_m_Out()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = People();
        GlobalConfig.currentUser = me;
        var vm = new LoneWorkerViewModel(null, me, null, () => Now);
        Assert.True(vm.IsStarting);
        Assert.True(vm.HasBuddies);
        vm.StartCommand.Execute(null);   // nothing chosen yet
        Assert.NotNull(vm.ValidationMessage);
        vm.Place = "Mercy North";
        vm.Buddy = buddy.DisplayName;
        vm.StartCommand.Execute(null);
        Assert.False(vm.IsStarting);
        Assert.Contains("left", vm.LeftText);
        vm.CheckOutCommand.Execute(null);
        Assert.Null(LoneWorkerCheckIns.ActiveOf(me.UserId!.Value));   // checking out closes the dialog
    }
}
