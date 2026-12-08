using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>Plan Week's planner (ranking, time per site, packing into the week, the tasks) and the physicist workload counts.</summary>
public class WeekPlannerTests
{
    private static readonly DateTime Today = new(2026, 12, 9);   // a Wednesday
    private static int _nextId;

    /// <summary>A unit of site <paramref name="siteId"/> due in <paramref name="days"/> days (null: never tested).</summary>
    internal static DueItem Due(int siteId, string modality = Modalities.XRayRoom, int? days = 10, string? owner = "Pat Smith",
        DueState? state = null, DateTime? today = null)
    {
        var day = today ?? Today;
        var id = Interlocked.Increment(ref _nextId);
        var unit = new Units { id = id, SiteID = siteId, Modality = modality, Make = "Make", Model = $"Model {id}", SerialNumber = $"S{id}", Owner = owner };
        DateTime? next = days is { } d ? day.AddDays(d) : null;
        var st = state ?? (days switch
        {
            null => DueState.NeverTested,
            < 0 => DueState.Overdue,
            <= TestSchedule.DueSoonDays => DueState.DueSoon,
            _ => DueState.UpToDate
        });
        return new DueItem(unit, $"Site {siteId}", 12, false, null, next, st, day);
    }

    private static WeekPlanSite Site(int id, int minutes) =>
        new(id, $"Site {id}", new[] { Due(id) }, 0, Today.AddDays(id), minutes);

    [Theory]
    [InlineData(Modalities.CT, 90)]
    [InlineData(Modalities.MRI, 120)]
    [InlineData(Modalities.XRayRoom, 45)]
    [InlineData(Modalities.XRayPortable, 45)]
    [InlineData("Mammography", 60)]
    [InlineData(Modalities.FluoroCArm, 60)]
    [InlineData(Modalities.Ultrasound, 30)]
    [InlineData(Modalities.NMPET, 90)]
    [InlineData(Modalities.DentalCBCT, WeekPlanner.OtherMinutes)]
    [InlineData(null, WeekPlanner.OtherMinutes)]
    public void Each_unit_takes_its_modalitys_minutes(string? modality, int minutes) =>
        Assert.Equal(minutes, WeekPlanner.MinutesFor(modality));

    [Fact]
    public void Candidates_are_overdue_never_tested_or_due_in_the_window_and_not_on_the_calendar()
    {
        var overdue = Due(1, days: -3);
        var never = Due(1, days: null);
        var soon = Due(1, days: 40);
        var later = Due(1, days: 50);
        var notScheduled = Due(1, days: null, state: DueState.NotScheduled);
        var noSite = Due(1, days: 5) with { Unit = new Units { id = 999, Modality = Modalities.CT } };
        var booked = Due(1, days: 5);

        var candidates = WeekPlanner.Candidates(new[] { overdue, never, soon, later, notScheduled, noSite, booked }, Today,
            WeekPlanner.DefaultWindowDays, i => i == booked);

        Assert.Equal(new[] { overdue, never, soon }, candidates);
        Assert.Contains(later, WeekPlanner.Candidates(new[] { later }, Today, 60));
    }

