using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.05 usage statistics and SUI.06 the limit check against each unit's latest result.</summary>
public class TestUsageTests
{
    private static TestHistoryRow Row(int unit, int day, string status, double? value) => new(unit, unit * 100 + day, new DateTime(2026, 1, day), status, value);

    [Fact]
    public void Stats_count_runs_not_performed_and_fails()
    {
        var history = new[] { Row(1, 1, TestStatus.Pass, 1), Row(1, 2, TestStatus.Fail, 9), Row(2, 1, TestStatus.NotPerformed, null), Row(3, 1, TestStatus.Pass, 2) };
        var stats = TestUsage.Stats(history, 12);
        Assert.Equal((4, 1, 1, 3), (stats.Runs, stats.NotPerformed, stats.Failed, stats.Units));
        Assert.Equal("Run 4 times on 3 units · Not performed 1 (25 %) · Failed 1 (25 %) · group median 12 min", stats.Text);
        Assert.Equal("Not run yet on a completed test.", TestUsage.Stats([], null).Text);
    }

    [Fact]
    public void The_limit_check_uses_each_units_latest_result_and_flags_too_many_or_none()
    {
        var history = Enumerable.Range(1, 10).Select(u => Row(u, 2, TestStatus.Pass, u)).Append(Row(10, 1, TestStatus.Pass, 0)).ToList();

        var tight = TestUsage.CheckLimits(history, null, 7)!;
        Assert.Equal((10, 3), (tight.Units, tight.Failing));
        Assert.True(tight.IsSuspicious);
        Assert.Contains("more than 10 %", tight.Text, StringComparison.Ordinal);

        var exclusive = TestUsage.CheckLimits(history, null, 10, maxExclusive: true)!;
        Assert.Equal(1, exclusive.Failing);
        Assert.False(exclusive.IsSuspicious);

        Assert.True(TestUsage.CheckLimits(history, 0, 100)!.IsSuspicious);
        Assert.Null(TestUsage.CheckLimits(history, null, null));
        Assert.Null(TestUsage.Literal("{kv_tol}"));
        Assert.Equal(5, TestUsage.Literal(" 5 "));
    }
}
