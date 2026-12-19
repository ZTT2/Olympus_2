using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// How a dashboard chart is drawn: shares of a whole (Pie), counts per period (Columns), counts per name, largest
/// first (Rows, for long names) or a count over time (Line).
/// </summary>
public enum DashboardChartKind { Pie, Columns, Rows, Line }

/// <summary>One named count of a dashboard chart (a pie slice, a column, a row or a point of a line).</summary>
public sealed record ChartValue(string Name, int Count);

/// <summary>
/// One line of a line chart with several lines: a value per point (null where there is nothing to show) and one
/// overall value for its legend.
/// </summary>
public sealed record ChartLine(string Name, IReadOnlyList<double?> Values, int? Overall);

/// <summary>One of the charts the Dashboard steps through, as data.</summary>
/// <param name="EmptyText">Shown instead of the chart when every count is zero.</param>
/// <param name="Note">What is counted and over which period, shown under the title (empty for none).</param>
/// <param name="IsMeasure">
/// The values are measures (such as median days), not counts: a zero is data, and only an empty list has nothing to show.
/// </param>
/// <param name="Lines">
/// A line chart with several lines (one per measure, with a legend); <see cref="Values"/> then names the points.
/// </param>
public sealed record DashboardChart(string Title, DashboardChartKind Kind, IReadOnlyList<ChartValue> Values, string EmptyText,
    string Note = "", bool IsMeasure = false, IReadOnlyList<ChartLine>? Lines = null, IReadOnlyList<int>? LastYear = null)
{
    /// <summary>A per-month chart also holds the same months a year earlier (DSH.20: the detail's ghost line), one per value.</summary>
    public bool HasLastYear => LastYear is { Count: > 0 } last && last.Count == Values.Count;

    public bool HasData => Lines is not null ? Lines.Any(l => l.Values.Any(v => v is not null))
        : IsMeasure ? Values.Count > 0
        : Values.Any(v => v.Count > 0);
}

/// <summary>
/// Builds the Dashboard's charts from the units, their schedule, the test sessions, the follow-ups, QC, test equipment,
/// shielding and dosimetry. Each chart has a pure builder (tested without a database) and <see cref="Load"/> reads
/// what they need.
/// </summary>
public static class DashboardCharts
{
    // Equipment
    public const string ByModality = "Equipment by Modality";
    public const string BySite = "Units by Site";
    public const string ByMake = "Units by Make";
    public const string ByPrimaryPhysicist = "Units by Primary Physicist";

    // Due dates and the schedule
    public const string ByWorkState = "Units by Work State";
    public const string ByDueState = "Units by Due State";
    public const string OverdueBySite = "Overdue Units by Site";
    public const string OverdueByModality = "Overdue Units by Modality";
    public const string DuePerMonth = "Units Due per Month";
    public const string SinceLastTest = "Time Since Last Test";
    public const string DueIn90ByPhysicist = "Due in 90 Days by Physicist";

    // Testing
    public const string TestsPerMonth = "Tests Completed per Month";
    public const string SessionsByOverallResult = "Test Sessions by Overall Result";
    public const string SessionsByPhysicist = "Test Sessions by Physicist";
    public const string SessionsByModality = "Test Sessions by Modality";
    public const string FailedResultsPerMonth = "Failed Test Results per Month";
    public const string MostFailedTests = "Most Failed Tests";
    public const string TurnaroundPerMonth = "Report Turnaround per Month";
    public const string TurnaroundByPhysicist = "Days to Report Sent by Physicist";
    public const string TurnaroundBySite = "Days to Report Sent by Site";

    // Follow-ups
    public const string FollowUpsBySeverity = "Open Follow-ups by Severity";
    public const string FollowUpsPerMonth = "Follow-ups Opened per Month";
    public const string FollowUpsByAge = "Open Follow-ups by Age";

    // Daily and weekly QC
    public const string QcByResult = "QC Records by Result";
    public const string QcPerWeek = "QC Records per Week";

    // Test equipment
    public const string InstrumentsByCalibrationState = "Test Equipment by Calibration State";
    public const string InstrumentsByCategory = "Test Equipment by Category";

    // Radiation safety
    public const string DesignsByStatus = "Shielding Designs by Status";
    public const string VerificationsByResult = "Shielding Verifications by Result";
    public const string DoseReportsPerMonth = "Dose Reports per Month";
    public const string DoseReportsByExamType = "Dose Reports by Exam Type";

    /// <summary>A pie keeps at most this many slices; the smallest are folded into "Other".</summary>
    public const int MaxSlices = 8;

    /// <summary>A row chart keeps at most this many rows; the smallest are folded into "Other".</summary>
    public const int MaxRows = 10;

    /// <summary>Months shown by the per-month charts, this month included.</summary>
    public const int Months = 12;

    /// <summary>Weeks shown by the QC per-week chart, this week included.</summary>
    public const int Weeks = 12;

    /// <summary>Days counted by the QC result chart, today included.</summary>
    public const int QcDays = 30;

    private const string Last12Months = "last 12 months";

