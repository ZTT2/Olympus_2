using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.FieldWork;

/// <summary>What happens to the field-work rows when an account, a service call or a follow-up goes (B3.01, B3.02, B3.03, B3.06), and two small rules of the letter and the extension email.</summary>
public class FieldWorkCleanupTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Deleting_an_account_removes_its_check_ins_and_only_forgets_it_as_buddy_key_holder_or_on_call_person()
    {
        using var db = TestDatabase.Create();
        var (dana, lee, tom) = (Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"), Account("tom", "Tom", "Lane"));
        var admin = Admin;
        GlobalConfig.currentUser = dana;
        var mine = LoneWorkerCheckIns.Start(dana, lee, null, "North", 60, false, Now);
        GlobalConfig.currentUser = lee;
        var theirs = LoneWorkerCheckIns.Start(lee, tom, null, "East", 60, false, Now);
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        GlobalConfig.currentUser = admin;
        var key = SiteKeys.Save(0, site.SiteID!.Value, "Key", "Roof key", null, null);
        SiteKeys.SignOut(key, lee.UserId, "Lee Cho", null, new DateTime(2026, 12, 15));
        OnCallRota.Save(0, new DateTime(2026, 12, 15), lee.UserId, "Lee Cho", "555", null, null);

        UserManager.DeleteUser(lee.UserId!.Value, admin.UserId);

        Assert.Null(LoneWorkerCheckIns.ActiveOf(lee.UserId.Value));                       // Lee's own check-in went with Lee
        var danas = LoneWorkerCheckIns.ActiveOf(dana.UserId!.Value)!;                       // Dana's stays, with no buddy now
        Assert.Equal(mine.Id, danas.Id);
        Assert.Equal(0, danas.BuddyUserId);
        Assert.Null(SiteKeys.ForSite(site.SiteID.Value, new DateTime(2026, 12, 15)).Single().HolderUserId);
        Assert.Equal("Lee Cho", SiteKeys.ForSite(site.SiteID.Value, new DateTime(2026, 12, 15)).Single().HolderName);
        Assert.Null(OnCallRota.ForWeek(new DateTime(2026, 12, 15)).Single().UserId);
        Assert.NotEqual(theirs.Id, danas.Id);
    }

    [Fact]
    public void Deleting_the_person_of_a_check_in_that_names_a_buddy_works()
    {
        using var db = TestDatabase.Create();
        var (dana, lee) = (Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        GlobalConfig.currentUser = dana;
        LoneWorkerCheckIns.Start(dana, lee, null, "North", 60, false, Now);
        GlobalConfig.currentUser = Admin;
        UserManager.DeleteUser(dana.UserId!.Value, GlobalConfig.currentUser.UserId);
        Assert.Empty(LoneWorkerCheckIns.Overdue(lee.UserId!.Value, Now.AddHours(3)));
    }

    [Fact]
    public void Deleting_a_service_call_or_a_follow_up_removes_the_flag_that_it_took_the_unit_down()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (_, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var unitId = unit.id!.Value;
        var call = ServiceCalls.Add(unitId, new DateTime(2026, 12, 1), new DateTime(2026, 12, 4), "GE", "Tube");
        UnitDowntime.SetTookDown(unitId, UnitDowntime.KindServiceCall, call, true);
        long issue;
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            issue = Db.Insert(transaction, "INSERT INTO TestIssues (UnitID, SessionID, TestID, TestName, Severity, OpenedDate) VALUES ($u, 0, 'kvp', 'kVp accuracy', 'Minor', '2026-12-01')", ("$u", unitId));
            transaction.Commit();
        }

        UnitDowntime.SetTookDown(unitId, UnitDowntime.KindFollowUp, (int)issue, true);
        Assert.Equal(2, UnitDowntime.Records(unitId).Count);
        ServiceCalls.Delete(call);
        Assert.Equal(UnitDowntime.KindFollowUp, Assert.Single(UnitDowntime.Records(unitId)).Kind);
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            TestIssues.RecordDeleted(transaction, "ID = $i", ("$i", (int)issue));
            transaction.Commit();
        }

        Assert.Empty(UnitDowntime.Records(unitId));
    }

    [Fact]
    public void The_annual_summary_counts_downtime_over_its_own_period_not_the_calendar_year()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        UnitDowntime.AddManual(unit.id!.Value, new DateTime(2026, 1, 1), new DateTime(2026, 1, 5), null);   // before the twelve months
        UnitDowntime.AddManual(unit.id.Value, new DateTime(2026, 8, 1), new DateTime(2026, 8, 3), null);
        var today = new DateTime(2026, 12, 15);
        var period = AnnualPeriod.LastTwelveMonths(today);
        Assert.Equal(8, AnnualSiteSummaryData.Read(site.SiteID!.Value, AnnualPeriod.CalendarYear(2026, today), today)!.Downtime.Single().Days);
        Assert.Equal(3, AnnualSiteSummaryData.Read(site.SiteID.Value, new AnnualPeriod(new DateTime(2026, 6, 1), today, "Jun to Dec"), today)!.Downtime.Single().Days);
        Assert.NotNull(period);
    }

    [Fact]
    public void A_name_that_only_contains_the_physicists_is_not_a_match()
    {
        var dana = new User { Username = "dreyes", FirstName = "Dana", LastName = "Reyes" };
        Assert.True(QualificationLetters.Names("Dana Reyes", dana));
        Assert.True(QualificationLetters.Names(" dreyes ", dana));
        Assert.False(QualificationLetters.Names("Dana Reyes-Smith", dana));
        Assert.False(QualificationLetters.Names("Dr. Dana Reyes and Lee Cho", dana));
    }

    [Fact]
    public void Adding_time_after_the_email_went_out_queues_a_new_one_for_the_new_end()
    {
        using var db = TestDatabase.Create();
        var (me, buddy) = (Account("dreyes", "Dana", "Reyes"), Account("lcho", "Lee", "Cho"));
        GlobalConfig.currentUser = Admin;
        buddy.EMail = "lee@practice.test";
        UserManager.UpdateUser(buddy);
        buddy = UserManager.GetUser(buddy.UserId!.Value)!;
        var service = ScheduledSends.HasService;
        try
        {
            ScheduledSends.HasService = () => true;
            GlobalConfig.currentUser = me;
            var check = LoneWorkerCheckIns.Start(me, buddy, null, "North", 30, true, Now);
            Db.Execute("UPDATE ScheduledSends SET State = 'Sent' WHERE UserID = $u", ("$u", me.UserId));   // the service sent it when the time ran out
            Assert.False(LoneWorkerCheckIns.HasQueuedEmail(me, check.SendToken));
            LoneWorkerCheckIns.Extend(check.Id, me, 30, Now.AddMinutes(40));
            Assert.True(LoneWorkerCheckIns.HasQueuedEmail(me, check.SendToken));
        }
        finally
        {
            ScheduledSends.HasService = service;
        }
    }
}
