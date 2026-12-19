using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.FieldWork;

/// <summary>The unit downtime record (B3.06): day counting, merging of sources, service calls flagged as taking a unit down, and the dialog.</summary>
public class UnitDowntimeTests
{
    private static readonly DateTime Today = new(2026, 12, 15);

    private static DowntimePeriod P(string from, string? to, DowntimeSource source = DowntimeSource.Manual) =>
        new(1, DateTime.Parse(from), to is null ? null : DateTime.Parse(to), source, "x");

    [Fact]
    public void Days_are_inclusive_clipped_to_the_span_and_open_periods_run_to_today()
    {
        Assert.Equal(7, UnitDowntime.DaysIn([P("2026-03-03", "2026-03-09")], new(2026, 1, 1), new(2026, 12, 31), Today));
        Assert.Equal(3, UnitDowntime.DaysIn([P("2025-12-29", "2026-01-03")], new(2026, 1, 1), new(2026, 12, 31), Today));   // only 1-3 Jan are in 2026
        Assert.Equal(6, UnitDowntime.DaysIn([P("2026-12-10", null)], new(2026, 1, 1), new(2026, 12, 31), Today));            // 10..15 Dec
        Assert.Equal(1, UnitDowntime.DaysIn([P("2026-06-01", "2026-06-01")], new(2026, 1, 1), new(2026, 12, 31), Today));    // a part-day counts whole
    }

    [Fact]
    public void Overlapping_periods_count_a_day_once()
    {
        var days = UnitDowntime.DaysIn([P("2026-03-01", "2026-03-10"), P("2026-03-05", "2026-03-12", DowntimeSource.ServiceCall), P("2026-03-06", "2026-03-07")],
            new(2026, 1, 1), new(2026, 12, 31), Today);
        Assert.Equal(12, days);
    }

    private static UnitDownMark Mark(int id, string kind, string marked, string received) =>
        new(id, 1, kind, null, null, null, DateTime.Parse(marked), DateTime.Parse(received));

    [Fact]
    public void Only_confirmed_marks_make_a_period_and_it_ends_when_the_site_said_it_was_back_if_that_came_first()
    {
        // The site said down on 1 Mar, the practice confirmed on 3 Mar; the site said back on 6 Mar, the practice answered on 9 Mar.
        var marks = new[]
        {
            Mark(1, SiteReportWrites.Down, "2026-03-01", "2026-03-01"), Mark(2, SiteReportWrites.Confirmed, "2026-03-03", "2026-03-03"),
            Mark(3, SiteReportWrites.Back, "2026-03-06", "2026-03-06"), Mark(4, SiteReportWrites.Returned, "2026-03-09", "2026-03-09")
        };
        var period = Assert.Single(UnitDowntime.FromMarks(1, marks));
        Assert.Equal(new DateTime(2026, 3, 1), period.From);
        Assert.Equal(new DateTime(2026, 3, 6), period.To);
        Assert.Empty(UnitDowntime.FromMarks(1, [Mark(1, SiteReportWrites.Down, "2026-03-01", "2026-03-01")]));   // never confirmed: not counted
        Assert.Null(Assert.Single(UnitDowntime.FromMarks(1, [Mark(1, SiteReportWrites.Confirmed, "2026-03-03", "2026-03-03")])).To);   // still down
    }

    [Fact]
    public void A_year_ends_at_today_for_the_current_year_and_in_December_for_a_past_one()
    {
        Assert.Equal(Today, UnitDowntime.Year(2026, Today).To);
        Assert.Equal(new DateTime(2025, 12, 31), UnitDowntime.Year(2025, Today).To);
    }

    [Fact]
    public void Problems_cover_the_typed_in_period()
    {
        Assert.NotNull(UnitDowntime.Problem(UnitDowntime.KindManual, null, null, null));
        Assert.NotNull(UnitDowntime.Problem(UnitDowntime.KindManual, new DateTime(2026, 3, 9), new DateTime(2026, 3, 3), null));
        Assert.Null(UnitDowntime.Problem(UnitDowntime.KindManual, new DateTime(2026, 3, 3), null, "Tube failed"));
    }

