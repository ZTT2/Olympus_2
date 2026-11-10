using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.Suites;

/// <summary>Recorded results in statistics (left out of pass rates, kept in averages) and previous-id joins.</summary>
public class RecordedStatisticsTests
{
    private static ResultPoint P(string id, string status, double? value, int unit = 1, int session = 1, int month = 1) =>
        new(unit, session, new DateTime(2026, month, 1), id, id.ToUpperInvariant(), null, "value", value, null, 1, status, null, null);

    private static ResolvedSuite Renamed() => new()
    {
        Tests = new[]
        {
            new ResolvedTest(new SuiteTest { Id = "kvpAccuracy", PreviousIds = new List<string> { "kvp" } }, ResolvedOrigin.Base)
        }
    };

    [Fact]
    public void Pass_rate_leaves_recorded_out_of_numerator_and_denominator()
    {
        var points = new[]
        {
            P("x", TestStatus.Pass, 1), P("x", TestStatus.Fail, 2), P("x", TestStatus.Recorded, 3), P("x", TestStatus.Recorded, 4)
        };

        Assert.Equal(0.5, TestStatistics.PassRate(points)!.Value, 6);
        var average = TestStatistics.Summarize(points).Single();
        Assert.Equal(0.5, average.PassRate!.Value, 6);
        Assert.Equal(4, average.Results);
    }

    [Fact]
    public void All_recorded_has_no_pass_rate_rather_than_zero_percent()
    {
        var points = new[] { P("x", TestStatus.Recorded, 1), P("x", TestStatus.Recorded, 2) };

        Assert.Null(TestStatistics.PassRate(points));
        var average = TestStatistics.Summarize(points).Single();
        Assert.Null(average.PassRate);
        Assert.False(average.HasPassRate);
        Assert.Equal("—", average.PassRateText);
        Assert.Null(PerformanceAverages.Summarize("CT", "GE", "R", 1, 1, points).OverallPassRate);
    }

    [Fact]
    public void Averages_include_recorded_values()
    {
        var points = new[] { P("x", TestStatus.Pass, 2), P("x", TestStatus.Recorded, 4), P("x", TestStatus.Recorded, 6) };

        var average = TestStatistics.Summarize(points).Single();
        Assert.Equal(4, average.Mean!.Value, 6);
        Assert.Equal(2, average.Min);
        Assert.Equal(6, average.Max);
        Assert.Single(TestStatistics.ByYear(points, "x"));
        Assert.Equal(4, TestStatistics.ByYear(points, "x").Single().Mean, 6);
        Assert.Equal(4, PerformanceAverages.Summarize("CT", "GE", "R", 1, 1, points).Headline!.Mean!.Value, 6);
    }

    [Fact]
    public void A_recorded_result_opens_no_follow_up()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 2));
        session.Results[0].Status = TestStatus.Recorded;
        Assert.DoesNotContain(session.Results, r => r.Status == TestStatus.Fail);

        var opened = TestIssues.OpenForFailures(session, new DateTime(2026, 2, 2, 12, 0, 0, DateTimeKind.Utc));

        Assert.Equal(0, opened);
        Assert.DoesNotContain(TestIssues.Get(includeResolved: true), i => i.SessionId == session.Id);
    }

    [Fact]
    public void Results_under_a_previous_id_join_the_renamed_test()
    {
        var points = new[]
        {
            P("kvp", TestStatus.Pass, 10, session: 1, month: 1),
            P("kvpAccuracy", TestStatus.Pass, 20, session: 2, month: 2),
            P("kvpAccuracy", TestStatus.Recorded, 30, session: 3, month: 3)
        };

        Assert.Equal(2, TestStatistics.Summarize(points).Count);

        var joined = TestStatistics.Summarize(points, Renamed()).Single();
        Assert.Equal("kvpAccuracy", joined.TestId);
        Assert.Equal(3, joined.Results);
        Assert.Equal(20, joined.Mean!.Value, 6);

        var viaFunc = TestStatistics.Summarize(points, Renamed().IdsOf).Single();
        Assert.Equal(3, viaFunc.Results);
        Assert.Equal(20, TestStatistics.ByYear(points, "kvpAccuracy", Renamed()).Single().Mean, 6);
        Assert.Equal(20, PerformanceAverages.Summarize("CT", "GE", "R", 1, 1, points, Renamed().IdsOf).Headline!.Mean!.Value, 6);
    }

    [Fact]
    public void A_retired_id_outside_every_previous_id_set_stays_separate()
    {
        var points = new[]
        {
            P("kvp", TestStatus.Pass, 10), P("kvpAccuracy", TestStatus.Pass, 20), P("oldGone", TestStatus.Pass, 99)
        };

        var averages = TestStatistics.Summarize(points, Renamed());

        Assert.Equal(2, averages.Count);
        Assert.Equal(2, averages.Single(a => a.TestId == "kvpAccuracy").Results);
        Assert.Equal(1, averages.Single(a => a.TestId == "oldGone").Results);
        Assert.Equal(99, averages.Single(a => a.TestId == "oldGone").Mean!.Value, 6);
    }
}
