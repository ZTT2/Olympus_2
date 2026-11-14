using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Calculation;

/// <summary>The QC trend chart's maths (pure): which values are plotted, the value range and where everything is drawn.</summary>
public class QcTrendTests
{
    private static readonly DateTime Start = new(2026, 10, 1);

    private static QcRecord Rec(int day, double? value, string status = QualityControl.Pass) =>
        new(day + 1, 1, 7, Start.AddDays(day), "Tech", value, status, null);

    [Fact]
    public void The_chart_plots_the_last_30_values_oldest_first_and_skips_records_without_one()
    {
        var records = Enumerable.Range(0, 40).Select(d => Rec(d, d % 5 == 0 ? null : d)).Reverse().ToList();

        var points = QcTrend.Points(records);

        Assert.Equal(QcTrend.MaxPoints, points.Count);
        Assert.All(points, p => Assert.NotNull(p.Value));
        Assert.Equal(points.OrderBy(p => p.Performed).Select(p => p.Id), points.Select(p => p.Id));
        Assert.Equal(Start.AddDays(39), points[^1].Performed);
    }

    [Fact]
    public void The_range_takes_in_both_limits_and_is_padded()
    {
        var scale = QcTrend.Scale(new[] { Rec(0, 1), Rec(1, 2) }, -7, 7)!;

        Assert.Equal(new[] { -7d, 0d, 7d }, scale.Ticks);
        Assert.True(scale.Min < -7 && scale.Max > 7);
        Assert.Equal(-7 - 14 * QcTrend.Padding, scale.Min, 6);
        Assert.Equal(0, scale.Decimals);
    }

    [Fact]
    public void Equal_values_get_a_range_of_two_and_one_decimal_and_no_values_no_scale()
    {
        TestEnvironment.UseInvariantNumbers();
        var scale = QcTrend.Scale(new[] { Rec(0, 5), Rec(1, 5) }, null, null)!;

        Assert.Equal(new[] { 4d, 5d, 6d }, scale.Ticks);
        Assert.Equal(1, scale.Decimals);
        Assert.Equal("4.0", scale.Format(4));
        Assert.Null(QcTrend.Scale(Array.Empty<QcRecord>(), 1, 2));
    }

    [Fact]
    public void Layout_puts_dates_across_values_up_limits_as_lines_and_marks_the_selected_day()
    {
        TestEnvironment.UseInvariantNumbers();
        var points = QcTrend.Points(new[] { Rec(0, 1), Rec(5, 3, QualityControl.Fail), Rec(10, 2) });
        var scale = QcTrend.Scale(points, 1, 2.5)!;
        var area = new QcTrendArea(10, 0, 110, 100);

        var layout = QcTrend.Layout(points, scale, 1, 2.5, Start.AddDays(5), area);

        Assert.Equal(new[] { 10d, 60d, 110d }, layout.Points.Select(p => p.X));   // x follows the date
        Assert.True(layout.Points[1].Y < layout.Points[2].Y && layout.Points[2].Y < layout.Points[0].Y);   // higher value, higher up
        Assert.Equal(new[] { false, true, false }, layout.Points.Select(p => p.IsFail));
        Assert.Equal(new[] { "Upper limit 2.5", "Lower limit 1" }, layout.Limits.Select(l => l.Label));
        Assert.Equal(layout.Limits[0].Y, layout.BandTop);
        Assert.Equal(layout.Limits[1].Y, layout.BandBottom);
        Assert.True(layout.BandTop < layout.BandBottom);
        Assert.Equal(60d, layout.SelectedX);
        Assert.Equal("2026-10-01", layout.FirstDayText);
        Assert.Equal("2026-10-11", layout.LastDayText);
        Assert.All(layout.Points, p => Assert.InRange(p.Y, area.Top, area.Bottom));

        Assert.Null(QcTrend.Layout(points, scale, 1, 2.5, Start.AddDays(30), area).SelectedX);   // outside the plotted dates
        var oneLimit = QcTrend.Layout(points, QcTrend.Scale(points, null, 2.5)!, null, 2.5, null, area);
        Assert.Single(oneLimit.Limits);
        Assert.Null(oneLimit.BandTop);
    }
}
