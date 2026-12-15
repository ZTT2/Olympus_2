using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Lists;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Notifications;

/// <summary>Schedule any export by email (Q80): once per period, on this computer, queued as an email for the service; an outside address is warned about.</summary>
public class ExportScheduleTests
{
    private static ExportScheduleStore NewStore()
    {
        var path = Path.Combine(Path.GetTempPath(), "olympus-export-tests", Guid.NewGuid().ToString("N"), ExportScheduleStore.FileName);
        return new ExportScheduleStore(() => path);
    }

    [Fact]
    public void Daily_weekly_and_monthly_periods_are_due_at_their_time_and_once()
    {
        var monthly = new ExportSchedule { Frequency = ExportFrequency.MonthlyFirstMonday, TimeOfDay = "08:00" };
        Assert.Equal(new DateTime(2026, 12, 7), ExportSchedules.FirstMonday(new DateTime(2026, 12, 20)));   // 7 Dec 2026 is a Monday
        Assert.False(ExportSchedules.IsDue(monthly, new DateTime(2026, 12, 7, 7, 59, 0)));
        Assert.True(ExportSchedules.IsDue(monthly, new DateTime(2026, 12, 7, 8, 0, 0)));
        Assert.True(ExportSchedules.IsDue(monthly, new DateTime(2026, 12, 20, 9, 0, 0)));   // opened late: still runs for the month
        monthly.LastPeriod = ExportSchedules.PeriodKey(monthly, new DateTime(2026, 12, 7, 8, 5, 0));
        Assert.False(ExportSchedules.IsDue(monthly, new DateTime(2026, 12, 20, 9, 0, 0)));
        Assert.True(ExportSchedules.IsDue(monthly, new DateTime(2027, 1, 4, 9, 0, 0)));   // first Monday of January 2027

        var weekly = new ExportSchedule { Frequency = ExportFrequency.Weekly, TimeOfDay = "17:30" };
        Assert.True(ExportSchedules.IsDue(weekly, new DateTime(2026, 12, 9, 12, 0, 0)));   // Wednesday noon: this Monday 17:30 has passed, so it is due this week
        Assert.False(ExportSchedules.IsDue(weekly, new DateTime(2026, 12, 7, 17, 0, 0)));   // Monday 17:00: not yet
        Assert.Equal("2026-12-07", ExportSchedules.PeriodKey(weekly, new DateTime(2026, 12, 13, 12, 0, 0)));   // Sunday belongs to the week of Monday 7th

        var daily = new ExportSchedule { Frequency = ExportFrequency.Daily, TimeOfDay = "06:15", Active = false };
        Assert.False(ExportSchedules.IsDue(daily, new DateTime(2026, 12, 9, 12, 0, 0)));   // off
        daily.Active = true;
        Assert.True(ExportSchedules.IsDue(daily, new DateTime(2026, 12, 9, 12, 0, 0)));
    }

    [Fact]
    public void A_due_export_is_queued_as_an_email_only_with_a_service_and_runs_once_per_period()
    {
        using var db = TestDatabase.Create();
        var staff = TestUsers.AddAccount("export-phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = staff;
        var service = ScheduledSends.HasService;
        try
        {
            var store = NewStore();
            var userId = staff.UserId!.Value;
            var state = new ExportScheduleState();
            state.Schedules.Add(new ExportSchedule { Source = ExportSource.OpenFollowUps, Frequency = ExportFrequency.Daily, TimeOfDay = "08:00", Recipients = ["boss@practice.test"] });
            store.Save(userId, state);
            var now = new DateTime(2026, 12, 9, 9, 0, 0);

            ScheduledSends.HasService = () => false;
            Assert.Equal(0, ExportSchedules.RunDue(userId, now, store));
            Assert.Empty(ScheduledSends.Queue(userId));
            Assert.NotNull(store.Load(userId).Schedules.Single().LastProblem);   // it says why, and is tried again

            ScheduledSends.HasService = () => true;
            Assert.Equal(1, ExportSchedules.RunDue(userId, now, store));
            var mail = ScheduledSends.Queue(userId).Single();
            Assert.Equal("Email", mail.Kind);
            Assert.Equal("boss@practice.test", mail.Recipients);
            Assert.Contains("Open follow-ups", mail.Body);
            Assert.Equal(0, ExportSchedules.RunDue(userId, now.AddHours(2), store));   // once for the day
            Assert.Single(ScheduledSends.Queue(userId));
            Assert.Equal(1, ExportSchedules.RunDue(userId, now.AddDays(1), store));   // the next day
        }
        finally
        {
            ScheduledSends.HasService = service;
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Addresses_outside_the_practice_are_named_in_a_warning_and_the_form_wants_a_tick()
    {
        var practice = new[] { "dana@practice.test", "rae@site-a.test" };
        Assert.Null(ExportSchedules.OutsideWarning(["dana@practice.test", "RAE@site-a.test"], practice));
        var warning = ExportSchedules.OutsideWarning(["dana@practice.test", "someone@elsewhere.test"], practice);
        Assert.Contains("someone@elsewhere.test", warning);
        Assert.DoesNotContain("dana@practice.test", warning);
        Assert.Equal(["a@x.test", "b@x.test"], ExportSchedules.ParseAddresses("a@x.test; b@x.test,A@X.TEST\n"));

        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("export-phys2", AccessLevels.Physicist);
        try
        {
            var vm = new Olympus_2.ViewModels.ExportScheduleSettingsViewModel(NewStore(), () => new DateTime(2026, 12, 9, 9, 0, 0), () => true, () => GlobalConfig.currentUser.UserId, () => practice)
            {
                RecipientsText = "someone@elsewhere.test"
            };
            vm.AddCommand.Execute(null);
            Assert.Empty(vm.Rows);
            Assert.Contains("Tick the box", vm.Message);
            vm.ConfirmOutside = true;
            vm.AddCommand.Execute(null);
            Assert.Single(vm.Rows);
            Assert.Contains("when Olympus is open", vm.Message);
            vm.RecipientsText = "not-an-address";
            vm.AddCommand.Execute(null);
            Assert.Contains("not an email address", vm.Message);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_long_export_is_cut_with_a_note_and_csv_cells_keep_their_commas()
    {
        var rows = Enumerable.Range(0, 2000).Select(i => (IReadOnlyList<string>)[$"Site {i}", "A long unit name that fills the line a little more each time", "x"]).ToList();
        var body = ExportSchedules.Body(new ListSnapshot("Big", ["Site", "Unit", "Test"], rows), new DateTime(2026, 12, 9));
        Assert.True(body.Length < ExportSchedules.MaxBody + 100);
        Assert.Contains("cut here", body);
        Assert.Equal(["a", "b, c", "d\"e"], ExportSchedules.SplitCsv("a,\"b, c\",\"d\"\"e\""));
    }
}
