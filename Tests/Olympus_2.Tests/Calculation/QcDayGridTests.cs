using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// The QC page's day grid builder (pure): the days shown (whole Monday-to-Sunday weeks, as QualityControl.StartOfWeek),
/// one cell per day for a daily check and one per week for a weekly check, and the mark in each cell. Today is Friday
/// 2026-11-13, so the two weeks run from Monday 2026-11-02 to Sunday 2026-11-15.
/// </summary>
public class QcDayGridTests
{
    private static readonly DateTime Today = new(2026, 11, 13);

    private static QcCheck Daily(int id = 1) => new() { Id = id, UnitId = 7, Frequency = QcCheck.Daily, Name = "Output", LowLimit = 1, HighLimit = 2, Units = "cGy" };

    private static QcCheck Weekly(int id = 2) => new() { Id = id, UnitId = 7, Frequency = QcCheck.Weekly, Name = "Phantom", LowLimit = 2 };

    private static QcRecord Rec(int id, int checkId, DateTime day, double? value, string status) =>
        new(id, checkId, 7, day, "Tech", value, status, null);

    private static QcDayCell On(IReadOnlyList<QcDayCell> cells, DateTime day) => cells.Single(c => c.Span == 1 && c.Day == day);

    [Fact]
    public void Two_weeks_start_on_last_weeks_Monday_and_four_weeks_three_Mondays_back()
    {
        var two = QcDayGrid.Days(Today, QcDayGrid.TwoWeeks);
        Assert.Equal(14, two.Count);
        Assert.Equal(new DateTime(2026, 11, 2), two[0]);
        Assert.Equal(new DateTime(2026, 11, 15), two[^1]);
        Assert.All(two.Where((_, i) => i % 7 == 0), d => Assert.Equal(DayOfWeek.Monday, d.DayOfWeek));

        var four = QcDayGrid.Days(Today, QcDayGrid.FourWeeks);
        Assert.Equal(28, four.Count);
        Assert.Equal(new DateTime(2026, 10, 19), four[0]);
        Assert.Equal(new DateTime(2026, 11, 15), four[^1]);
    }

    [Fact]
    public void Week_boundaries_follow_StartOfWeek_on_Sunday_and_Monday()
    {
        var sunday = new DateTime(2026, 11, 15);
        var monday = new DateTime(2026, 11, 16);
        Assert.Equal(QualityControl.StartOfWeek(sunday).AddDays(-7), QcDayGrid.FirstDay(sunday, QcDayGrid.TwoWeeks));
        Assert.Equal(new DateTime(2026, 11, 2), QcDayGrid.FirstDay(sunday, QcDayGrid.TwoWeeks));
        Assert.Equal(new DateTime(2026, 11, 9), QcDayGrid.FirstDay(monday, QcDayGrid.TwoWeeks));
    }

    [Fact]
    public void Week_titles_name_this_week_last_week_and_older_weeks()
    {
        Assert.Equal("This week · from 2026-11-09", QcDayGrid.WeekTitle(new DateTime(2026, 11, 9), Today));
        Assert.Equal("Last week · from 2026-11-02", QcDayGrid.WeekTitle(new DateTime(2026, 11, 2), Today));
        Assert.Equal("3 weeks ago · from 2026-10-19", QcDayGrid.WeekTitle(new DateTime(2026, 10, 19), Today));
    }

    [Fact]
    public void A_daily_check_has_a_cell_per_day_with_its_records_marks_today_due_and_the_future_empty()
    {
        TestEnvironment.UseInvariantNumbers();
        var records = new[]
        {
            Rec(1, 1, new DateTime(2026, 11, 12), 1.5, QualityControl.Pass),
            Rec(2, 1, new DateTime(2026, 11, 11), 3, QualityControl.Fail),
            Rec(3, 1, new DateTime(2026, 11, 10), null, QualityControl.Recorded),
            Rec(4, 99, new DateTime(2026, 11, 9), 1.5, QualityControl.Pass)   // another check's record
        };

        var cells = QcDayGrid.Cells(Daily(), QcDueState.Due, records, Today, QcDayGrid.TwoWeeks);

        Assert.Equal(14, cells.Count);
        Assert.All(cells, c => Assert.Equal(1, c.Span));
        Assert.Equal(Enumerable.Range(0, 14), cells.Select(c => c.Column));
        var pass = On(cells, new DateTime(2026, 11, 12));
        Assert.Equal(QcMark.Pass, pass.Mark);
        Assert.Equal(10, pass.Column);
        Assert.Equal("2026-11-12 · 1.5 cGy · Pass", pass.ToolTip);
        Assert.Same(records[0], pass.Record);
        Assert.Equal(QcMark.Fail, On(cells, new DateTime(2026, 11, 11)).Mark);
        Assert.Equal(QcMark.Recorded, On(cells, new DateTime(2026, 11, 10)).Mark);
        Assert.Equal("2026-11-10 · — · Recorded", On(cells, new DateTime(2026, 11, 10)).ToolTip);
        Assert.Equal(QcMark.NoRecord, On(cells, new DateTime(2026, 11, 9)).Mark);   // the other check's record is not shown
        Assert.Equal(QcMark.NoRecord, On(cells, new DateTime(2026, 11, 2)).Mark);
        Assert.Equal(QcMark.Due, On(cells, Today).Mark);
        Assert.Equal("2026-11-13 · Due today", On(cells, Today).ToolTip);
        Assert.Equal(QcMark.Future, On(cells, new DateTime(2026, 11, 14)).Mark);
        Assert.Equal(QcMark.Future, On(cells, new DateTime(2026, 11, 15)).Mark);
    }

