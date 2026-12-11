using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// WP-23 (A04-11, A18-14): the QC page's site read (<see cref="QualityControlViewModel.ReadUnits"/>) on fixed days. The
/// characterisation tests pin what the read returned when it asked <see cref="QualityControl.DueFor"/> and
/// <see cref="QualityControl.OutOfLimit"/> once per unit; the read now takes the same answers from three site-wide queries.
/// Week of Monday 2026-11-09: Monday 9, Tuesday 10, Wednesday 11, Friday 13, Sunday 15, Monday 16.
/// </summary>
public class QualityControlSiteReadTests
{
    private static readonly DateTime Monday9 = new(2026, 11, 9);
    private static readonly DateTime Wednesday = new(2026, 11, 11);
    private static readonly DateTime Sunday = new(2026, 11, 15);
    private static readonly DateTime Monday16 = new(2026, 11, 16);

    private static int AddCheck(int unitId, string frequency, DateTime created, string name = "Water phantom", double? low = null,
        double? high = null, int workingDays = QcWorkingDays.MondayToFriday) =>
        QualityControl.AddCheck(new QcCheck
        {
            UnitId = unitId, Frequency = frequency, Name = name, CreatedDate = created, LowLimit = low, HighLimit = high,
            WorkingDays = workingDays
        });

