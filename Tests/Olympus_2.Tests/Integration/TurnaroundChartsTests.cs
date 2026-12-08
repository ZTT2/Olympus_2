using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>The Dashboard's report turnaround charts: median days from the test date to signed, sent and acknowledged.</summary>
public class TurnaroundChartsTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    private static TurnaroundRow Row(DateTime test, int? signed, int? sent = null, int? acknowledged = null, string? physicist = "A",
        string? site = "Site 1") =>
        new(test, signed is { } s ? test.AddDays(s) : null, sent is { } t ? test.AddDays(t) : null,
            acknowledged is { } a ? test.AddDays(a) : null, physicist, site);

    [Theory]
    [InlineData(new int[0], null)]
    [InlineData(new[] { 5 }, 5.0)]
    [InlineData(new[] { 9, 1, 4 }, 4.0)]
    [InlineData(new[] { 1, 2, 4, 10 }, 3.0)]
    [InlineData(new[] { 1, 2 }, 1.5)]
    public void The_median_is_the_middle_value_or_the_mean_of_the_two_middle_values(int[] values, double? expected) =>
        Assert.Equal(expected, DashboardCharts.Median(values.Select(v => (int?)v).Append(null)));

    [Fact]
    public void Turnaround_per_month_has_a_line_per_measure_with_a_gap_in_months_without_tests()
    {
        var rows = new[]
        {
            Row(new DateTime(2026, 12, 1), signed: 2, sent: 4, acknowledged: 10),
            Row(new DateTime(2026, 12, 3), signed: 4, sent: 8),                        // not acknowledged yet
            Row(new DateTime(2026, 10, 5), signed: 1, sent: 1, acknowledged: 3),
            Row(new DateTime(2025, 11, 30), signed: 50, sent: 50, acknowledged: 50),   // before the twelve months
        };

        var chart = DashboardCharts.Turnaround(rows, Today);

        Assert.Equal(DashboardCharts.TurnaroundPerMonth, chart.Title);
        Assert.Equal(DashboardChartKind.Line, chart.Kind);
        Assert.Equal(DashboardCharts.Months, chart.Values.Count);
        Assert.True(chart.HasData);
        var lines = chart.Lines!;
        Assert.Equal(DashboardCharts.TurnaroundLines, lines.Select(l => l.Name));
        Assert.Equal(3.0, lines[0].Values[^1]);       // December: signed after 2 and 4 days
        Assert.Equal(6.0, lines[1].Values[^1]);       // sent after 4 and 8
        Assert.Equal(10.0, lines[2].Values[^1]);      // only the acknowledged one
        Assert.Equal(1.0, lines[0].Values[^3]);       // October
        Assert.Null(lines[0].Values[^2]);             // November: no tests, a gap
        Assert.Equal(new int?[] { 2, 4, 7 }, lines.Select(l => l.Overall));   // medians of (1, 2, 4), (1, 4, 8), (3, 10) rounded
    }

    [Fact]
    public void Turnaround_per_month_is_empty_without_signed_tests()
    {
        var chart = DashboardCharts.Turnaround(Array.Empty<TurnaroundRow>(), Today);

        Assert.False(chart.HasData);
        Assert.All(chart.Lines!, l => Assert.Null(l.Overall));
    }

    [Fact]
    public void Days_to_report_sent_by_physicist_lists_the_slowest_first_and_counts_only_sent_reports()
    {
        var test = new DateTime(2026, 6, 1);
        var rows = new[]
        {
            Row(test, 1, sent: 2, physicist: "Fast"), Row(test, 1, sent: 4, physicist: "Fast"),
            Row(test, 1, sent: 20, physicist: "Slow"),
            Row(test, 1, sent: 0, physicist: "Same day"),
            Row(test, 1, sent: null, physicist: "Unsent"),          // no report sent: left out
            Row(test, 1, sent: 6, physicist: null),
        };

        var chart = DashboardCharts.TurnaroundPhysicists(rows);

        Assert.Equal(DashboardChartKind.Rows, chart.Kind);
        Assert.Equal(new[] { new ChartValue("Slow", 20), new ChartValue("Not recorded", 6), new ChartValue("Fast", 3), new ChartValue("Same day", 0) },
            chart.Values);
        Assert.True(chart.HasData);
    }

    [Fact]
    public void Days_to_report_sent_by_site_folds_the_fastest_sites_into_Other_with_their_pooled_median()
    {
        var test = new DateTime(2026, 6, 1);
        var rows = Enumerable.Range(1, DashboardCharts.MaxRows + 2)
            .Select(i => Row(test, 1, sent: i * 10, site: $"Site {i:00}"))
            .Append(Row(test, 1, sent: 1, site: "Site 01"))
            .ToList();

        var chart = DashboardCharts.TurnaroundSites(rows);

        Assert.Equal(DashboardCharts.MaxRows, chart.Values.Count);
        Assert.Equal(new ChartValue("Site 12", 120), chart.Values[0]);
        Assert.Equal("Other", chart.Values[^1].Name);
        Assert.Equal(new ChartValue("Site 04", 40), chart.Values[^2]);
        Assert.Equal(15, chart.Values[^1].Count);   // Sites 03, 02 and 01 pooled: 30, 20, 10 and 1
    }

    [Fact]
    public void A_chart_of_same_day_reports_still_has_data()
    {
        var chart = DashboardCharts.TurnaroundSites(new[] { Row(new DateTime(2026, 6, 1), 0, sent: 0) });

        Assert.True(chart.HasData);
        Assert.Equal(new[] { new ChartValue("Site 1", 0) }, chart.Values);
        Assert.False(DashboardCharts.TurnaroundSites(Array.Empty<TurnaroundRow>()).HasData);
    }

    [AvaloniaFact]
    public void Load_reads_signed_tests_and_their_report_deliveries_and_the_carousel_draws_three_lines()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Turnaround Hospital", "SN-T");
        var today = DateTime.Today;
        var signed = TestingTestData.CompleteSession(unit, today.AddDays(-10)).Id!.Value;
        TestManager.Sign(signed, "Tester", "PhD", today.AddDays(-8));
        ReportDeliveries.MarkSent(signed, today.AddDays(-6));
        ReportDeliveries.MarkAcknowledged(signed, today.AddDays(-1));
        TestingTestData.CompleteSession(unit, today.AddDays(-5));                         // not signed: left out

        var charts = DashboardCharts.Load(new[] { unit }, new[] { site }, today);

        var perMonth = charts.Single(c => c.Title == DashboardCharts.TurnaroundPerMonth);
        Assert.Equal(new int?[] { 2, 4, 9 }, perMonth.Lines!.Select(l => l.Overall));
        Assert.Equal(new[] { new ChartValue("Tester", 4) }, charts.Single(c => c.Title == DashboardCharts.TurnaroundByPhysicist).Values);
        Assert.Equal(new[] { new ChartValue("Turnaround Hospital", 4) }, charts.Single(c => c.Title == DashboardCharts.TurnaroundBySite).Values);

        var carousel = new ChartCarousel();
        carousel.Load(charts);
        carousel.GoToCommand.Execute(charts.ToList().FindIndex(c => c.Title == DashboardCharts.TurnaroundPerMonth));
        Assert.True(carousel.IsAxes);
        Assert.True(carousel.HasLineLegend);
        Assert.Equal(3, carousel.Series.Length);
        Assert.Equal(new[] { "2 d", "4 d", "9 d" }, carousel.Legend.Select(s => s.CountText));

        carousel.GoToCommand.Execute(charts.ToList().FindIndex(c => c.Title == DashboardCharts.TurnaroundBySite));
        Assert.False(carousel.HasLineLegend);
    }
}
