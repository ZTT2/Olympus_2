using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>B3.21: the crossing date of a drift (inverse regression with Fieller's band) and Student's t it rests on.</summary>
public class TrendCrossingTests
{
    private static readonly DateTime Start = new(2026, 1, 1);

    private static List<DateTime> Days(params double[] days) => days.Select(d => Start.AddDays(d)).ToList();

    [Theory]
    [InlineData(0.975, 1, 12.7062047)]
    [InlineData(0.975, 3, 3.1824463)]
    [InlineData(0.975, 10, 2.2281389)]
    [InlineData(0.95, 20, 1.7247182)]
    [InlineData(0.995, 5, 4.0321430)]
    public void Student_t_quantiles_match_the_tables(double p, double df, double expected) =>
        Assert.Equal(expected, StudentT.Quantile(p, df), 5);

    [Fact]
    public void Student_t_cdf_is_symmetric_and_gives_the_normal_limit()
    {
        Assert.Equal(0.5, StudentT.Cdf(0, 7), 12);
        Assert.Equal(1 - StudentT.Cdf(-1.3, 4), StudentT.Cdf(1.3, 4), 12);
        Assert.Equal(0.975, StudentT.Cdf(1.959964, 1e7), 5);   // the normal limit
        Assert.Equal(0.05, StudentT.TwoSidedP(2.2281389, 10), 6);
    }

    [Fact]
    public void A_perfect_line_crosses_on_one_day_with_no_band()
    {
        var crossing = TrendCrossings.Project(Days(0, 1, 2, 3, 4), [0, 1, 2, 3, 4], 10, up: true);
        Assert.NotNull(crossing);
        Assert.Equal(Start.AddDays(10), crossing.Estimate);
        Assert.Equal(crossing.Estimate, crossing.Early);
        Assert.Equal(crossing.Estimate, crossing.Late);
        Assert.False(crossing.AtLimitNow);
    }

    [Fact]
    public void A_noisy_climb_gets_the_fieller_band()
    {
        // Worked by hand (numpy): slope 0.14571/day, crossing day 61.90, prediction band 55.03 to 70.80 with t(0.975, 3) = 3.1824.
        var crossing = TrendCrossings.Project(Days(0, 7, 14, 21, 28), [1.0, 1.9, 3.2, 3.9, 5.1], 10, up: true);
        Assert.NotNull(crossing);
        Assert.Equal(0.145714, crossing.SlopePerDay, 5);
        Assert.Equal(new DateTime(2026, 3, 3), crossing.Estimate);
        Assert.Equal(new DateTime(2026, 2, 25), crossing.Early);
        Assert.Equal(new DateTime(2026, 3, 12), crossing.Late);
        Assert.Equal("At this rate it reaches the limit 10 HU about 2026-03-03 (approximate 95 % band 2026-02-25 to 2026-03-12).",
            TrendCrossings.Text(crossing, "10 HU"));
    }

    [Fact]
    public void No_date_when_the_slope_is_not_significant_moves_away_or_lies_too_far_ahead()
    {
        Assert.Null(TrendCrossings.Project(Days(0, 1, 2, 3, 4), [1, 3, 0, 4, 1.5], 10, up: true));   // too uneven
        Assert.Null(TrendCrossings.Project(Days(0, 1, 2, 3, 4), [4, 3, 2, 1, 0], 10, up: true));      // moving away
        Assert.Null(TrendCrossings.Project(Days(0, 1, 2, 3, 4), [0, 0.1, 0.2, 0.3, 0.4], 10, up: true)); // day 100, past the horizon
        Assert.Null(TrendCrossings.Project(Days(0, 1, 2), [0, 1, 2], 10, up: true));                   // too few values
    }

    [Fact]
    public void A_falling_series_crosses_its_lower_limit()
    {
        var crossing = TrendCrossings.Project(Days(0, 1, 2, 3, 4), [5, 4.1, 2.9, 2.1, 1.0], -2, up: false);
        Assert.NotNull(crossing);
        Assert.True(crossing.SlopePerDay < 0);
        Assert.InRange((crossing.Estimate - Start).TotalDays, 6, 8);
        Assert.True(crossing.Early <= crossing.Estimate && crossing.Estimate <= crossing.Late);
    }

    [Fact]
    public void The_qc_drift_warning_says_when_the_limit_is_reached()
    {
        var day0 = new DateTime(2026, 11, 2);
        var records = new[] { 0, 0.2, -0.1, 0.1, 0, 1.0, 1.5, 2.0, 2.6, 3.1 }
            .Select((v, i) => new QcRecord(i + 1, 1, 1, day0.AddDays(i), null, v, QualityControl.Pass, null)).ToList();
        var check = new QcCheck { Id = 1, UnitId = 1, Name = "Water CT number", LowLimit = -4, HighLimit = 4, Units = "HU" };
        var warning = QcDrift.Detect(check, records);
        Assert.NotNull(warning);
        Assert.True(warning.HasCrossing);
        Assert.StartsWith("At this rate it reaches the limit 4 HU about 2026-11-1", warning.CrossingText);
    }

    [Fact]
    public void Test_card_words_add_the_crossing_when_dates_are_known()
    {
        var values = new double[] { 2, 3, 4.1, 4.9, 6.0 };
        var dates = Enumerable.Range(0, 5).Select(i => Start.AddYears(i)).ToList();
        Assert.Equal("Trending up", ResultHistory.Words(values, null, 10));
        Assert.StartsWith("Trending up, limit about 20", ResultHistory.Words(values, null, 10, dates));
    }

    [Fact]
    public void The_last_twelve_values_are_fitted_not_only_the_drifts_run()
    {
        var days = Enumerable.Range(0, 15).Select(i => (double)(7 * i)).ToArray();
        var values = days.Select(d => 1 + 0.02 * d + (d % 14 == 0 ? 0.1 : -0.1)).ToArray();
        var crossing = TrendCrossings.Project(Days(days), values, 4, up: true);

        Assert.NotNull(crossing);
        Assert.Equal(TrendCrossings.FitWindow, crossing.Points);
    }
}
