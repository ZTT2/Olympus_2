using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>The annual summary: the pure data builder, the period list and the PDF.</summary>
public class AnnualSiteSummaryTests
{
    internal static readonly DateTime Today = new(2026, 12, 8);
    internal static readonly AnnualPeriod Year2025 = AnnualPeriod.CalendarYear(2025, Today);

    private static Units Unit(int id, string model, string? status = null, DateTime? retired = null) => new()
    {
        id = id, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Siemens", Model = model, Room = "3", SerialNumber = $"SN-{id}",
        ServiceStatus = status, RetiredDate = retired
    };

    private static TestSession Session(int id, int unit, DateTime date, string result = TestStatus.Pass, string? signedBy = "Dr A",
        string status = TestSession.Complete) => new()
    {
        Id = id, UnitId = unit, TestDate = date, Status = status, OverallResult = result, Physicist = "Tester", TestType = "Annual survey",
        SignedBy = signedBy, SignedDate = signedBy is null ? null : date.AddDays(2)
    };

    private static TestIssue Issue(int id, int unit, string severity, DateTime opened, DateTime? resolved) =>
        new(id, 10, "t", "Test", severity, null, null, opened, resolved, null, null, unit);

    /// <summary>
    /// Six units: 1 tested twice in 2025 (one failing), 2 never tested, 3 retired mid-2025, 4 retired in 2024 (left out),
    /// 5 retired in 2026 (in service at the end of 2025, overdue then), 6 out of service with an unsigned 2025 test.
    /// </summary>
    internal static AnnualSummaryInput Fixture()
    {
        var units = new List<Units>
        {
            Unit(1, "Ysio"), Unit(2, "Somatom"), Unit(3, "Old room", UnitServiceStatus.Retired, new DateTime(2025, 6, 30)),
            Unit(4, "Older room", UnitServiceStatus.Retired, new DateTime(2024, 1, 1)),
            Unit(5, "Later room", UnitServiceStatus.Retired, new DateTime(2026, 3, 1)), Unit(6, "Broken", UnitServiceStatus.OutOfService)
        };
        var sessions = new List<TestSession>
        {
            Session(101, 1, new DateTime(2025, 1, 5)),
            Session(102, 1, new DateTime(2025, 3, 10), TestStatus.Fail),
            Session(103, 1, new DateTime(2026, 2, 1)),                                              // after the period
            Session(104, 1, new DateTime(2025, 7, 1), status: TestSession.Draft),                   // a draft never counts
            Session(105, 3, new DateTime(2024, 5, 1)),
            Session(106, 5, new DateTime(2024, 12, 1)),
            Session(107, 6, new DateTime(2025, 11, 20), signedBy: null),
            Session(108, 4, new DateTime(2025, 2, 1))                                               // a unit left out
        };
        var counts = new Dictionary<int, SessionResultCount>
        {
            [101] = new(10, 10, []), [102] = new(8, 10, ["kVp accuracy", "HVL"]), [107] = new(5, 5, [])
        };
        var issues = new List<TestIssue>
        {
            Issue(1, 1, TestIssues.Critical, new DateTime(2025, 3, 10), null),
            Issue(2, 1, TestIssues.Major, new DateTime(2025, 3, 10), new DateTime(2026, 1, 10)),   // resolved after the period: open then
            Issue(3, 1, TestIssues.Minor, new DateTime(2025, 3, 10), new DateTime(2025, 5, 1)),
            Issue(4, 1, TestIssues.Major, new DateTime(2026, 1, 2), null),                         // opened after the period
            Issue(5, 4, TestIssues.Critical, new DateTime(2025, 2, 1), null)                       // a unit left out
        };
        return new AnnualSummaryInput(new Sites { SiteID = 1, Name = "Prov Test" }, Year2025, units, sessions, counts, issues,
            new Dictionary<string, int>(), Today);
    }