    [Fact]
    public void A_service_call_counts_only_after_it_is_flagged_and_stops_when_unflagged()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var unitId = unit.id!.Value;
        var call = ServiceCalls.Add(unitId, new DateTime(2026, 12, 1), new DateTime(2026, 12, 4), "GE", "Tube");
        Assert.Equal(0, UnitDowntime.ForUnit(unitId, "u", 2026, Today).Days);
        UnitDowntime.SetTookDown(unitId, UnitDowntime.KindServiceCall, call, true);
        Assert.Equal(4, UnitDowntime.ForUnit(unitId, "u", 2026, Today).Days);
        UnitDowntime.SetTookDown(unitId, UnitDowntime.KindServiceCall, call, true);   // twice is the same
        Assert.Equal(4, UnitDowntime.ForUnit(unitId, "u", 2026, Today).Days);
        UnitDowntime.SetTookDown(unitId, UnitDowntime.KindServiceCall, call, false);
        Assert.Equal(0, UnitDowntime.ForUnit(unitId, "u", 2026, Today).Days);
        Assert.Empty(UnitDowntime.ForSite([unit], 2026, Today));
    }

    [Fact]
    public void Typed_in_periods_add_up_per_site_and_deleting_the_unit_removes_them()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var unitId = unit.id!.Value;
        UnitDowntime.AddManual(unitId, new DateTime(2026, 5, 1), new DateTime(2026, 5, 3), "Tube");
        var id = UnitDowntime.AddManual(unitId, new DateTime(2026, 6, 1), new DateTime(2026, 6, 2), null);
        var site1 = Assert.Single(UnitDowntime.ForSite([unit], 2026, Today));
        Assert.Equal(5, site1.Days);
        UnitDowntime.Delete(id);
        Assert.Equal(3, UnitDowntime.ForUnit(unitId, "u", 2026, Today).Days);
        EquipmentManager.DeleteUnit(unitId);
        Assert.Empty(UnitDowntime.Records(unitId));
    }

    [Fact]
    public void The_dialog_lists_calls_to_flag_and_adds_a_typed_in_period()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (_, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        ServiceCalls.Add(unit.id!.Value, new DateTime(2026, 12, 1), new DateTime(2026, 12, 4), "GE", "Tube");
        var vm = new UnitDowntimeViewModel(null, [unit], unit.id, () => Today);
        var row = Assert.Single(vm.Candidates);
        row.TookDown = true;
        Assert.Contains("4 days", vm.Summary);
        vm.From = new DateTime(2026, 2, 1);
        vm.To = new DateTime(2026, 2, 2);
        vm.AddPeriodCommand.Execute(null);
        Assert.Contains("6 days", vm.Summary);
        vm.RemovePeriodCommand.Execute(vm.Periods.Single(p => p.CanRemove));
        Assert.Contains("4 days", vm.Summary);
        vm.AddPeriodCommand.Execute(null);   // nothing typed
        Assert.NotNull(vm.Message);
    }

    [Fact]
    public void The_annual_summary_lists_days_out_of_service_only_when_some_unit_had_any()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var period = Olympus_2.Services.AnnualPeriod.CalendarYear(2026, Today);
        var none = Olympus_2.Services.AnnualSiteSummaryData.Read(site.SiteID!.Value, period, Today)!;
        Assert.Empty(none.Downtime);
        UnitDowntime.AddManual(unit.id!.Value, new DateTime(2026, 5, 1), new DateTime(2026, 5, 3), "Tube");
        var summary = Olympus_2.Services.AnnualSiteSummaryData.Read(site.SiteID.Value, period, Today)!;
        Assert.Equal(3, Assert.Single(summary.Downtime).Days);
        Assert.True(Olympus_2.Services.AnnualSiteSummaryService.GeneratePdf(summary).Length > 1000);
    }
}