    /// <summary>
    /// Every chart, in the order the Dashboard shows them (reads the database). With <paramref name="include"/>, only the charts
    /// whose title it accepts are built, and a read no included chart needs is never made (DSH-23: hidden cards cost nothing).
    /// </summary>
    /// <param name="history">Only the tests, follow-ups, QC, shielding and dose reports of these units and sites; null for all. Test equipment is of no site.</param>
    public static IReadOnlyList<DashboardChart> Load(IReadOnlyList<Units> units, IReadOnlyList<Sites> sites, DateTime today,
        Func<string, bool>? include = null, ChartHistory? history = null)
    {
        today = today.Date;
        var allUnits = units;
        units = units.Where(u => !u.IsRetired).ToList();   // the equipment and due-date charts count units in use; history keeps every unit
        var siteNames = sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First().Name);
        var unitModality = allUnits.Where(u => u.id is not null).GroupBy(u => u.id!.Value)
            .ToDictionary(g => g.Key, g => Modalities.Normalize(g.First().Modality) ?? "Unspecified");
        var from = FirstMonth(today);
        var fromLastYear = from.AddMonths(-Months);   // the per-month charts keep the same months a year earlier (DSH.20)
        var schedule = Defer(() => TestSchedule.GetSchedule(units, sites, today));
        var sessionsTwoYears = Defer(() => CompletedSessions(fromLastYear).Where(s => history.HasUnit(s.UnitId)).ToList());
        var sessions = Defer(() => sessionsTwoYears.Value.Where(s => s.Date >= from).ToList());
        var issues = Defer(() => TestIssues.Get(includeResolved: true).Where(i => history.HasUnit(i.UnitId)).ToList());
        var turnaround = Defer(() => TurnaroundRows(from, history, unitSite: allUnits.Where(u => u.id is not null).GroupBy(u => u.id!.Value)
            .ToDictionary(g => g.Key, g => g.First().SiteID is { } sid && siteNames.TryGetValue(sid, out var n) ? n : null)));
        var qc = Defer(() => QcRecords(QcFrom(today), history));
        var instruments = Defer(() => Read("TestInstruments", _ => InstrumentManager.GetInstruments(), new List<TestInstrument>()));
        var doseReportsTwoYears = Defer(() => DoseReports(fromLastYear, history));
        var doseReports = Defer(() => doseReportsTwoYears.Value.Where(r => r.Date >= from).ToList());

