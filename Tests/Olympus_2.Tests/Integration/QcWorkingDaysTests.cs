using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-16 (M05-2, decision N5): the due and missed rules of QC checks, on fixed days (no real clock). The characterisation
/// tests pin the rules that N5 leaves as they were; the working-day tests pin N5: a day that is not one of a daily check's
/// working days is never due and never missed, and "yesterday" in the missed rule is the previous working day.
/// Week of Monday 2026-11-09: Wednesday 11, Friday 13, Saturday 14, Sunday 15, Monday 16.
/// </summary>
public class QcWorkingDaysTests
{
    private static readonly DateTime Wednesday = new(2026, 11, 11);
    private static readonly DateTime Friday = new(2026, 11, 13);
    private static readonly DateTime Saturday = new(2026, 11, 14);
    private static readonly DateTime Sunday = new(2026, 11, 15);
    private static readonly DateTime Monday = new(2026, 11, 16);

    private static (int UnitId, int CheckId) AddCheck(TestDatabase db, string frequency, DateTime created)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var id = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Frequency = frequency, Name = "Water phantom", CreatedDate = created });
        return (unit.id!.Value, id);
    }

    private static QcDueItem Due(int unitId, DateTime day) => Assert.Single(QualityControl.DueFor(unitId, day));

    // ------------------------------------------------------------------ characterisation (today's rules, unchanged by N5)

    [Fact]
    public void A_daily_check_created_today_is_due_not_missed()
    {
        using var db = TestDatabase.Create();
        var (unitId, _) = AddCheck(db, QcCheck.Daily, Wednesday);

        Assert.Equal(QcDueState.Due, Due(unitId, Wednesday).State);
        Assert.Equal((1, 0, 0), QualityControl.Summary(Wednesday));
    }

    [Fact]
    public void A_daily_check_done_yesterday_is_due_today_and_done_once_recorded()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        QualityControl.Record(checkId, Wednesday.AddDays(-1), null, "Tech");

        Assert.Equal(QcDueState.Due, Due(unitId, Wednesday).State);
        QualityControl.Record(checkId, Wednesday, null, "Tech");
        Assert.Equal(QcDueState.Done, Due(unitId, Wednesday).State);
        Assert.Equal((0, 0, 0), QualityControl.Summary(Wednesday));
    }

    [Fact]
    public void A_weekly_check_at_the_Monday_boundary_counts_Sunday_for_last_week_and_Monday_for_this_week()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Weekly, Monday.AddDays(-21));
        QualityControl.Record(checkId, Wednesday.AddDays(-7), null, "Tech");   // the week before
        QualityControl.Record(checkId, Sunday, null, "Tech");

        Assert.Equal(QcDueState.Done, Due(unitId, Sunday).State);
        Assert.Equal(QcDueState.Due, Due(unitId, Monday).State);          // Sunday's record covers last week, not this one
        QualityControl.Record(checkId, Monday, null, "Tech");
        Assert.Equal(QcDueState.Done, Due(unitId, Monday).State);
        Assert.Equal((0, 0, 0), QualityControl.Summary(Monday));
    }

    [Fact]
    public void A_weekly_check_is_missed_on_Monday_when_last_week_had_no_record()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Weekly, Monday.AddDays(-21));
        QualityControl.Record(checkId, Monday.AddDays(-8), null, "Tech");   // the Sunday before last week

        Assert.Equal(QcDueState.Missed, Due(unitId, Monday).State);
        Assert.Equal((0, 1, 0), QualityControl.Summary(Monday));
    }

    [Fact]
    public void A_check_last_done_over_four_weeks_ago_is_missed_daily_and_weekly()
    {
        using var db = TestDatabase.Create();
        var (unitId, daily) = AddCheck(db, QcCheck.Daily, Wednesday.AddDays(-60));
        var weekly = QualityControl.AddCheck(new QcCheck { UnitId = unitId, Frequency = QcCheck.Weekly, Name = "Phantom", CreatedDate = Wednesday.AddDays(-60) });
        var longAgo = Wednesday.AddDays(-30);
        QualityControl.Record(daily, longAgo, null, "Tech");
        QualityControl.Record(weekly, longAgo, null, "Tech");

        var items = QualityControl.DueFor(unitId, Wednesday).ToDictionary(i => i.Check.Frequency);
        Assert.Equal(QcDueState.Missed, items[QcCheck.Daily].State);
        Assert.Equal(longAgo, items[QcCheck.Daily].LastPerformed);
        Assert.Equal(QcDueState.Missed, items[QcCheck.Weekly].State);
        Assert.Equal((0, 2, 0), QualityControl.Summary(Wednesday));
    }

    // ------------------------------------------------------------------ N5: working days (red before WP-16)

    [Fact]
    public void Friday_done_Monday_morning_shows_nothing_missed()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday, null, "Tech");

        Assert.Equal(QcDueState.Due, Due(unitId, Monday).State);
        Assert.Equal((1, 0, 0), QualityControl.Summary(Monday));
    }

    [Fact]
    public void Friday_skipped_is_missed_on_Monday()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday.AddDays(-1), null, "Tech");

        Assert.Equal(QcDueState.Missed, Due(unitId, Monday).State);
        Assert.Equal((0, 1, 0), QualityControl.Summary(Monday));
    }

    [Fact]
    public void A_weekday_check_is_not_due_on_Saturday_or_Sunday()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday, null, "Tech");

        Assert.NotEqual(QcDueState.Due, Due(unitId, Saturday).State);
        Assert.NotEqual(QcDueState.Missed, Due(unitId, Sunday).State);
        Assert.Equal((0, 0, 0), QualityControl.Summary(Saturday));
        Assert.Equal((0, 0, 0), QualityControl.Summary(Sunday));
    }

    [Fact]
    public void The_day_grid_marks_the_skipped_Friday_missed_on_Monday_and_leaves_the_weekend_unmarked()
    {
        var check = new QcCheck { Id = 1, UnitId = 7, Frequency = QcCheck.Daily, Name = "Output", CreatedDate = Monday.AddDays(-30) };

        var cells = QcDayGrid.Cells(check, QcDueState.Missed, Array.Empty<QcRecord>(), Monday, QcDayGrid.TwoWeeks);

        QcMark On(DateTime day) => cells.Single(c => c.Day == day).Mark;
        Assert.Equal(QcMark.Missed, On(Friday));
        Assert.NotEqual(QcMark.Missed, On(Sunday));
        Assert.NotEqual(QcMark.NoRecord, On(Saturday));
        Assert.Equal(QcMark.NoRecord, On(Friday.AddDays(-1)));
        Assert.Single(cells, c => c.Mark == QcMark.Missed);
    }

    // ------------------------------------------------------------------ N5: the working-day mask (needs WP-16's API)

    private static (int UnitId, int CheckId) AddDaily(TestDatabase db, int workingDays, DateTime created)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var id = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Frequency = QcCheck.Daily, Name = "Water phantom", CreatedDate = created, WorkingDays = workingDays
        });
        return (unit.id!.Value, id);
    }

    [Fact]
    public void A_check_with_Saturday_ticked_is_due_on_Saturday_and_missed_on_Sunday()
    {
        using var db = TestDatabase.Create();
        var mondayToSaturday = QcWorkingDays.MondayToFriday | QcWorkingDays.Bit(DayOfWeek.Saturday);
        var (unitId, checkId) = AddDaily(db, mondayToSaturday, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday, null, "Tech");

        Assert.Equal(QcDueState.Due, Due(unitId, Saturday).State);
        Assert.Equal(QcDueState.Missed, Due(unitId, Sunday).State);
        Assert.Equal((0, 1, 0), QualityControl.Summary(Sunday));
        QualityControl.Record(checkId, Saturday, null, "Tech");
        Assert.Equal(QcDueState.NotDue, Due(unitId, Sunday).State);
        Assert.Equal(QcDueState.Due, Due(unitId, Monday).State);   // Saturday, its last working day, was done
    }

    [Fact]
    public void A_weekday_check_on_a_weekend_is_not_due_and_says_so()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday, null, "Tech");

        var item = Due(unitId, Sunday);
        Assert.Equal(QcDueState.NotDue, item.State);
        Assert.Equal("Not due today", QcDayGrid.StateText(item.Check, item.State, outOfLimit: false));
        QualityControl.Record(checkId, Sunday, null, "Tech");     // a record on a day off still counts as done
        Assert.Equal(QcDueState.Done, Due(unitId, Sunday).State);
        Assert.Equal("Missed last working day", QcDayGrid.StateText(item.Check, QcDueState.Missed, outOfLimit: false));
    }

    [Fact]
    public void A_check_that_runs_every_day_keeps_yesterdays_rule()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddDaily(db, QcWorkingDays.EveryDay, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday, null, "Tech");

        Assert.Equal(QcDueState.Due, Due(unitId, Saturday).State);
        Assert.Equal(QcDueState.Missed, Due(unitId, Monday).State);   // Sunday had no record
    }

    [Fact]
    public void A_new_daily_check_works_Monday_to_Friday_and_a_weekly_check_stores_every_day()
    {
        using var db = TestDatabase.Create();
        var (unitId, _) = AddCheck(db, QcCheck.Daily, Monday);
        QualityControl.AddCheck(new QcCheck { UnitId = unitId, Frequency = QcCheck.Weekly, Name = "Phantom", WorkingDays = 1 });

        var checks = QualityControl.ChecksFor(unitId).ToDictionary(c => c.Frequency);
        Assert.Equal(QcWorkingDays.MondayToFriday, checks[QcCheck.Daily].WorkingDays);
        Assert.Equal(QcWorkingDays.EveryDay, checks[QcCheck.Weekly].WorkingDays);
        Assert.All(QualityControl.StandardChecks(Modalities.CT), c => Assert.Equal(QcWorkingDays.MondayToFriday, c.StoredWorkingDays));
    }

    [Fact]
    public void A_daily_check_with_no_working_day_cannot_be_saved()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var check = new QcCheck { UnitId = unit.id!.Value, Frequency = QcCheck.Daily, Name = "Output", WorkingDays = 0 };

        Assert.Equal(QualityControl.NoWorkingDays, QualityControl.Problem(check));
        Assert.Throws<ArgumentException>(() => QualityControl.AddCheck(check));
        Assert.Empty(QualityControl.ChecksFor(unit.id!.Value));
        Assert.Null(QualityControl.Problem(new QcCheck { Frequency = QcCheck.Weekly, Name = "Output", WorkingDays = 0 }));
    }

    [Fact]
    public void Changing_the_working_days_is_saved_and_audited()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        var check = Due(unitId, Monday).Check;
        check.WorkingDays = QcWorkingDays.MondayToFriday | QcWorkingDays.Bit(DayOfWeek.Saturday);

        QualityControl.UpdateCheck(check);

        Assert.Equal(63, Assert.Single(QualityControl.ChecksFor(unitId)).WorkingDays);
        var change = Assert.Single(AuditTrail.For("QcCheck", checkId.ToString(CultureInfo.InvariantCulture)), e => e.Field == "WorkingDays");
        Assert.Equal("Monday to Friday", change.OldValue);
        Assert.Equal("Mon, Tue, Wed, Thu, Fri, Sat", change.NewValue);
    }

    [Fact]
    public void The_upgrade_gives_old_daily_checks_Monday_to_Friday_and_other_checks_every_day_once()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using (var c = db.Open())
        {
            Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE QcChecks DROP COLUMN WorkingDays");
            Db.Execute(c, $"""
                           INSERT INTO QcChecks (UnitID, Frequency, Name, CreatedDate) VALUES
                               ({unit.id}, 'Daily', 'Water phantom', '2026-01-01'), ({unit.id}, 'Weekly', 'ACR phantom', '2026-01-01')
                           """);
            Assert.False(Db.HasColumn(c, "QcChecks", "WorkingDays"));
        }

        DatabaseSchema.EnsureCreated();

        var checks = QualityControl.ChecksFor(unit.id!.Value).ToDictionary(c => c.Frequency);
        Assert.Equal(QcWorkingDays.MondayToFriday, checks[QcCheck.Daily].WorkingDays);
        Assert.Equal(QcWorkingDays.EveryDay, checks[QcCheck.Weekly].WorkingDays);
        Assert.Equal("Water phantom", checks[QcCheck.Daily].Name);

        checks[QcCheck.Daily].WorkingDays = QcWorkingDays.EveryDay;
        QualityControl.UpdateCheck(checks[QcCheck.Daily]);
        DatabaseSchema.EnsureCreated();   // a second run changes nothing
        Assert.Equal(QcWorkingDays.EveryDay, QualityControl.ChecksFor(unit.id!.Value).Single(c => c.Frequency == QcCheck.Daily).WorkingDays);
    }

    [Fact]
    public void The_day_grid_shades_and_empties_days_off_and_marks_a_missed_Saturday_on_Sunday()
    {
        var check = new QcCheck
        {
            Id = 1, UnitId = 7, Frequency = QcCheck.Daily, Name = "Output", CreatedDate = Monday.AddDays(-30),
            WorkingDays = QcWorkingDays.MondayToFriday | QcWorkingDays.Bit(DayOfWeek.Saturday)
        };
        var records = new[] { new QcRecord(1, 1, 7, Sunday.AddDays(-7), "Tech", null, QualityControl.Recorded, null) };   // a Sunday record

        var cells = QcDayGrid.Cells(check, QcDueState.Missed, records, Sunday, QcDayGrid.TwoWeeks);

        QcDayCell On(DateTime day) => cells.Single(c => c.Day == day);
        Assert.Equal(QcMark.Missed, On(Saturday).Mark);
        Assert.Equal(QcMark.NotWorkingDay, On(Sunday).Mark);
        Assert.Equal($"{Sunday.ToIsoDay()} · Not a working day", On(Sunday).ToolTip);
        Assert.Equal(QcMark.Recorded, On(Sunday.AddDays(-7)).Mark);          // a record on a day off is shown
        Assert.True(On(Sunday.AddDays(-7)).IsOffDay);
        Assert.False(On(Saturday).IsOffDay);
        Assert.Equal(new[] { 6, 13 }, cells.Where(c => c.IsOffDay).Select(c => c.Column));
        Assert.Single(cells, c => c.Mark == QcMark.Missed);
    }

    [Fact]
    public void A_Wednesday_only_check_looks_back_a_whole_week_for_its_missed_rule()
    {
        using var db = TestDatabase.Create();
        var (unitId, checkId) = AddDaily(db, QcWorkingDays.Bit(DayOfWeek.Wednesday), Monday.AddDays(-30));

        Assert.Equal(QcDueState.Missed, Due(unitId, Wednesday).State);         // last Wednesday (2026-11-04) had no record
        QualityControl.Record(checkId, Wednesday.AddDays(-7), null, "Tech");
        Assert.Equal(QcDueState.Due, Due(unitId, Wednesday).State);
        Assert.Equal(QcDueState.NotDue, Due(unitId, Wednesday.AddDays(-1)).State);
        Assert.Equal(QcDueState.Missed, Due(unitId, Friday).State);            // this Wednesday had no record
    }

    [Fact]
    public void A_check_created_on_Saturday_is_due_not_missed_on_Monday()
    {
        using var db = TestDatabase.Create();
        var (unitId, _) = AddCheck(db, QcCheck.Daily, Saturday);

        Assert.Equal(QcDueState.NotDue, Due(unitId, Sunday).State);
        Assert.Equal(QcDueState.Due, Due(unitId, Monday).State);               // Friday is before the check existed
        Assert.Equal((1, 0, 0), QualityControl.Summary(Monday));
    }

    [Fact]
    public void The_summary_counts_a_missed_Friday_on_Sunday()
    {
        using var db = TestDatabase.Create();
        var (_, checkId) = AddCheck(db, QcCheck.Daily, Monday.AddDays(-14));
        QualityControl.Record(checkId, Friday.AddDays(-1), null, "Tech");

        Assert.Equal((0, 1, 0), QualityControl.Summary(Sunday));
        Assert.Equal((0, 1, 0), QualityControl.Summary(Saturday));
    }

    [Fact]
    public void A_daily_check_stored_without_a_working_day_reads_as_Monday_to_Friday()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using (var c = db.Open())
            Db.Execute(c, $"""
                           INSERT INTO QcChecks (UnitID, Frequency, Name, CreatedDate, WorkingDays) VALUES
                               ({unit.id}, 'Daily', 'Synced zero', '2026-01-01', 0), ({unit.id}, 'Daily', 'Only high bits', '2026-01-01', 128),
                               ({unit.id}, 'Weekly', 'Weekly zero', '2026-01-01', 0), ({unit.id}, 'Daily', 'Saturday', '2026-01-01', 32)
                           """);

        var masks = QualityControl.ChecksFor(unit.id!.Value).ToDictionary(c => c.Name, c => c.WorkingDays);

        Assert.Equal(QcWorkingDays.MondayToFriday, masks["Synced zero"]);
        Assert.Equal(QcWorkingDays.MondayToFriday, masks["Only high bits"]);
        Assert.Equal(QcWorkingDays.EveryDay, masks["Weekly zero"]);
        Assert.Equal(32, masks["Saturday"]);
    }
}