    [Fact]
    public void The_units_are_the_active_ones_and_those_retired_in_the_period_each_as_it_stood_at_the_end()
    {
        var summary = AnnualSiteSummaryData.Build(Fixture());

        Assert.Equal(new[] { 1, 2, 3, 5, 6 }, summary.Units.Select(r => r.Unit.id!.Value).Order());
        var tested = summary.Units.Single(r => r.Unit.id == 1);
        Assert.Equal(new DateTime(2025, 3, 10), tested.LastTestDate);
        Assert.Equal("Fail · 2 of 10 failed", tested.LastResult);
        Assert.Equal("Dr A", tested.SignedBy);
        Assert.Equal(2, tested.OpenFollowUps);
        Assert.Equal(new DateTime(2026, 3, 10), tested.NextDue);
        Assert.Equal("Up to date", tested.Status);
        Assert.Equal(Modalities.XRayRoom, tested.Modality);
        Assert.Equal("Siemens Ysio", tested.MakeModel);

        var never = summary.Units.Single(r => r.Unit.id == 2);
        Assert.Equal(AnnualSiteSummaryData.NotTested, never.LastResult);
        Assert.Equal("Never tested", never.Status);

        var retired = summary.Units.Single(r => r.Unit.id == 3);
        Assert.True(retired.RetiredInPeriod);
        Assert.Equal("Retired 2025-06-30", retired.Status);
        Assert.Null(retired.NextDue);

        var retiredLater = summary.Units.Single(r => r.Unit.id == 5);
        Assert.False(retiredLater.RetiredInPeriod);
        Assert.Equal("30 days overdue", retiredLater.Status);

        var broken = summary.Units.Single(r => r.Unit.id == 6);
        Assert.Equal(UnitServiceStatus.OutOfService, broken.Status);
        Assert.Equal(AnnualSiteSummaryData.NotSigned, broken.SignedBy);
    }

    [Fact]
    public void The_summary_block_counts_tests_due_states_failures_and_open_follow_ups_by_severity()
    {
        var counts = AnnualSiteSummaryData.Build(Fixture()).Counts;

        Assert.Equal(5, counts.Units);
        Assert.Equal(2, counts.Tested);           // units 1 and 6
        Assert.Equal(0, counts.DueSoon);
        Assert.Equal(2, counts.Overdue);          // never tested (2) and overdue (5); retired and out-of-service units are not due
        Assert.Equal(2, counts.FailedTests);
        Assert.Equal(1, counts.SessionsWithFailures);
        Assert.Equal(new[] { (TestIssues.Critical, 1), (TestIssues.Major, 1), (TestIssues.Minor, 0) }, counts.OpenBySeverity);
        Assert.Equal(2, counts.OpenFollowUps);
    }

    [Fact]
    public void The_session_list_is_the_periods_completed_tests_oldest_first()
    {
        var sessions = AnnualSiteSummaryData.Build(Fixture()).Sessions;

        Assert.Equal(new[] { new DateTime(2025, 1, 5), new DateTime(2025, 3, 10), new DateTime(2025, 11, 20) }, sessions.Select(s => s.TestDate));
        Assert.Equal("Dr A 2025-03-12", sessions[1].Signed);
        Assert.Equal(AnnualSiteSummaryData.NotSigned, sessions[2].Signed);
        Assert.Equal("Siemens Broken", sessions[2].Unit);
    }

    [Fact]
    public void The_period_list_starts_with_the_last_twelve_months_then_calendar_years()
    {
        var choices = AnnualPeriod.Choices(Today);

        Assert.Equal(1 + AnnualPeriod.YearsListed, choices.Count);
        Assert.Equal(new AnnualPeriod(new DateTime(2025, 12, 9), Today, "Last 12 months"), choices[0]);
        Assert.Equal(new AnnualPeriod(new DateTime(2026, 1, 1), Today, "2026 (to date)"), choices[1]);
        Assert.Equal(new AnnualPeriod(new DateTime(2025, 1, 1), new DateTime(2025, 12, 31), "2025"), choices[2]);
        Assert.Equal("2025", choices[2].FileLabel);
        Assert.Equal("2025-12-09 to 2026-12-08", choices[0].FileLabel);
        Assert.Equal("Prov Test_Annual Summary_2025.pdf", AnnualSiteSummaryService.DefaultFileName(new Sites { Name = "Prov Test" }, choices[2]));
    }

    [Fact]
    public void The_pdf_renders_with_the_site_units_and_sessions()
    {
        var pdf = AnnualSiteSummaryService.GeneratePdf(AnnualSiteSummaryData.Build(Fixture()));

        Assert.NotEmpty(pdf);
        var pages = PdfText.PageTexts(pdf);
        Assert.True(pages.Count >= 1);
        var text = string.Join("\n", pages);
        foreach (var expected in new[] { "Prov Test", "Siemens Ysio", "Retired 2025-06-30", "Fail · 2 of 10 failed", "Critical 1" })
            Assert.Contains(expected, text);
    }

    [Fact]
    public void A_site_with_nothing_still_renders()
    {
        var empty = AnnualSiteSummaryData.Build(Fixture() with { Units = [], Sessions = [], FollowUps = [] });

        Assert.Empty(empty.Units);
        Assert.Contains("No units at this site", string.Join("\n", PdfText.PageTexts(AnnualSiteSummaryService.GeneratePdf(empty))));
    }
}
