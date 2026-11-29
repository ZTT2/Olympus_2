using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// WP-34b (A04-12, Q18): one "out of limit" rule for the QC grid, the Dashboard summary (<see cref="QualityControl.Summary"/>)
/// and the QC page's per-unit count (<see cref="QualityControlViewModel.ReadUnits"/>): a check is out of limit only when it
/// is active, done in its current period, and the latest record of that period failed (the grid's rule). These tests were
/// written first as characterisation tests, green on the old rules; the Dashboard and per-unit expectations then changed
/// with Q18 (old values in the comments). The grid's did not.
/// </summary>
public class QcOutOfLimitRuleTests
{
    private static readonly DateTime Monday9 = new(2026, 11, 9);
    private static readonly DateTime Wednesday = new(2026, 11, 11);

    private static int AddCheck(int unitId, string frequency, DateTime created, string name) =>
        QualityControl.AddCheck(new QcCheck
        {
            UnitId = unitId, Frequency = frequency, Name = name, CreatedDate = created, LowLimit = 1, HighLimit = 2,
            WorkingDays = QcWorkingDays.EveryDay
        });

    [AvaloniaFact]
    public void A_fail_rechecked_and_passed_in_the_same_period_and_a_retired_checks_fail_are_not_out_of_limit()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            var unitId = unit.id!.Value;
            var today = DateTime.Today;
            var retested = AddCheck(unitId, QcCheck.Daily, today, "Retested");
            var failing = AddCheck(unitId, QcCheck.Daily, today, "Failing");
            var retired = AddCheck(unitId, QcCheck.Daily, today, "Retired");
            var weekly = AddCheck(unitId, QcCheck.Weekly, today, "Weekly retested");
            QualityControl.Record(retested, today, 3, "Tech");    // Fail ...
            QualityControl.Record(retested, today, 1.5, "Tech");  // ... then Pass on re-check
            QualityControl.Record(failing, today, 3, "Tech");
            QualityControl.Record(retired, today, 3, "Tech");
            QualityControl.Retire(retired);
            QualityControl.Record(weekly, today, 3, "Tech");
            QualityControl.Record(weekly, today, 1.5, "Tech");
            GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.qc", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);

            // The grid (unchanged by Q18): only the check whose latest value today failed.
            var rows = page.GridUnits.Single(u => u.Unit.Unit.id == unitId).Rows;
            Assert.Equal(new[] { "Weekly retested", "Failing", "Retested" }, rows.Select(r => r.Name));
            Assert.Equal(new[] { false, true, false }, rows.Select(r => r.IsOutOfLimit));
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == unitId);
            Assert.Equal(new[] { false, true, false }, page.Checks.Select(c => c.IsOutOfLimit));

            // The per-unit count (was 4: every Fail record of the unit this week, the retired check's included).
            Assert.Equal(1, page.Units.Single(u => u.Unit.id == unitId).Failed);
            // The Dashboard summary (was 4, the same Fail records site-wide).
            Assert.Equal(1, QualityControl.Summary(today).OutOfLimit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_missed_check_that_failed_today_counts_as_missed_not_out_of_limit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var check = AddCheck(unitId, QcCheck.Daily, Monday9, "Output");
        QualityControl.Record(check, Monday9, 1.5, "Tech");
        QualityControl.Record(check, Wednesday, 3, "Tech");   // Tuesday has no record: missed wins over done

        var data = QualityControlViewModel.ReadUnits(site.SiteID!.Value, Wednesday);

        var row = data.Units.Single(u => u.Unit.id == unitId);
        var item = Assert.Single(row.Items);
        Assert.Equal(QcDueState.Missed, item.State);
        // The grid shows "Missed last working day", not out of limit.
        Assert.False(QcStanding.IsOutOfLimit(item, data.Records, Wednesday));
        Assert.Equal((0, 1, 0), (row.Due, row.Missed, row.Failed));           // Failed was 1
        Assert.Equal((0, 1, 0), QualityControl.Summary(Wednesday));            // out of limit was 1
    }

    [Fact]
    public void A_daily_checks_fail_yesterday_is_not_out_of_limit_today_but_a_weekly_checks_fail_earlier_this_week_is()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var daily = AddCheck(unitId, QcCheck.Daily, Monday9, "Output");
        var weekly = AddCheck(unitId, QcCheck.Weekly, Monday9, "Phantom");
        QualityControl.Record(daily, Monday9, 1.5, "Tech");
        QualityControl.Record(daily, Monday9.AddDays(1), 3, "Tech");   // Tuesday: Fail
        QualityControl.Record(daily, Wednesday, 1.5, "Tech");
        QualityControl.Record(weekly, Monday9.AddDays(1), 3, "Tech");  // Tuesday: Fail, this week

        var data = QualityControlViewModel.ReadUnits(site.SiteID!.Value, Wednesday);

        var row = data.Units.Single(u => u.Unit.id == unitId);
        // Weekly sorts first: its Tuesday fail is this week's latest; the daily check's latest (today) passed.
        Assert.Equal(new[] { true, false }, row.Items.Select(i => QcStanding.IsOutOfLimit(i, data.Records, Wednesday)));
        Assert.Equal(1, row.Failed);                                     // was 2
        Assert.Equal((0, 0, 1), QualityControl.Summary(Wednesday));      // out of limit was 2
    }
}