        var builders = new (string Title, Func<DashboardChart> Build)[]
        {
            (ByModality, () => Modality(units)),
            (BySite, () => UnitsBySite(units.Select(u => u.SiteID is { } id && siteNames.TryGetValue(id, out var n) ? n : null))),
            (ByMake, () => Makes(units.Select(u => u.Make))),
            (ByPrimaryPhysicist, () => PrimaryPhysicists(units.Select(u => u.Owner))),

            (ByWorkState, () => WorkStates(UnitWork.For(schedule.Value).Values)),
            (ByDueState, () => DueStates(schedule.Value.Select(i => i.State))),
            (OverdueBySite, () => Overdue(schedule.Value)),
            (OverdueByModality, () => OverdueModalities(schedule.Value)),
            (DuePerMonth, () => DueMonths(schedule.Value.Select(i => i.NextDue), today)),
            (SinceLastTest, () => SinceLastTested(schedule.Value.Where(i => i.State != DueState.NotScheduled).Select(i => i.LastTested), today)),
            (DueIn90ByPhysicist, () => DueByPhysicist(schedule.Value)),

            (TestsPerMonth, () => CompletedPerMonth(CountByMonth(sessionsTwoYears.Value.Select(s => s.Date)), today)),
            (SessionsByOverallResult, () => OverallResults(sessions.Value.Select(s => s.OverallResult))),
            (SessionsByPhysicist, () => Physicists(sessions.Value.Select(s => s.Physicist))),
            (SessionsByModality, () => SessionModalities(sessions.Value.Select(s => s.UnitId is { } id && unitModality.TryGetValue(id, out var m) ? m : null))),
            (FailedResultsPerMonth, () => FailedPerMonth(FailedResultMonths(fromLastYear, history), today)),
            (MostFailedTests, () => MostFailed(FailedTests(from, history))),
            (TurnaroundPerMonth, () => Turnaround(turnaround.Value, today)),
            (TurnaroundByPhysicist, () => TurnaroundPhysicists(turnaround.Value)),
            (TurnaroundBySite, () => TurnaroundSites(turnaround.Value)),

            (FollowUpsBySeverity, () => FollowUps(issues.Value.Where(i => i.IsOpen).Select(i => i.Severity))),
            (FollowUpsPerMonth, () => FollowUpsOpened(CountByMonth(issues.Value.Select(i => i.OpenedDate)), today)),
            (FollowUpsByAge, () => FollowUpAges(issues.Value.Where(i => i.IsOpen).Select(i => i.OpenedDate), today)),

            (QcByResult, () => QcResults(qc.Value.Where(r => r.Date >= today.AddDays(1 - QcDays)).SelectMany(r => Enumerable.Repeat(r.Status, r.Count)))),
            (QcPerWeek, () => QcWeeks(qc.Value.SelectMany(r => Enumerable.Repeat(r.Date, r.Count)), today)),

            (InstrumentsByCalibrationState, () => CalibrationStates(instruments.Value.Select(i => i.StateOn(today)))),
            (InstrumentsByCategory, () => Categories(instruments.Value.Select(i => i.Category))),

            (DesignsByStatus, () => DesignStatuses(Statuses("ShieldingDesigns", $"SELECT Status, COUNT(*) FROM ShieldingDesigns WHERE {history.UnitsSql("UnitID")} GROUP BY Status"))),
            (VerificationsByResult, () => VerificationResults(Statuses("ShieldingVerifications",
                $"SELECT Result, COUNT(*) FROM ShieldingVerifications WHERE Status IN ($c, $s) AND {history.UnitsSql("UnitID")} GROUP BY Result",
                ("$c", VerificationStatuses.Complete), ("$s", VerificationStatuses.Signed)))),
            (DoseReportsPerMonth, () => DoseReportMonths(CountByMonth(doseReportsTwoYears.Value.Select(r => r.Date)), today)),
            (DoseReportsByExamType, () => ExamTypes(doseReports.Value.Select(r => r.ExamType))),
        };
        return builders.Where(b => include?.Invoke(b.Title) ?? true).Select(b => b.Build()).ToList();
    }

    private static Lazy<T> Defer<T>(Func<T> read) => new(read);

    /* ===================== Equipment ===================== */

    public static DashboardChart Modality(IEnumerable<Units> units) =>
        new(ByModality, DashboardChartKind.Pie,
            Largest(Group(units.Select(u => Modalities.Normalize(u.Modality)), "Unspecified")),
            "No units recorded yet", "All units");

    /// <summary>The sites with the most units, largest first (a row chart: site names are long).</summary>
    public static DashboardChart UnitsBySite(IEnumerable<string?> siteNames) =>
        new(BySite, DashboardChartKind.Rows, Largest(Group(siteNames, "No site"), MaxRows), "No units recorded yet",
            "Sites with the most units");

    public static DashboardChart Makes(IEnumerable<string?> makes) =>
        new(ByMake, DashboardChartKind.Pie, Largest(Group(makes, "Make not recorded")), "No units recorded yet", "All units");

    public static DashboardChart PrimaryPhysicists(IEnumerable<string?> owners) =>
        new(ByPrimaryPhysicist, DashboardChartKind.Pie, Largest(Group(owners, "No primary physicist")),
            "No units recorded yet", "All units");

    /* ===================== Due dates and the schedule ===================== */

    /// <summary>One slice per work state that has units, in <see cref="UnitWork.Order"/>.</summary>
    public static DashboardChart WorkStates(IEnumerable<WorkState> states)
    {
        var counts = states.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        return new(ByWorkState, DashboardChartKind.Pie,
            UnitWork.Order.Where(counts.ContainsKey).Select(s => new ChartValue(UnitWork.Text(s), counts[s])).ToList(),
            "No units recorded yet", "All units");
    }

    /// <summary>The due-state names, the most urgent first.</summary>
    public static readonly IReadOnlyList<(DueState State, string Name)> DueStateOrder = new[]
    {
        (DueState.Overdue, "Overdue"), (DueState.NeverTested, "Never tested"), (DueState.DueSoon, "Due soon"),
        (DueState.UpToDate, "Up to date"), (DueState.Paused, "Out of service"), (DueState.NotScheduled, "Not scheduled")
    };

    /// <summary>One slice per due state that has units, the most urgent first.</summary>
    public static DashboardChart DueStates(IEnumerable<DueState> states)
    {
        var counts = states.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        return new(ByDueState, DashboardChartKind.Pie,
            DueStateOrder.Where(d => counts.ContainsKey(d.State)).Select(d => new ChartValue(d.Name, counts[d.State])).ToList(),
            "No units recorded yet", "All units");
    }

    public static DashboardChart Overdue(IEnumerable<DueItem> schedule) =>
        new(OverdueBySite, DashboardChartKind.Pie,
            Largest(Group(schedule.Where(i => i.IsOverdue).Select(i => i.SiteName), "No site")),
            "No overdue units", "Overdue and never-tested units");

    public static DashboardChart OverdueModalities(IEnumerable<DueItem> schedule) =>
        new(OverdueByModality, DashboardChartKind.Pie,
            Largest(Group(schedule.Where(i => i.IsOverdue).Select(i => Modalities.Normalize(i.Unit.Modality)), "Unspecified")),
            "No overdue units", "Overdue and never-tested units");

    /// <summary>
    /// The units due in the next 90 days (not overdue) per primary physicist, most first (the Physicist Workload table's
    /// "Due in 90 days" column).
    /// </summary>
    public static DashboardChart DueByPhysicist(IEnumerable<DueItem> schedule) =>
        new(DueIn90ByPhysicist, DashboardChartKind.Rows,
            Largest(Group(schedule.Where(i => PhysicistWorkload.IsDueWithin(i, 90)).Select(i => i.Unit.Owner), PhysicistWorkload.Unassigned), MaxRows),
            "No units due in the next 90 days", "Units due in the next 90 days, by primary physicist");

    /// <summary>The twelve months from <paramref name="today"/>'s, each with the units whose due date falls in it.</summary>
    public static DashboardChart DueMonths(IEnumerable<DateTime?> dueDates, DateTime today)
    {
        var first = new DateTime(today.Year, today.Month, 1);
        var counts = CountByMonth(dueDates.Where(d => d is { } due && due.Date >= today.Date).Select(d => d!.Value));
        return new(DuePerMonth, DashboardChartKind.Columns, MonthValues(first, counts), "No units due in the next 12 months",
            "Due dates in the next 12 months (overdue units not included)");
    }

    /// <summary>The names of the <see cref="SinceLastTested"/> groups, in their order on the chart.</summary>
    public static readonly IReadOnlyList<string> SinceLastTestGroups = new[]
    {
        "Under 6 months", "6–12 months", "12–18 months", "18–24 months", "Over 24 months", "Never tested"
    };

    /// <summary>Scheduled units grouped by how long ago their last test was (one column per group, all shown).</summary>
    public static DashboardChart SinceLastTested(IEnumerable<DateTime?> lastTested, DateTime today)
    {
        var counts = new int[SinceLastTestGroups.Count];
        foreach (var last in lastTested) counts[SinceLastTestGroup(last, today)]++;
        return new(SinceLastTest, DashboardChartKind.Columns,
            SinceLastTestGroups.Select((name, i) => new ChartValue(name, counts[i])).ToList(),
            "No scheduled units", "Scheduled units, by the date of their last test");
    }

    /// <summary>The index in <see cref="SinceLastTestGroups"/> of a unit last tested on <paramref name="lastTested"/>.</summary>
    public static int SinceLastTestGroup(DateTime? lastTested, DateTime today)
    {
        if (lastTested is not { } last) return SinceLastTestGroups.Count - 1;
        var months = MonthsBetween(last.Date, today.Date);
        return months switch
        {
            < 6 => 0,
            < 12 => 1,
            < 18 => 2,
            < 24 => 3,
            _ => 4
        };
    }

    /* ===================== Testing ===================== */

    /// <summary>The twelve months up to <paramref name="today"/>'s, oldest first, each with its count (zero when none).</summary>
    public static DashboardChart CompletedPerMonth(IReadOnlyDictionary<string, int> countByMonth, DateTime today) =>
        new(TestsPerMonth, DashboardChartKind.Columns, MonthValues(FirstMonth(today), countByMonth),
            "No tests completed in the last 12 months", "Complete test sessions, " + Last12Months, LastYear: LastYearCounts(today, countByMonth));

    /// <summary>Pass, Fail, Incomplete; any other overall result after them.</summary>
    public static DashboardChart OverallResults(IEnumerable<string?> results) =>
        new(SessionsByOverallResult, DashboardChartKind.Pie,
            Ordered(Group(results, "Not recorded"), TestStatus.Pass, TestStatus.Fail, TestStatus.Incomplete),
            "No tests completed in the last 12 months", "Complete test sessions, " + Last12Months);

    public static DashboardChart Physicists(IEnumerable<string?> physicists) =>
        new(SessionsByPhysicist, DashboardChartKind.Rows, Largest(Group(physicists, "Not recorded"), MaxRows),
            "No tests completed in the last 12 months", "Complete test sessions, " + Last12Months);

    public static DashboardChart SessionModalities(IEnumerable<string?> modalities) =>
        new(SessionsByModality, DashboardChartKind.Pie, Largest(Group(modalities, "Unspecified")),
            "No tests completed in the last 12 months", "Complete test sessions, " + Last12Months);

    public static DashboardChart FailedPerMonth(IReadOnlyDictionary<string, int> countByMonth, DateTime today) =>
        new(FailedResultsPerMonth, DashboardChartKind.Line, MonthValues(FirstMonth(today), countByMonth),
            "No failed test results in the last 12 months", "Failed tests in complete test sessions, " + Last12Months,
            LastYear: LastYearCounts(today, countByMonth));

    /// <summary>The tests that failed most often, largest first.</summary>
    public static DashboardChart MostFailed(IEnumerable<ChartValue> failuresByTest) =>
        new(MostFailedTests, DashboardChartKind.Rows, Largest(failuresByTest, MaxRows),
            "No failed test results in the last 12 months", "Failed tests in complete test sessions, " + Last12Months);

    /// <summary>The names of the three lines of <see cref="Turnaround"/>, in order.</summary>
    public static readonly IReadOnlyList<string> TurnaroundLines = new[] { "Test to signed", "Test to sent", "Test to acknowledged" };

    /// <summary>
    /// The twelve months up to <paramref name="today"/>'s, by the month of the test date: the median days from the test
    /// date to signed, to the report sent and to the site's acknowledgement (a line each, a gap in a month with none).
    /// The legend gives each median over the twelve months.
    /// </summary>
    public static DashboardChart Turnaround(IEnumerable<TurnaroundRow> rows, DateTime today)
    {
        var first = FirstMonth(today);
        var list = rows.Where(r => r.TestDate.Date >= first).ToList();
        var months = Enumerable.Range(0, Months).Select(i => first.AddMonths(i)).ToList();
        var measures = new Func<TurnaroundRow, int?>[] { r => r.DaysToSigned, r => r.DaysToSent, r => r.DaysToAcknowledged };
        var lines = measures.Select((days, i) => new ChartLine(TurnaroundLines[i],
            months.Select(m => Median(list.Where(r => MonthKey(r.TestDate) == MonthKey(m)).Select(days))).ToList(),
            RoundDays(Median(list.Select(days))))).ToList();
        var labels = months.Select(m => new ChartValue(m.ToString("MMM yy", CultureInfo.CurrentCulture), 0)).ToList();
        return new(TurnaroundPerMonth, DashboardChartKind.Line, labels, "No signed tests in the last 12 months",
            "Median days from the test date, signed tests by month of the test, " + Last12Months + "; legend: median over the 12 months",
            IsMeasure: true, Lines: lines);
    }

    /// <summary>The median days from the test date to the report sent, per physicist, the slowest on top.</summary>
    public static DashboardChart TurnaroundPhysicists(IEnumerable<TurnaroundRow> rows) =>
        new(TurnaroundByPhysicist, DashboardChartKind.Rows, SlowestMedians(rows, r => r.Physicist, "Not recorded"),
            "No reports sent for tests of the last 12 months", MedianDaysToSentNote, IsMeasure: true);

    /// <summary>The median days from the test date to the report sent, per site, the slowest on top.</summary>
    public static DashboardChart TurnaroundSites(IEnumerable<TurnaroundRow> rows) =>
        new(TurnaroundBySite, DashboardChartKind.Rows, SlowestMedians(rows, r => r.SiteName, "No site"),
            "No reports sent for tests of the last 12 months", MedianDaysToSentNote, IsMeasure: true);

    private const string MedianDaysToSentNote =
        "Median days from the test date to the report sent, signed tests of the " + Last12Months + ", slowest first";

    /// <summary>
    /// The median days to the report sent per name, the largest first; beyond <see cref="MaxRows"/> the rest become "Other"
    /// (the median of their reports together). Tests whose report was not sent are left out.
    /// </summary>
    private static List<ChartValue> SlowestMedians(IEnumerable<TurnaroundRow> rows, Func<TurnaroundRow, string?> name, string blank)
    {
        string Key(TurnaroundRow r) => string.IsNullOrWhiteSpace(name(r)) ? blank : name(r)!.Trim();
        var groups = rows.Where(r => r.DaysToSent is not null)
            .GroupBy(Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => (Name: g.Key, Days: g.Select(r => r.DaysToSent!.Value).ToList()))
            .Select(g => (g.Name, g.Days, Median: RoundDays(Median(g.Days.Select(d => (int?)d)))!.Value))
            .OrderByDescending(g => g.Median).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (groups.Count <= MaxRows) return groups.Select(g => new ChartValue(g.Name, g.Median)).ToList();
        var head = groups.Take(MaxRows - 1).Select(g => new ChartValue(g.Name, g.Median)).ToList();
        head.Add(new ChartValue("Other", RoundDays(Median(groups.Skip(MaxRows - 1).SelectMany(g => g.Days).Select(d => (int?)d)))!.Value));
        return head;
    }

    /// <summary>The median of the values that are not null; null when there are none.</summary>
    public static double? Median(IEnumerable<int?> values)
    {
        var sorted = values.Where(v => v is not null).Select(v => v!.Value).OrderBy(v => v).ToList();
        if (sorted.Count == 0) return null;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    /// <summary>A median in whole days (a half rounds up).</summary>
    public static int? RoundDays(double? days) => days is { } d ? (int)Math.Round(d, MidpointRounding.AwayFromZero) : null;

    /* ===================== Follow-ups ===================== */

    /// <summary>Critical, Major, Minor (the most severe first); any other severity after them.</summary>
    public static DashboardChart FollowUps(IEnumerable<string> openSeverities) =>
        new(FollowUpsBySeverity, DashboardChartKind.Pie,
            Ordered(Group(openSeverities, "Unspecified"), TestIssues.Critical, TestIssues.Major, TestIssues.Minor),
            "No open follow-ups", "Follow-ups not yet resolved");

    public static DashboardChart FollowUpsOpened(IReadOnlyDictionary<string, int> countByMonth, DateTime today) =>
        new(FollowUpsPerMonth, DashboardChartKind.Line, MonthValues(FirstMonth(today), countByMonth),
            "No follow-ups opened in the last 12 months", "Resolved or not, " + Last12Months, LastYear: LastYearCounts(today, countByMonth));

    /// <summary>The names of the <see cref="FollowUpAges"/> groups, in their order on the chart.</summary>
    public static readonly IReadOnlyList<string> FollowUpAgeGroups = new[]
    {
        "Under 30 days", "30–89 days", "90–179 days", "180 days or more"
    };

    /// <summary>Open follow-ups grouped by days since they were opened (one column per group, all shown).</summary>
    public static DashboardChart FollowUpAges(IEnumerable<DateTime> openedDates, DateTime today)
    {
        var counts = new int[FollowUpAgeGroups.Count];
        foreach (var opened in openedDates)
        {
            var days = (today.Date - opened.Date).Days;
            counts[days switch { < 30 => 0, < 90 => 1, < 180 => 2, _ => 3 }]++;
        }

        return new(FollowUpsByAge, DashboardChartKind.Columns,
            FollowUpAgeGroups.Select((name, i) => new ChartValue(name, counts[i])).ToList(),
            "No open follow-ups", "Days since each open follow-up was opened");
    }

    /* ===================== Daily and weekly QC ===================== */

    /// <summary>Pass, Fail, Recorded; any other result after them.</summary>
    public static DashboardChart QcResults(IEnumerable<string?> statuses) =>
        new(QcByResult, DashboardChartKind.Pie,
            Ordered(Group(statuses, "Not recorded"), Qc.QualityControl.Pass, Qc.QualityControl.Fail, Qc.QualityControl.Recorded),
            "No QC recorded in the last 30 days", "QC records, last 30 days");

    /// <summary>The twelve weeks (Monday to Sunday) up to <paramref name="today"/>'s, oldest first, by the Monday's date.</summary>
    public static DashboardChart QcWeeks(IEnumerable<DateTime> performed, DateTime today)
    {
        var first = WeekStart(today).AddDays(-7 * (Weeks - 1));
        var counts = performed.Where(d => d.Date >= first).GroupBy(d => WeekStart(d)).ToDictionary(g => g.Key, g => g.Count());
        var values = Enumerable.Range(0, Weeks).Select(i => first.AddDays(7 * i))
            .Select(week => new ChartValue(week.ToString("d MMM", CultureInfo.CurrentCulture), counts.GetValueOrDefault(week)))
            .ToList();
        return new(QcPerWeek, DashboardChartKind.Columns, values, "No QC recorded in the last 12 weeks",
            "QC records per week (Monday to Sunday), last 12 weeks");
    }

    /* ===================== Test equipment ===================== */

    /// <summary>Expired, Due soon, Current, Not recorded (the most urgent first).</summary>
    public static DashboardChart CalibrationStates(IEnumerable<CalibrationState> states)
    {
        var order = new[]
        {
            (CalibrationState.Expired, "Expired"), (CalibrationState.DueSoon, "Due soon"),
            (CalibrationState.Current, "Current"), (CalibrationState.NotRecorded, "Not recorded")
        };
        var counts = states.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        return new(InstrumentsByCalibrationState, DashboardChartKind.Pie,
            order.Where(o => counts.ContainsKey(o.Item1)).Select(o => new ChartValue(o.Item2, counts[o.Item1])).ToList(),
            "No test equipment recorded yet", "Test equipment in use (retired not included)");
    }

    public static DashboardChart Categories(IEnumerable<string?> categories) =>
        new(InstrumentsByCategory, DashboardChartKind.Pie, Largest(Group(categories, "No category")),
            "No test equipment recorded yet", "Test equipment in use (retired not included)");

    /* ===================== Radiation safety ===================== */

    public static DashboardChart DesignStatuses(IEnumerable<ChartValue> countByStatus) =>
        new(DesignsByStatus, DashboardChartKind.Pie, Largest(Merge(countByStatus, "No status")),
            "No shielding designs yet", "All shielding designs");

    /// <summary>Pass, Fail, Inconclusive, Incomplete, Not tested; any other result after them.</summary>
    public static DashboardChart VerificationResults(IEnumerable<ChartValue> countByResult) =>
        new(VerificationsByResult, DashboardChartKind.Pie,
            Ordered(Merge(countByResult, "Not recorded"), Shielding.VerificationResults.Pass, Shielding.VerificationResults.Fail,
                Shielding.VerificationResults.Inconclusive, Shielding.VerificationResults.Incomplete,
                Shielding.VerificationResults.NotTested),
            "No completed shielding verifications yet", "Complete and signed shielding verifications");

    public static DashboardChart DoseReportMonths(IReadOnlyDictionary<string, int> countByMonth, DateTime today) =>
        new(DoseReportsPerMonth, DashboardChartKind.Columns, MonthValues(FirstMonth(today), countByMonth),
            "No dose reports in the last 12 months", "Dose reports by exam date, " + Last12Months, LastYear: LastYearCounts(today, countByMonth));

    /// <summary>Radiography, Fluoroscopy, CT, Fetal dose; any other exam type after them.</summary>
    public static DashboardChart ExamTypes(IEnumerable<string?> examTypes) =>
        new(DoseReportsByExamType, DashboardChartKind.Pie,
            Ordered(Group(examTypes, "Not recorded"), Dosimetry.DoseReport.ExamTypes.ToArray()),
            "No dose reports in the last 12 months", "Dose reports by exam date, " + Last12Months);

    /* ===================== Helpers ===================== */

    /// <summary>"yyyy-MM" of a month, as the completed sessions are counted.</summary>
    public static string MonthKey(DateTime month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>The first day of the oldest of the twelve months up to <paramref name="today"/>'s.</summary>
    public static DateTime FirstMonth(DateTime today) => new DateTime(today.Year, today.Month, 1).AddMonths(1 - Months);

    /// <summary>The Monday of <paramref name="day"/>'s week.</summary>
    public static DateTime WeekStart(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Whole months from <paramref name="from"/> to <paramref name="to"/> (a month is complete on the same day of the month).</summary>
    public static int MonthsBetween(DateTime from, DateTime to)
    {
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month;
        return to.Day < from.Day ? months - 1 : months;
    }

    /// <summary>Counts per "yyyy-MM" month.</summary>
    public static Dictionary<string, int> CountByMonth(IEnumerable<DateTime> dates) =>
        dates.GroupBy(MonthKey).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>Twelve months from <paramref name="first"/>, oldest first, each with its count (zero when none).</summary>
    private static List<ChartValue> MonthValues(DateTime first, IReadOnlyDictionary<string, int> countByMonth) =>
        Enumerable.Range(0, Months).Select(i => first.AddMonths(i)).Select(month =>
            new ChartValue(month.ToString("MMM yy", CultureInfo.CurrentCulture),
                countByMonth.TryGetValue(MonthKey(month), out var n) ? n : 0)).ToList();

    /// <summary>The counts of the twelve months a year before <see cref="MonthValues"/>'s (DSH.20), oldest first.</summary>
    public static IReadOnlyList<int> LastYearCounts(DateTime today, IReadOnlyDictionary<string, int> countByMonth) =>
        Enumerable.Range(0, Months).Select(i => FirstMonth(today).AddMonths(i - Months))
            .Select(month => countByMonth.TryGetValue(MonthKey(month), out var n) ? n : 0).ToList();

    /// <summary>A count per name; blank names count under <paramref name="blank"/>.</summary>
    private static IEnumerable<ChartValue> Group(IEnumerable<string?> names, string blank) =>
        names.Select(n => string.IsNullOrWhiteSpace(n) ? blank : n.Trim())
            .GroupBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new ChartValue(g.First(), g.Count()));

    /// <summary>Counts read from the database, with blank names merged under <paramref name="blank"/>.</summary>
    private static IEnumerable<ChartValue> Merge(IEnumerable<ChartValue> counts, string blank) =>
        counts.Select(v => string.IsNullOrWhiteSpace(v.Name) ? v with { Name = blank } : v)
            .GroupBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new ChartValue(g.First().Name, g.Sum(v => v.Count)));

    /// <summary>The names in <paramref name="order"/> first (when present), then the others by name.</summary>
    private static List<ChartValue> Ordered(IEnumerable<ChartValue> values, params string[] order) =>
        values.OrderBy(v => Array.IndexOf(order, v.Name) is var i && i >= 0 ? i : order.Length)
            .ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>The largest groups first; beyond <paramref name="max"/> the rest become "Other".</summary>
    private static List<ChartValue> Largest(IEnumerable<ChartValue> values, int max = MaxSlices)
    {
        var sorted = values.OrderByDescending(v => v.Count).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sorted.Count <= max) return sorted;
        var head = sorted.Take(max - 1).ToList();
        head.Add(new ChartValue("Other", sorted.Skip(max - 1).Sum(v => v.Count)));
        return head;
    }

    /* ===================== Database reads ===================== */

    private sealed record SessionRow(DateTime Date, int? UnitId, string? Physicist, string? OverallResult);

    /// <summary>The number of QC records of one day and status.</summary>
    private sealed record DatedRow(DateTime Date, string? Status, int Count);

    private sealed record DoseRow(DateTime Date, string? ExamType);

    /// <summary>
    /// The signed, complete test sessions tested since <paramref name="from"/>, with their report delivery (if any) and
    /// the unit's site name.
    /// </summary>
    private static List<TurnaroundRow> TurnaroundRows(DateTime from, ChartHistory? history, IReadOnlyDictionary<int, string?> unitSite)
    {
        var deliveries = ReportDeliveries.All();
        return Read("TestSessions", c => Db.Query(c,
                    "SELECT ID, TestDate, SignedDate, UnitID, Physicist FROM TestSessions " +
                    "WHERE Status = $s AND SignedDate IS NOT NULL AND TestDate >= $from",
                    r => (Id: r.Int(0) ?? 0, Date: ParseDate(r.Str(1)), Signed: ParseDate(r.Str(2)), UnitId: r.Int(3), Physicist: r.Str(4)),
                    ("$s", TestSession.Complete), ("$from", From(from)))
                .Where(r => r.Date is not null && history.HasUnit(r.UnitId))
                .Select(r =>
                {
                    var delivery = deliveries.GetValueOrDefault(r.Id);
                    return new TurnaroundRow(r.Date!.Value, r.Signed, delivery?.SentDate, delivery?.AcknowledgedDate, r.Physicist,
                        r.UnitId is { } u ? unitSite.GetValueOrDefault(u) : null);
                }).ToList(),
            new List<TurnaroundRow>());
    }

    /// <summary>
    /// Runs <paramref name="read"/> when <paramref name="table"/> exists, else returns <paramref name="none"/>: a chart
    /// whose area was never opened (no table yet) shows its empty text instead of failing the whole carousel.
    /// </summary>
    private static T Read<T>(string table, Func<SqliteConnection, T> read, T none)
    {
        using var connection = Db.Open();
        return Db.TableExists(connection, table) ? read(connection) : none;
    }

    private static DateTime? ParseDate(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;

    private static string From(DateTime from) => from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static List<SessionRow> CompletedSessions(DateTime from) =>
        Read("TestSessions", c => Db.Query(c,
                "SELECT TestDate, UnitID, Physicist, OverallResult FROM TestSessions WHERE Status = $s AND TestDate >= $from",
                r => (Date: ParseDate(r.Str(0)), UnitId: r.Int(1), Physicist: r.Str(2), Result: r.Str(3)),
                ("$s", TestSession.Complete), ("$from", From(from)))
            .Where(r => r.Date is not null)
            .Select(r => new SessionRow(r.Date!.Value, r.UnitId, r.Physicist, r.Result)).ToList(),
            new List<SessionRow>());

    /// <summary>The failed results of completed tests since $from; a row kept for a test the session's rules leave out does not count (D139).</summary>
    private const string FailedResultsSql =
        "FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Status = $s AND r.Status = $f AND s.TestDate >= $from AND " +
        TestManager.NotLeftOutByRules;

    private static Dictionary<string, int> FailedResultMonths(DateTime from, ChartHistory? history) =>
        Read("TestResults", c => Db.Query(c,
                "SELECT substr(s.TestDate, 1, 7), COUNT(*) " + FailedResultsSql + " AND " + history.UnitsSql("s.UnitID") + " GROUP BY substr(s.TestDate, 1, 7)",
                r => (Month: r.Str(0) ?? string.Empty, Count: r.Int(1) ?? 0),
                ("$s", TestSession.Complete), ("$f", TestStatus.Fail), ("$from", From(from)))
            .ToDictionary(r => r.Month, r => r.Count),
            new Dictionary<string, int>());

    private static List<ChartValue> FailedTests(DateTime from, ChartHistory? history) =>
        Read("TestResults", c => Db.Query(c,
                "SELECT r.TestName, COUNT(*) " + FailedResultsSql + " AND " + history.UnitsSql("s.UnitID") + " GROUP BY r.TestName",
                r => new ChartValue(string.IsNullOrWhiteSpace(r.Str(0)) ? "Unnamed test" : r.Str(0)!, r.Int(1) ?? 0),
                ("$s", TestSession.Complete), ("$f", TestStatus.Fail), ("$from", From(from))),
            new List<ChartValue>());

    private static DateTime QcFrom(DateTime today) =>
        new[] { WeekStart(today).AddDays(-7 * (Weeks - 1)), today.AddDays(1 - QcDays) }.Min();

    private static List<DatedRow> QcRecords(DateTime from, ChartHistory? history) =>
        Read("QcRecords", c => Db.Query(c,
                // Counted per day and status in the database (speed plan 1.5): a large practice has hundreds of thousands of records.
                $"SELECT PerformedDate, Status, COUNT(*) FROM QcRecords WHERE PerformedDate >= $from AND {history.UnitsSql("UnitID")} GROUP BY PerformedDate, Status",
                r => (Date: ParseDate(r.Str(0)), Status: r.Str(1), Count: r.Int(2) ?? 0), ("$from", From(from)))
            .Where(r => r.Date is not null)
            .Select(r => new DatedRow(r.Date!.Value, r.Status, r.Count)).ToList(),
            new List<DatedRow>());

    private static List<DoseRow> DoseReports(DateTime from, ChartHistory? history) =>
        Read("DoseReports", c => Db.Query(c,
                $"SELECT ExamDate, ExamType FROM DoseReports WHERE ExamDate >= $from AND {history.SitesSql("SiteID")}",
                r => (Date: ParseDate(r.Str(0)), Type: r.Str(1)), ("$from", From(from)))
            .Where(r => r.Date is not null)
            .Select(r => new DoseRow(r.Date!.Value, r.Type)).ToList(),
            new List<DoseRow>());

    /// <summary>A "name, count" query over one table (an empty list when the table does not exist yet).</summary>
    private static List<ChartValue> Statuses(string table, string sql, params (string Name, object? Value)[] parameters) =>
        Read(table, c => Db.Query(c, sql, r => new ChartValue(r.Str(0) ?? string.Empty, r.Int(1) ?? 0), parameters),
            new List<ChartValue>());
}

/// <summary>
/// One signed test for the turnaround charts: its test date, when it was signed, when its report was sent and
/// acknowledged (null when not yet), its physicist and its unit's site.
/// </summary>
public sealed record TurnaroundRow(DateTime TestDate, DateTime? Signed, DateTime? Sent, DateTime? Acknowledged, string? Physicist,
    string? SiteName)
{
    public int? DaysToSigned => DaysFromTest(Signed);
    public int? DaysToSent => DaysFromTest(Sent);
    public int? DaysToAcknowledged => DaysFromTest(Acknowledged);

    /// <summary>Whole days from the test date to <paramref name="day"/> (never below zero).</summary>
    private int? DaysFromTest(DateTime? day) => day is { } d ? Math.Max(0, (d.Date - TestDate.Date).Days) : null;
}
