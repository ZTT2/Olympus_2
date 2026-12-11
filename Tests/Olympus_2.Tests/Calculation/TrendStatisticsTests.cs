using System;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Tests.Calculation;

/// <summary>Shared blocks #6 (trend statistics) and #7 (heat-map content and scale).</summary>
public class TrendStatisticsTests
{
    [Fact]
    public void Drift_finds_a_run_on_one_side_and_a_climb_toward_a_limit()
    {
        var run = TrendStatistics.Drift([0, 0.2, -0.1, 0.1, 0, 1, 1.5, 2, 2.6, 3.1], -4, 4);
        Assert.NotNull(run);
        Assert.True(run.Up);
        Assert.Equal(TrendDriftKind.RunMoving, run.Kind);
        Assert.Equal(4, run.Limit);

        var oneSide = TrendStatistics.Drift([0, 0.2, -0.1, 0.1, 0, -1, -0.5, -0.9, -0.6, -0.8], null, null);
        Assert.Equal(TrendDriftKind.RunOneSide, oneSide!.Kind);
        Assert.False(oneSide.Up);

        Assert.Equal(TrendDriftKind.TowardLimit, TrendStatistics.Drift([0.5, 1, 1.6, 2.2, 3], -4, 4)!.Kind);
        Assert.Null(TrendStatistics.Drift([0.5, 1, 1.6, 2.2, 3], -4, 4, lastFailed: true));
        Assert.Null(TrendStatistics.Drift([1, 2, 3], -4, 4));
    }

    [Fact]
    public void Spread_recent_z_and_outliers()
    {
        var s = TrendStatistics.Spread([1.0, -1.0, 1.0, -1.0])!;
        Assert.Equal(0, s.Mean, 9);
        Assert.Equal(-s.High(), s.Low(), 9);
        Assert.Null(TrendStatistics.Spread([1.0]));

        Assert.Null(TrendStatistics.RecentZ([1, 2, 3]));
        var z = TrendStatistics.RecentZ([0, 1, 0, 1, 0, 1, 5, 5, 5])!.Value;
        Assert.True(z > 2);

        var outliers = TrendStatistics.Outliers(new System.Collections.Generic.Dictionary<int, System.Collections.Generic.IReadOnlyList<double>>
        {
            [1] = new[] { 0.1, 0.2, -0.1 }, [2] = new[] { -0.2, 0.1, 0.0 }, [3] = new[] { 3.0, 3.2, 2.9 },
        });
        Assert.Equal(new[] { 3 }, outliers);
    }

    [Fact]
    public void Limit_periods_walk_back_through_the_changes()
    {
        var at = new DateTime(2026, 11, 10);
        var periods = TrendStatistics.LimitPeriods(-5, 5, [new LimitChange(at, true, -7), new LimitChange(at, false, 7)]);
        Assert.Equal(2, periods.Count);
        Assert.Equal(new LimitPeriod(null, at, -7, 7), periods[0]);
        Assert.Equal(new LimitPeriod(at, null, -5, 5), periods[1]);
        Assert.Single(TrendStatistics.LimitPeriods(1, 2, []));
    }

    [Fact]
    public void Heat_map_places_cells_and_the_scale_tones_them()
    {
        var data = HeatMapData.From([("Noise", "CT 2", new HeatMapCell(0.5, "0.5")), ("CT number", "CT 1", new HeatMapCell(-2.5, "-2.5"))]);
        Assert.Equal(new[] { "CT number", "Noise" }, data.Rows);
        Assert.Equal(new[] { "CT 1", "CT 2" }, data.Columns);
        Assert.Equal(-2.5, data.At(0, 0)!.Value);
        Assert.Null(data.At(0, 1));
        Assert.Null(data.At(5, 5));

        var z = HeatMapScale.ZScore;
        Assert.Equal(HeatTone.Ok, z.ToneOf(0.5));
        Assert.Equal(HeatTone.Warn, z.ToneOf(-1.5));
        Assert.Equal(HeatTone.Bad, z.ToneOf(-2.5));
        Assert.Equal(HeatTone.None, z.ToneOf(null));
        Assert.Equal(1, z.Strength(9));
        Assert.Equal(HeatTone.Bad, HeatMapScale.Counts(3).ToneOf(4));
    }
}