    [Fact]
    public void Only_yesterday_is_called_missed_older_gaps_are_no_record()
    {
        var cells = QcDayGrid.Cells(Daily(), QcDueState.Missed, Array.Empty<QcRecord>(), Today, QcDayGrid.TwoWeeks);

        Assert.Equal(QcMark.Missed, On(cells, new DateTime(2026, 11, 12)).Mark);
        Assert.Equal(QcMark.NoRecord, On(cells, new DateTime(2026, 11, 11)).Mark);
        Assert.Equal(QcMark.Due, On(cells, Today).Mark);
        Assert.Single(cells, c => c.Mark == QcMark.Missed);
    }

    [Fact]
    public void The_latest_record_of_a_day_is_the_one_shown()
    {
        var day = new DateTime(2026, 11, 12);
        var records = new[] { Rec(5, 1, day, 3, QualityControl.Fail), Rec(6, 1, day, 1.5, QualityControl.Pass) };

        var cell = On(QcDayGrid.Cells(Daily(), QcDueState.Done, records, Today, QcDayGrid.TwoWeeks), day);

        Assert.Equal(QcMark.Pass, cell.Mark);
        Assert.Equal(6, cell.Record!.Id);
    }

    [Fact]
    public void A_weekly_check_has_one_cell_per_week_with_its_date_and_value()
    {
        TestEnvironment.UseInvariantNumbers();
        var records = new[] { Rec(1, 2, new DateTime(2026, 11, 4), 3, QualityControl.Pass) };

        var cells = QcDayGrid.Cells(Weekly(), QcDueState.Due, records, Today, QcDayGrid.TwoWeeks);

        Assert.Equal(2, cells.Count);
        Assert.All(cells, c => Assert.Equal(7, c.Span));
        Assert.Equal(new[] { 0, 7 }, cells.Select(c => c.Column));
        Assert.Equal(QcMark.Pass, cells[0].Mark);
        Assert.Equal(new DateTime(2026, 11, 4), cells[0].Day);
        Assert.Equal("2026-11-04 · 3", cells[0].Caption);
        Assert.Equal(QcMark.Due, cells[1].Mark);
        Assert.Equal("Due this week", cells[1].Caption);
    }

    [Fact]
    public void A_weekly_check_missed_last_week_marks_only_last_week_missed_over_four_weeks()
    {
        var cells = QcDayGrid.Cells(Weekly(), QcDueState.Missed, Array.Empty<QcRecord>(), Today, QcDayGrid.FourWeeks);

        Assert.Equal(4, cells.Count);
        Assert.Equal(new[] { QcMark.NoRecord, QcMark.NoRecord, QcMark.Missed, QcMark.Due }, cells.Select(c => c.Mark));
        Assert.Equal(new[] { 0, 7, 14, 21 }, cells.Select(c => c.Column));
        Assert.Equal("Week from 2026-11-02 · Missed", cells[2].ToolTip);
    }

    [Fact]
    public void Fourteen_and_twenty_eight_day_rows_hold_the_same_records_on_the_same_days()
    {
        var records = new[] { Rec(1, 1, new DateTime(2026, 11, 3), 1.5, QualityControl.Pass), Rec(2, 1, new DateTime(2026, 10, 20), 1.2, QualityControl.Pass) };

        var two = QcDayGrid.Cells(Daily(), QcDueState.Due, records, Today, QcDayGrid.TwoWeeks);
        var four = QcDayGrid.Cells(Daily(), QcDueState.Due, records, Today, QcDayGrid.FourWeeks);

        Assert.Equal(28, four.Count);
        Assert.Single(two, c => c.HasRecord);                       // 2026-10-20 is before the two weeks
        Assert.Equal(2, four.Count(c => c.HasRecord));
        Assert.Equal(1, On(two, new DateTime(2026, 11, 3)).Column);
        Assert.Equal(15, On(four, new DateTime(2026, 11, 3)).Column);
    }

    [Fact]
    public void Out_of_limit_is_the_latest_value_of_the_current_period_and_changes_the_status_line()
    {
        var failToday = new[] { Rec(1, 1, Today, 3, QualityControl.Fail) };
        var passAfterFail = new[] { Rec(1, 1, Today, 3, QualityControl.Fail), Rec(2, 1, Today, 1.5, QualityControl.Pass) };
        var failYesterday = new[] { Rec(1, 1, Today.AddDays(-1), 3, QualityControl.Fail) };

        Assert.True(QcStanding.LatestInPeriodFailed(Daily(), failToday, Today));
        Assert.False(QcStanding.LatestInPeriodFailed(Daily(), passAfterFail, Today));
        Assert.False(QcStanding.LatestInPeriodFailed(Daily(), failYesterday, Today));
        Assert.True(QcStanding.LatestInPeriodFailed(Weekly(1), failYesterday, Today));   // weekly: Thursday is this week

        Assert.Equal("Out of limit today", QcDayGrid.StateText(Daily(), QcDueState.Done, outOfLimit: true));
        Assert.Equal("Out of limit this week", QcDayGrid.StateText(Weekly(), QcDueState.Done, outOfLimit: true));
        Assert.Equal("Done today", QcDayGrid.StateText(Daily(), QcDueState.Done, outOfLimit: false));
        Assert.Equal("Missed last week", QcDayGrid.StateText(Weekly(), QcDueState.Missed, outOfLimit: true));
        Assert.Equal("Due today", QcDayGrid.StateText(Daily(), QcDueState.Due, outOfLimit: false));
    }
}