    private static int AddUnit(Sites site, string serial, string modality, string room)
    {
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "Revolution", SerialNumber = serial, Room = room,
            Department = "Radiology"
        });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial).id!.Value;
    }

    private static QcUnitData Unit(QcSiteData data, int unitId) => data.Units.Single(u => u.Unit.id == unitId);

    /// <summary>Each item as (check, state, last performed): the parts the page shows.</summary>
    private static List<(int? Check, QcDueState State, DateTime? Last)> Shape(IEnumerable<QcDueItem> items) =>
        items.Select(i => (i.Check.Id, i.State, i.LastPerformed)).ToList();

    /// <summary>The statements <paramref name="action"/> builds through <see cref="Db.Command"/>.</summary>
    private static int Statements(Action action)
    {
        var count = new StrongBox<int>();
        Db.TestStatementCount.Value = count;
        try { action(); }
        finally { Db.TestStatementCount.Value = null; }
        return count.Value;
    }

    // ------------------------------------------------------------------ query count (WP-23)

    [Fact]
    public void The_site_read_is_the_units_read_and_four_queries_whatever_the_number_of_units()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var ids = new List<int> { unit.id!.Value };
        void AddChecks(int unitId)
        {
            QualityControl.Record(AddCheck(unitId, QcCheck.Daily, Wednesday.AddDays(-20), "Output"), Wednesday.AddDays(-1), null, "Tech");
            QualityControl.Record(AddCheck(unitId, QcCheck.Weekly, Wednesday.AddDays(-20), "Phantom"), Wednesday.AddDays(-8), null, "Tech");
        }

        AddChecks(unit.id!.Value);
        var one = Statements(() => QualityControlViewModel.ReadUnits(siteId, Wednesday));
        Assert.Equal(4, Statements(() => QualityControl.StandingFor(ids, Wednesday, Wednesday)));   // checks, records, last days, closed days (QC.08)

        for (var i = 2; i <= 5; i++)
        {
            var id = AddUnit(site, $"SN-{i}", Modalities.CT, $"{i}");
            AddChecks(id);
            ids.Add(id);
        }

        Assert.Equal(one, Statements(() => QualityControlViewModel.ReadUnits(siteId, Wednesday)));
        Assert.Equal(4, Statements(() => QualityControl.StandingFor(ids, Wednesday, Wednesday)));   // checks, records, last days, closed days (QC.08)
        Assert.Equal(0, Statements(() => QualityControl.StandingFor(Array.Empty<int>(), Wednesday, Wednesday)));
    }

    // ------------------------------------------------------------------ characterisation (green on the per-unit read)

    [Fact]
    public void A_check_last_done_over_four_weeks_ago_is_missed_and_keeps_its_last_day()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var check = AddCheck(unitId, QcCheck.Daily, Wednesday.AddDays(-60));
        QualityControl.Record(check, Wednesday.AddDays(-35), null, "Tech");

        var data = QualityControlViewModel.ReadUnits(site.SiteID!.Value, Wednesday);

        var row = Unit(data, unitId);
        var item = Assert.Single(row.Items);
        Assert.Equal(QcDueState.Missed, item.State);
        Assert.Equal(Wednesday.AddDays(-35), item.LastPerformed);
        Assert.Equal((0, 1, 0), (row.Due, row.Missed, row.Failed));
        Assert.Empty(data.Records);   // before the grid's four weeks
        Assert.Equal(Wednesday, data.Today);
    }

    [Fact]
    public void A_check_created_today_is_due_not_missed_and_never_recorded()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var daily = AddCheck(unitId, QcCheck.Daily, Wednesday, "Output");
        var weekly = AddCheck(unitId, QcCheck.Weekly, Wednesday, "Phantom");

        var row = Unit(QualityControlViewModel.ReadUnits(site.SiteID!.Value, Wednesday), unitId);

        // Weekly sorts before Daily (ORDER BY Frequency DESC), then by name.
        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (weekly, QcDueState.Due, null), (daily, QcDueState.Due, null) }, Shape(row.Items));
        Assert.Equal((2, 0, 0), (row.Due, row.Missed, row.Failed));
    }

    [Fact]
    public void A_weekly_check_at_the_Monday_boundary_counts_Sunday_for_last_week_and_Monday_for_this_week()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var done = AddCheck(unitId, QcCheck.Weekly, Monday16.AddDays(-28), "Done on Sunday");
        var never = AddCheck(unitId, QcCheck.Weekly, Monday16.AddDays(-28), "Never done");
        QualityControl.Record(done, Sunday.AddDays(-11), null, "Tech");   // Wednesday 4: the week before Sunday's
        QualityControl.Record(done, Sunday, null, "Tech");
        var siteId = site.SiteID!.Value;

        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (done, QcDueState.Done, Sunday), (never, QcDueState.Missed, null) },
            Shape(Unit(QualityControlViewModel.ReadUnits(siteId, Sunday), unitId).Items));
        var monday = Unit(QualityControlViewModel.ReadUnits(siteId, Monday16), unitId);
        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (done, QcDueState.Due, Sunday), (never, QcDueState.Missed, null) }, Shape(monday.Items));
        Assert.Equal((1, 1, 0), (monday.Due, monday.Missed, monday.Failed));

        QualityControl.Record(done, Monday16, null, "Tech");
        Assert.Equal((done, QcDueState.Done, (DateTime?)Monday16), Shape(Unit(QualityControlViewModel.ReadUnits(siteId, Monday16), unitId).Items)[0]);
    }

    [Fact]
    public void Out_of_limit_counts_only_active_checks_whose_latest_record_of_today_failed_not_every_fail_this_week()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var output = AddCheck(unitId, QcCheck.Daily, Monday9.AddDays(-14), "Output", 1, 2, QcWorkingDays.EveryDay);
        var retired = AddCheck(unitId, QcCheck.Daily, Monday9.AddDays(-14), "Retired", 1, 2, QcWorkingDays.EveryDay);
        var lastWeek = QualityControl.Record(output, Monday9.AddDays(-3), 3, "Tech");    // Friday 6: last week, not counted
        var monday = QualityControl.Record(output, Monday9, 3, "Tech");
        var tuesday = QualityControl.Record(retired, Monday9.AddDays(1), 3, "Tech");
        var tuesdayOutput = QualityControl.Record(output, Monday9.AddDays(1), 1.5, "Tech");   // so Wednesday is not missed
        var wednesday = QualityControl.Record(output, Wednesday, 1.5, "Tech");           // Pass
        var friday = QualityControl.Record(output, Wednesday.AddDays(2), 3, "Tech");     // after "today", still counted
        QualityControl.Record(output, Monday16, 3, "Tech");                              // next week: counted, after the grid
        QualityControl.Retire(retired);

        var data = QualityControlViewModel.ReadUnits(site.SiteID!.Value, Wednesday);

        var row = Unit(data, unitId);
        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (output, QcDueState.Done, Monday16) }, Shape(row.Items));
        // Q18 (WP-34b): Wednesday's latest Output record passed and the retired check has no standing, so 0 (was 4: every
        // Fail record of the unit from Monday on, the retired check's and Friday's included).
        Assert.Equal((0, 0, 0), (row.Due, row.Missed, row.Failed));
        Assert.Equal(new[] { lastWeek.Id, monday.Id, tuesday.Id, tuesdayOutput.Id, wednesday.Id, friday.Id }, data.Records.Select(r => r.Id));
    }

    [Fact]
    public void The_read_holds_the_sites_units_in_modality_and_room_order_each_with_its_own_checks_and_records()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit();
        var firstId = first.id!.Value;
        var ct = AddUnit(site, "SN-2", Modalities.CT, "9");
        var (_, elsewhere) = db.AddSiteAndUnit("Other Clinic", "SN-9");
        var firstCheck = AddCheck(firstId, QcCheck.Daily, Wednesday.AddDays(-7));
        var ctCheck = AddCheck(ct, QcCheck.Weekly, Wednesday.AddDays(-30));
        var otherCheck = AddCheck(elsewhere.id!.Value, QcCheck.Daily, Wednesday.AddDays(-7));
        QualityControl.Record(firstCheck, Wednesday.AddDays(-1), null, "Tech");
        QualityControl.Record(otherCheck, Wednesday, null, "Tech");

        var data = QualityControlViewModel.ReadUnits(site.SiteID!.Value, Wednesday);

        var expected = EquipmentManager.GetUnits().Where(u => u.SiteID == site.SiteID).OrderBy(u => u.Modality).ThenBy(u => u.Room)
            .Select(u => u.id).ToList();
        Assert.Equal(expected, data.Units.Select(u => u.Unit.id).ToList());
        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (firstCheck, QcDueState.Due, Wednesday.AddDays(-1)) }, Shape(Unit(data, firstId).Items));
        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (ctCheck, QcDueState.Missed, null) }, Shape(Unit(data, ct).Items));
        Assert.DoesNotContain(data.Records, r => r.CheckId == otherCheck);
    }

    [Fact]
    public void A_Monday_only_daily_check_with_last_Monday_unrecorded_is_missed_on_Monday()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var check = AddCheck(unitId, QcCheck.Daily, Monday9.AddDays(-21), workingDays: QcWorkingDays.Of([DayOfWeek.Monday]));
        QualityControl.Record(check, Monday9.AddDays(-7), null, "Tech");   // the Monday before: not the one the rule looks at

        var row = Unit(QualityControlViewModel.ReadUnits(site.SiteID!.Value, Monday16), unitId);

        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (check, QcDueState.Missed, Monday9.AddDays(-7)) }, Shape(row.Items));
    }

    [Fact]
    public void A_Monday_to_Friday_daily_check_done_on_Friday_is_not_due_on_Saturday()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var check = AddCheck(unitId, QcCheck.Daily, Monday9.AddDays(-21));
        var friday = Monday9.AddDays(4);
        QualityControl.Record(check, friday, null, "Tech");

        var row = Unit(QualityControlViewModel.ReadUnits(site.SiteID!.Value, friday.AddDays(1)), unitId);

        Assert.Equal(new List<(int?, QcDueState, DateTime?)> { (check, QcDueState.NotDue, friday) }, Shape(row.Items));
        Assert.Equal((0, 0, 0), (row.Due, row.Missed, row.Failed));
    }

    // ------------------------------------------------------------------ the page (WP-23 review)

    [AvaloniaFact]
    public void Selecting_a_unit_again_reads_its_checklist_fresh_so_a_record_made_elsewhere_shows_as_done()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, first) = db.AddSiteAndUnit();
            var second = AddUnit(site, "SN-2", Modalities.CT, "9");
            var check = AddCheck(first.id!.Value, QcCheck.Daily, DateTime.Today, workingDays: QcWorkingDays.EveryDay);
            AddCheck(second, QcCheck.Daily, DateTime.Today, workingDays: QcWorkingDays.EveryDay);
            GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.qc", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
            var page = new QualityControlViewModel();
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == first.id);
            Assert.Equal(QcDueState.Due, page.Checks.Single(c => c.Check.Id == check).Item.State);

            QualityControl.Record(check, DateTime.Today, null, "Another computer");   // behind the page's back
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == second);
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == first.id);

            Assert.Equal(QcDueState.Done, page.Checks.Single(c => c.Check.Id == check).Item.State);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
