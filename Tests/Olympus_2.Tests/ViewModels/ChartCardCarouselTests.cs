using Olympus_2.Models;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Dashboard's chart carousel (one chart at a time, moving on by itself) and the charts' nice value axis.</summary>
public class ChartCardCarouselTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(7, 8)]
    [InlineData(9, 10)]
    [InlineData(11, 12)]
    [InlineData(12, 12)]
    [InlineData(13, 15)]
    [InlineData(17, 20)]
    [InlineData(21, 25)]
    [InlineData(45, 50)]
    [InlineData(130, 150)]
    [InlineData(1001, 1200)]
    [InlineData(0.4, 0.4)]
    public void The_axis_top_is_the_nice_number_at_or_just_above_the_largest_value(double dataMax, double top) =>
        Assert.Equal(top, NiceAxis.Max(dataMax), 9);

    [Fact]
    public void The_longest_bar_fills_at_least_three_quarters_of_the_plot()
    {
        for (var max = 1; max <= 5000; max++)
            Assert.InRange(max / NiceAxis.Max(max), 0.75, 1.0);
    }

    [Theory]
    [InlineData(12, new double[] { 0, 3, 6, 9, 12 })]
    [InlineData(8, new double[] { 0, 2, 4, 6, 8 })]
    [InlineData(3, new double[] { 0, 1, 2, 3 })]
    [InlineData(2, new double[] { 0, 1, 2 })]
    [InlineData(1, new double[] { 0, 1 })]
    [InlineData(150, new double[] { 0, 30, 60, 90, 120, 150 })]
    public void The_axis_ticks_are_whole_equal_steps_from_zero(double max, double[] ticks) =>
        Assert.Equal(ticks, NiceAxis.Ticks(max));

    [Fact]
    public void A_chart_card_puts_its_bars_on_the_nice_axis()
    {
        var chart = new DashboardChart(DashboardCharts.BySite, DashboardChartKind.Rows,
            [new ChartValue("Cedar Ridge", 12), new ChartValue("Summit", 5)], "No units");
        var card = DashboardViewModel.Card(chart);
        Assert.Equal(12, card.AxisMax);
        Assert.All(card.Marks, m => Assert.Equal(12, m.Maximum));
        Assert.True(card.HasRowAxis);
        Assert.Equal(new[] { "0", "3", "6", "9" }, card.AxisSteps);
        Assert.Equal("12", card.AxisTop);
    }

    private static IReadOnlyList<ChartCard> Cards(params string[] titles) =>
        titles.Select(t => new ChartCard(t, "", [], false, "Nothing yet")).ToList();

    [Fact]
    public void It_moves_on_by_itself_round_to_the_first_and_waits_while_held()
    {
        var carousel = new ChartCardCarousel();
        carousel.Load(Cards("A", "B", "C"));
        Assert.True(carousel.IsPlaying);
        Assert.Equal("A", carousel.Current!.Title);
        Assert.Equal("1 of 3", carousel.Position);

        Assert.True(carousel.Tick());
        Assert.Equal("B", carousel.Current!.Title);
        carousel.IsHeld = true;   // the pointer or the focus is on it
        Assert.False(carousel.Tick());
        Assert.Equal("B", carousel.Current!.Title);
        carousel.IsHeld = false;
        carousel.Tick();
        carousel.Tick();
        Assert.Equal("A", carousel.Current!.Title);   // round to the first
        Assert.Equal(new[] { true, false, false }, carousel.Dots.Select(d => d.IsCurrent));
    }

    [Fact]
    public void Picking_a_chart_shows_it_and_stops_the_carousel_until_Play()
    {
        var carousel = new ChartCardCarousel();
        carousel.Load(Cards("A", "B", "C", "D"));

        carousel.PreviousCommand.Execute(null);   // wraps round to the last
        Assert.Equal("D", carousel.Current!.Title);
        Assert.True(carousel.IsPaused);
        Assert.False(carousel.Tick());
        Assert.Equal("D", carousel.Current!.Title);

        carousel.Picked = carousel.Cards[1];   // the drop-down
        Assert.Equal("B", carousel.Current!.Title);
        carousel.GoToCommand.Execute(carousel.Dots[2]);
        Assert.Equal("C", carousel.Current!.Title);
        carousel.NextCommand.Execute(null);
        Assert.Equal("D", carousel.Current!.Title);

        carousel.TogglePlayCommand.Execute(null);   // Play
        Assert.True(carousel.IsPlaying);
        Assert.True(carousel.Tick());
        Assert.Equal("A", carousel.Current!.Title);
    }

    [Fact]
    public void A_refresh_keeps_the_chart_on_screen_and_one_chart_never_moves()
    {
        var carousel = new ChartCardCarousel();
        carousel.Load(Cards("A", "B", "C"));
        carousel.Pick(2);
        carousel.Load(Cards("C", "A"));   // a refresh, or Customise reordered and hid one
        Assert.Equal("C", carousel.Current!.Title);
        Assert.Equal(0, carousel.Index);
        carousel.Load(Cards("A", "B"));   // the chart shown was hidden: the first
        Assert.Equal("A", carousel.Current!.Title);

        carousel.Load(Cards("Only"));
        carousel.IsPaused = false;
        Assert.False(carousel.CanStep);
        Assert.False(carousel.Tick());
        carousel.Load([]);
        Assert.Null(carousel.Current);
        Assert.Equal(string.Empty, carousel.Position);
    }
}
