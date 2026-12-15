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

    private static ListSnapshot Shown(string title, params string[] filters) =>
        new(title, ["Site", "Unit"], []) { Filters = filters, Sort = [new ListSortLevel("Unit", true)] };

    [Fact]
    public void Schedule_this_list_keeps_the_words_refuses_patient_data_and_unknown_lists_and_needs_an_address()
    {
        var store = NewStore();
        var user = new User { UserId = 7, AccessLevel = AccessLevels.Physicist, EMail = "me@practice.test" };

        Assert.Equal(ExportSchedules.PatientDataRefusal, ExportSchedules.AddFromList(Shown("Dose studies"), user, store));
        Assert.Contains("cannot be scheduled yet", ExportSchedules.AddFromList(Shown("Reference models"), user, store));
        Assert.Contains("email address", ExportSchedules.AddFromList(Shown("Units"), new User { UserId = 8, AccessLevel = AccessLevels.Physicist }, store));
        Assert.Empty(store.Load(7).Schedules);

        Assert.StartsWith("Scheduled Units", ExportSchedules.AddFromList(Shown("Units", "Search: MRI", "Modality: CT, MR"), user, store));
        var saved = Assert.Single(store.Load(7).Schedules);
        Assert.Equal(ExportSource.Units, saved.Source);
        Assert.Equal("MRI", saved.Search);
        Assert.Equal(["Modality: CT, MR"], saved.ColumnFilters);
        Assert.Equal(["Unit|desc"], saved.Sort);
        Assert.Equal(["me@practice.test"], saved.Recipients);
    }

    [Fact]
    public void Each_run_reads_fresh_rows_and_applies_the_saved_search_filter_and_sort_to_them()
    {
        var fresh = new ListSnapshot("Units", ["Site", "Unit", "Modality"],
        [
            ["North", "Siemens 1", "CT"], ["North", "GE 2", "MR"], ["South", "Philips 3", "CT"], ["South", "Hologic 4", "MG"]
        ]);
        var schedule = new ExportSchedule { Source = ExportSource.Units, Search = "o", ColumnFilters = ["Modality: CT, MG"], Sort = ["Unit|desc"] };
        var refined = ExportSchedules.Refine(fresh, schedule);
        // "o" matches North, South and Hologic; MR is filtered out; sorted by unit, Z to A.
        Assert.Equal(["Siemens 1", "Philips 3", "Hologic 4"], refined.Rows.Select(r => r[1]));
        Assert.Equal(4, fresh.Rows.Count);   // the fresh list itself is not changed
    }

    [Fact]
    public void A_run_is_skipped_with_a_notice_when_the_account_is_not_signed_in_is_not_active_or_lost_the_right()
    {
        using var db = TestDatabase.Create();
        var store = NewStore();
        var staff = TestUsers.AddAccount("sched-phys", AccessLevels.Physicist);
        var notices = new List<string>();
        void Raised(string title, string message) => notices.Add(title + ": " + message);
        Olympus_2.Services.UserNotices.Raised += Raised;
        var previous = ScheduledSends.HasService;
        ScheduledSends.HasService = () => true;
        try
        {
            store.Save(staff.UserId!.Value, new ExportScheduleState { Schedules = [new ExportSchedule { Source = ExportSource.Units, Recipients = ["a@b.test"], Frequency = ExportFrequency.Daily }] });
            var now = new DateTime(2026, 12, 9, 12, 0, 0);

            GlobalConfig.currentUser = null;   // not the account signed in
            Assert.Equal(0, ExportSchedules.RunDue(staff.UserId.Value, now, store));
            Assert.Contains(notices, n => n.Contains("not the one signed in"));
            Assert.Null(store.Load(staff.UserId.Value).Schedules[0].LastPeriod);   // still due: not marked as run

            staff.SuspendedDate = now.AddDays(-1);   // inactive
            GlobalConfig.currentUser = staff;
            Assert.Equal(0, ExportSchedules.RunDue(staff.UserId.Value, now, store));
            Assert.Contains(notices, n => n.Contains("not active"));

            staff.SuspendedDate = null;   // active again: it runs once, not once per missed day
            Assert.Equal(1, ExportSchedules.RunDue(staff.UserId.Value, now.AddDays(4), store));
            Assert.Equal(0, ExportSchedules.RunDue(staff.UserId.Value, now.AddDays(4).AddHours(1), store));
        }
        finally
        {
            Olympus_2.Services.UserNotices.Raised -= Raised;
            ScheduledSends.HasService = previous;
            GlobalConfig.currentUser = null;
        }
    }
}