    [Fact]
    public void Sites_rank_by_overdue_units_then_the_earliest_due_date()
    {
        var units = new[]
        {
            Due(1, days: -5),                                       // 1 overdue
            Due(2, days: -1), Due(2, days: -2), Due(2, days: 20),   // 2 overdue
            Due(3, days: 10),
            Due(4, days: 5), Due(4, Modalities.CT, days: 25),
            Due(5, days: null),                                     // never tested: overdue, due now
        };

        var ranked = WeekPlanner.Rank(units);

        Assert.Equal(new[] { 2, 5, 1, 4, 3 }, ranked.Select(s => s.SiteId));
        Assert.Equal(2, ranked[0].OverdueCount);
        Assert.Equal(3 * 45, ranked[0].Minutes);
        Assert.Null(ranked[1].EarliestDue);
        Assert.Equal(45 + 90, ranked[3].Minutes);
        Assert.Equal(Today.AddDays(5), ranked[3].EarliestDue);
        Assert.StartsWith("2 units · ", ranked[3].Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Packing_gives_each_site_its_own_day_first_then_fills_days_up_to_the_limit()
    {
        var monday = new DateTime(2026, 12, 14);
        var days = WeekPlanner.WorkingDays(monday, Today);
        var sites = Enumerable.Range(1, 7).Select(i => Site(i, 180)).ToList();

        var plan = WeekPlanner.Pack(sites, days, WeekPlanner.DefaultDailyLimitMinutes);

        Assert.Equal(days, plan.Take(5).Select(e => e.Day!.Value));     // one site a day, Monday to Friday
        Assert.Equal(monday, plan[5].Day);                                // 180 + 180 fits in 7 h: Monday again
        Assert.Equal(monday.AddDays(1), plan[6].Day);                     // Monday is full (360 + 180 > 420): Tuesday
    }

    [Fact]
    public void A_site_that_fits_nowhere_goes_to_next_week()
    {
        var days = WeekPlanner.WorkingDays(new DateTime(2026, 12, 14), Today);
        var plan = WeekPlanner.Pack(new[] { Site(1, 500), Site(2, 400), Site(3, 400), Site(4, 400), Site(5, 400), Site(6, 400), Site(7, 400) },
            days, 420);

        Assert.Null(plan[0].Day);                                         // over the daily limit alone
        Assert.Equal(days, plan.Skip(1).Take(5).Select(e => e.Day!.Value));
        Assert.Null(plan[6].Day);                                         // every day is full
    }

    [Fact]
    public void The_week_is_monday_to_friday_without_the_days_already_past()
    {
        Assert.Equal(new DateTime(2026, 12, 7), WeekPlanner.MondayOf(Today));
        Assert.Equal(new DateTime(2026, 12, 7), WeekPlanner.MondayOf(new DateTime(2026, 12, 13)));   // Sunday: the week before
        Assert.Equal(new[] { Today, Today.AddDays(1), Today.AddDays(2) }, WeekPlanner.WorkingDays(new DateTime(2026, 12, 7), Today));
        Assert.Equal(5, WeekPlanner.WorkingDays(new DateTime(2026, 12, 14), Today).Count);
    }

    [Fact]
    public void Plan_suggests_the_most_urgent_site_first_on_the_first_day()
    {
        var plan = WeekPlanner.Plan(new[] { Due(1, days: 20), Due(2, days: -4), Due(3, days: 200) }, new DateTime(2026, 12, 14), Today);

        Assert.Equal(new[] { 2, 1 }, plan.Select(e => e.Site.SiteId));
        Assert.Equal(new DateTime(2026, 12, 14), plan[0].Day);
        Assert.Equal(new DateTime(2026, 12, 15), plan[1].Day);
    }

    [Fact]
    public void The_tasks_are_one_site_visit_and_one_linked_test_due_task_per_unit_on_the_day()
    {
        var day = new DateTime(2026, 12, 15);
        var a = Due(1, days: -2);
        var b = Due(1, Modalities.CT, days: 3);
        var site = WeekPlanner.Rank(new[] { a, b }).Single();
        var later = WeekPlanner.Rank(new[] { Due(2) }).Single();
        var pat = new User { UserId = 7, FirstName = "Pat", LastName = "Smith" };

        var tasks = WeekPlanner.Tasks(new[] { new WeekPlanEntry(site, day), new WeekPlanEntry(later, null) }, pat);

        Assert.Equal(3, tasks.Count);
        Assert.Equal("Site visit: Site 1", tasks[0].Name);
        Assert.Equal(1, tasks[0].SiteId);
        Assert.Null(tasks[0].UnitId);
        Assert.Equal(new[] { a.TaskName, b.TaskName }, tasks.Skip(1).Select(t => t.Name));
        Assert.Equal(new int?[] { a.Unit.id, b.Unit.id }, tasks.Skip(1).Select(t => t.UnitId));
        Assert.All(tasks, t =>
        {
            Assert.Equal(day, t.StartAt);
            Assert.Equal(day.AddDays(1), t.EndAt);
            Assert.Equal("All day", t.ScheduleText);
            Assert.Equal(7, t.AssignedUserId);
        });
    }

    [Fact]
    public void A_primary_physicist_is_matched_by_full_name_or_username()
    {
        var pat = new User { UserId = 7, Username = "psmith", FirstName = "Pat", LastName = "Smith" };
        Assert.True(WeekPlanner.IsPrimaryPhysicist(" pat smith ", pat));
        Assert.True(WeekPlanner.IsPrimaryPhysicist("PSMITH", pat));
        Assert.False(WeekPlanner.IsPrimaryPhysicist("Pat", pat));
        Assert.False(WeekPlanner.IsPrimaryPhysicist(null, pat));
    }

    [Fact]
    public void The_workload_counts_each_physicists_sites_units_due_dates_drafts_and_follow_ups()
    {
        var schedule = new[]
        {
            Due(1, days: 10, owner: "Pat Smith"), Due(1, days: 60, owner: "pat smith "), Due(2, days: -3, owner: "Pat Smith"),
            Due(2, days: null, owner: "Pat Smith"), Due(2, days: 200, owner: "Pat Smith"),
            Due(3, days: 80, owner: "Lee Wong"),
            Due(3, days: 5, owner: null),
            Due(3, days: 5, owner: "Lee Wong", state: DueState.Retired),
        };
        var drafts = new Dictionary<int, int> { [schedule[0].Unit.id!.Value] = 2, [schedule[5].Unit.id!.Value] = 1 };
        var followUps = new Dictionary<int, int> { [schedule[2].Unit.id!.Value] = 3 };

        var rows = PhysicistWorkload.Build(schedule, drafts, followUps);

        Assert.Equal(new[] { "Lee Wong", "Pat Smith", PhysicistWorkload.Unassigned }, rows.Select(r => r.Physicist));
        Assert.Equal(new WorkloadRow("Pat Smith", Sites: 2, Units: 5, DueIn30: 1, DueIn90: 2, Overdue: 2, OpenDrafts: 2, OpenFollowUps: 3), rows[1]);
        Assert.Equal(new WorkloadRow("Lee Wong", 1, 1, 0, 1, 0, 1, 0), rows[0]);       // the retired unit is left out
        Assert.True(rows[2].IsUnassigned);

        var chart = DashboardCharts.DueByPhysicist(schedule);
        Assert.Equal(DashboardChartKind.Rows, chart.Kind);
        Assert.Equal(new[] { new ChartValue("Pat Smith", 2), new ChartValue("Lee Wong", 1), new ChartValue(PhysicistWorkload.Unassigned, 1) },
            chart.Values);
    }

    [Fact]
    public void A_workload_site_shows_mixed_when_its_units_have_different_physicists()
    {
        var sites = new[] { new Sites { SiteID = 1, Name = "B Clinic" }, new Sites { SiteID = 2, Name = "A Hospital" }, new Sites { SiteID = 3, Name = "Empty" } };
        var units = new[]
        {
            new Units { id = 1, SiteID = 1, Owner = "Pat" }, new Units { id = 2, SiteID = 1, Owner = "pat " },
            new Units { id = 3, SiteID = 2, Owner = "Pat" }, new Units { id = 4, SiteID = 2, Owner = null },
        };

        var rows = PhysicistWorkload.Sites(units, sites);

        Assert.Equal(new[] { new WorkloadSite(2, "A Hospital", 2, PhysicistWorkload.Mixed), new WorkloadSite(1, "B Clinic", 2, "Pat") }, rows);
        Assert.Equal(new[] { "Lee Wong", "pat", "Pat Smith" },
            PhysicistWorkload.PhysicistNames(new[] { new User { FirstName = "Pat", LastName = "Smith" } }, new[] { "Lee Wong", " pat", null }));
    }
}
