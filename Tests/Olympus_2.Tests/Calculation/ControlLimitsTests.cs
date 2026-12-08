using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>Control limits of the Performance tab: mean ± 2 SD and ± 3 SD, the flags, the Trending rule and the chart ranges.</summary>
public class ControlLimitsTests
{
    /// <summary>Eight results around 10 (SD about 1), then <paramref name="last"/>.</summary>
    private static double[] Baseline(params double[] last) => new[] { 9.0, 11, 9, 11, 9, 11, 9, 11 }.Concat(last).ToArray();

    [Fact]
    public void Fewer_than_five_results_give_no_band()
    {
        Assert.Null(ControlLimits.Of(new[] { 1.0, 2, 3, 4 }));
        Assert.Equal("Need 5 results for control limits", ControlLimits.NeedMoreText);
    }

    [Fact]
    public void The_band_is_the_mean_and_the_sample_standard_deviation()
    {
        var band = ControlLimits.Of(new[] { 2.0, 4, 4, 4, 5, 5, 7, 9 })!;

        Assert.Equal(5, band.Mean, 10);
        Assert.Equal(Math.Sqrt(32.0 / 7), band.StandardDeviation, 10);   // n - 1
        Assert.Equal(band.Mean + 2 * band.StandardDeviation, band.Upper2, 10);
        Assert.Equal(band.Mean - 3 * band.StandardDeviation, band.Lower3, 10);
        Assert.Equal(8, band.Count);
    }

    [Theory]
    [InlineData(10.0, ControlFlag.None)]
    [InlineData(12.0, ControlFlag.None)]        // exactly 2 SD: not beyond
    [InlineData(12.5, ControlFlag.Beyond2Sd)]
    [InlineData(7.5, ControlFlag.Beyond2Sd)]
    [InlineData(13.0, ControlFlag.Beyond2Sd)]   // exactly 3 SD: beyond 2, not 3
    [InlineData(13.1, ControlFlag.Beyond3Sd)]
    [InlineData(6.0, ControlFlag.Beyond3Sd)]
    public void A_result_is_flagged_beyond_2_or_3_SD(double value, ControlFlag expected)
    {
        Assert.Equal(expected, ControlLimits.FlagOf(new ControlBand(10, 1, 5), value));
    }

    [Fact]
    public void A_band_with_no_spread_flags_nothing()
    {
        var band = ControlLimits.Of(new[] { 3.0, 3, 3, 3, 3 })!;

        Assert.False(band.HasSpread);
        Assert.Equal(ControlFlag.None, ControlLimits.FlagOf(band, 30));
        Assert.False(ControlLimits.IsTrending(new[] { 3.0, 3, 3, 3, 3 }));
    }

    [Fact]
    public void Three_rising_results_beyond_1_SD_above_the_mean_are_trending()
    {
        Assert.True(ControlLimits.IsTrending(Baseline(13, 13.5, 14)));
        Assert.True(ControlLimits.IsTrending(Baseline(7, 6.5, 6)));
    }

    [Fact]
    public void Results_that_do_not_move_further_out_each_time_are_not_trending()
    {
        Assert.False(ControlLimits.IsTrending(Baseline(13, 14, 13.5)));   // turns back
        Assert.False(ControlLimits.IsTrending(Baseline(9, 10, 15)));      // only the last is out
        Assert.False(ControlLimits.IsTrending(Baseline(13, 7, 15)));      // both sides
        Assert.False(ControlLimits.IsTrending(new[] { 1.0, 2, 3, 4 }));                         // too few for a band
    }

    [Fact]
    public void A_range_starts_that_many_years_back_and_All_has_no_start()
    {
        var today = new DateTime(2026, 12, 8, 15, 30, 0);

        Assert.Equal(new DateTime(2024, 12, 8), ControlLimits.StartOf(HistoryRange.TwoYears, today));
        Assert.Equal(new DateTime(2021, 12, 8), ControlLimits.StartOf(HistoryRange.FiveYears, today));
        Assert.Null(ControlLimits.StartOf(HistoryRange.All, today));
        Assert.Equal(new[] { "Last 2 years", "Last 5 years", "All" }, ControlLimits.Ranges.Select(ControlLimits.LabelOf));
    }
}
