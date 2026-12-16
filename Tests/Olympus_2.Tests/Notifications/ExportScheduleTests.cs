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
    public void The_dialog_saves_only_on_Save_and_wants_a_tick_for_addresses_outside_the_practice()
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
            var store = NewStore();
            var userId = GlobalConfig.currentUser.UserId!.Value;
            var vm = new Olympus_2.ViewModels.ScheduleExportViewModel(new ShadUI.DialogManager(), new ExportSchedule { Source = ExportSource.Units, ListName = "Units" }, true,
                store: store, userId: () => userId, practiceAddresses: () => practice, sites: []);
            Assert.Empty(store.Load(userId).Schedules);   // opening the dialog makes no schedule
            vm.RecipientsText = "someone@elsewhere.test";
            vm.SaveCommand.Execute(null);
            Assert.Contains("Tick the box", vm.ValidationMessage);
            Assert.Empty(store.Load(userId).Schedules);
            vm.RecipientsText = "not-an-address";
            vm.SaveCommand.Execute(null);
            Assert.Contains("not an email address", vm.ValidationMessage);
            vm.RecipientsText = "someone@elsewhere.test";
            vm.ConfirmOutside = true;
            vm.Format = vm.Formats[1];
            vm.Frequency = vm.Frequencies[1];
            vm.Weekday = vm.Weekdays.Single(d => d.Value == DayOfWeek.Friday);
            vm.SaveCommand.Execute(null);
            var saved = Assert.Single(store.Load(userId).Schedules);
            Assert.Equal(ExportFormat.Csv, saved.Format);
            Assert.Equal(ExportFrequency.Weekly, saved.Frequency);
            Assert.Equal(DayOfWeek.Friday, saved.Weekday);
            Assert.Equal("Every Friday at 08:00", ExportSchedules.When(saved) + " at " + saved.TimeOfDay);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Weekly_and_monthly_schedules_follow_the_chosen_weekday_and_date()
    {
        var friday = new ExportSchedule { Frequency = ExportFrequency.Weekly, Weekday = DayOfWeek.Friday, TimeOfDay = "09:00" };
        Assert.False(ExportSchedules.IsDue(friday, new DateTime(2026, 12, 10, 12, 0, 0)));   // Thursday
        Assert.True(ExportSchedules.IsDue(friday, new DateTime(2026, 12, 11, 9, 0, 0)));   // Friday 11 Dec
        var firstThursday = new ExportSchedule { Frequency = ExportFrequency.MonthlyFirstMonday, Weekday = DayOfWeek.Thursday, TimeOfDay = "08:00" };
        Assert.Equal(new DateTime(2026, 12, 3, 8, 0, 0), ExportSchedules.DueMoment(firstThursday, new DateTime(2026, 12, 20)));
        var onDate = new ExportSchedule { Frequency = ExportFrequency.MonthlyOnDate, MonthDay = 15, TimeOfDay = "08:00" };
        Assert.False(ExportSchedules.IsDue(onDate, new DateTime(2026, 12, 14, 23, 0, 0)));
        Assert.True(ExportSchedules.IsDue(onDate, new DateTime(2026, 12, 15, 8, 0, 0)));
        Assert.Equal("On day 15 of each month", ExportSchedules.When(onDate));
    }

    [Fact]
    public void A_csv_keeps_the_commas_and_quotes_of_its_cells()
    {
        var csv = System.Text.Encoding.UTF8.GetString(ExportSchedules.Csv(new ListSnapshot("T", ["Site", "Unit"], [["North, Clinic", "He said \"hi\""]])));
        Assert.Equal("Site,Unit\r\n\"North, Clinic\",\"He said \"\"hi\"\"\"\r\n", csv);
        Assert.Equal(["a", "b, c", "d\"e"], ExportSchedules.SplitCsv("a,\"b, c\",\"d\"\"e\""));
    }

    private static ListSnapshot Shown(string title, params string[] filters) =>
        new(title, ["Site", "Unit"], []) { Filters = filters, NamesFilters = true, Sort = [new ListSortLevel("Unit", true)] };

    [Fact]
    public void Schedule_this_list_keeps_the_words_refuses_patient_data_and_unknown_lists_and_saves_nothing_itself()
    {
        var user = new User { UserId = 7, AccessLevel = AccessLevels.Physicist, EMail = "me@practice.test" };

        Assert.Equal(ExportSchedules.PatientDataRefusal, ExportSchedules.DraftFromList(Shown("Dose studies"), user, out _));
        Assert.Contains("cannot be scheduled yet", ExportSchedules.DraftFromList(Shown("Reference models"), user, out _));
        Assert.Contains("staff account", ExportSchedules.DraftFromList(Shown("Units"), new User { UserId = 9, AccessLevel = AccessLevels.Client }, out _));
        Assert.Contains("Sites", ExportSchedules.SourceLabel(ExportSchedules.SourceForTitle("Sites")!.Value));
        Assert.Equal(ExportSource.EquipmentRegister, ExportSchedules.SourceForTitle("Equipment Register"));
        Assert.Equal(ExportSource.CalibrationDue, ExportSchedules.SourceForTitle("Test equipment with calibration due"));
        Assert.Equal(ExportSource.QcStatus, ExportSchedules.SourceForTitle("QC status"));

        Assert.Null(ExportSchedules.DraftFromList(Shown("Units", "Search: MRI", "Modality: CT, MR"), user, out var draft));
        Assert.Equal(ExportSource.Units, draft!.Source);
        Assert.Equal("MRI", draft.Search);
        Assert.Equal(["Modality: CT, MR"], draft.ColumnFilters);
        Assert.Equal(["Unit|desc"], draft.Sort);
        Assert.Equal(["me@practice.test"], draft.Recipients);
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

    [Fact]
    public void A_cell_that_starts_with_equals_is_escaped()
    {
        var list = new ListSnapshot("Units", ["Name", "Note"], [["=HYPERLINK(\"http://evil\")", "-5"], ["a,b", "+1+1"]]);
        var csv = System.Text.Encoding.UTF8.GetString(ExportSchedules.Csv(list));
        Assert.Contains("'=HYPERLINK", csv);   // text a spreadsheet could run as a formula stays text
        Assert.Contains(",-5", csv);   // a negative number stays a number
        Assert.Contains("'+1+1", csv);
        Assert.Contains("\"a,b\"", csv);
        // A cell the Billing or Mileage file already guarded is not guarded twice.
        var twice = System.Text.Encoding.UTF8.GetString(ExportSchedules.Csv(new ListSnapshot("Billing", ["Note"], [["'=1+1"]])));
        Assert.DoesNotContain("''", twice);
    }

    [Fact]
    public void One_failed_export_does_not_repeat_the_others()
    {
        using var db = TestDatabase.Create();
        var staff = TestUsers.AddAccount("export-phys-2", AccessLevels.Physicist);
        GlobalConfig.currentUser = staff;
        var service = ScheduledSends.HasService;
        try
        {
            var store = NewStore();
            var userId = staff.UserId!.Value;
            var state = new ExportScheduleState();
            state.Schedules.Add(new ExportSchedule { Source = ExportSource.OpenFollowUps, Frequency = ExportFrequency.Daily, TimeOfDay = "08:00", Recipients = ["boss@practice.test"] });
            state.Schedules.Add(new ExportSchedule { Source = ExportSource.OpenFollowUps, Frequency = ExportFrequency.Daily, TimeOfDay = "08:00", Recipients = ["second@practice.test"] });
            store.Save(userId, state);
            var calls = 0;
            ScheduledSends.HasService = () => ++calls == 1 ? true : throw new InvalidOperationException("The disk went away.");
            var now = new DateTime(2026, 12, 9, 9, 0, 0);

            Assert.Equal(1, ExportSchedules.RunDue(userId, now, store));   // the second one failed; the first was queued
            var saved = store.Load(userId).Schedules;
            Assert.Equal(ExportSchedules.PeriodKey(saved[0], now), saved[0].LastPeriod);   // saved at once, so it is not queued again
            Assert.NotNull(saved[1].LastProblem);
            ScheduledSends.HasService = () => true;
            Assert.Equal(1, ExportSchedules.RunDue(userId, now.AddHours(1), store));   // only the failed one runs again
            Assert.Equal(2, ScheduledSends.Queue(userId).Count);
        }
        finally
        {
            ScheduledSends.HasService = service;
            GlobalConfig.currentUser = null;
        }
    }
}
