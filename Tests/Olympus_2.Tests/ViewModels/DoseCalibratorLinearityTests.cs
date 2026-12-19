using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The dose calibrator linearity worksheet by decay (B5.13): expected activity from a mid-range reference reading, deviation against ±10 %, and the drawer's calculator.</summary>
public class DoseCalibratorLinearityTests
{
    public DoseCalibratorLinearityTests() => TestEnvironment.UseInvariantNumbers();

    private static LinearityReading[] Decaying(double a0, double halfLife, double[] hours, Func<int, double>? error = null) =>
        hours.Select((h, i) => new LinearityReading(h, a0 * Math.Pow(2, -h / halfLife) * (error?.Invoke(i) ?? 1), 0)).ToArray();

    [Fact]
    public void A_source_that_follows_the_decay_law_has_no_deviation_and_the_reference_is_mid_range()
    {
        var result = DoseCalibratorLinearity.Evaluate(Decaying(5000, 6.0067, [0, 6, 12, 24, 48, 72]), 6.0067);
        Assert.True(result.Pass);
        Assert.Equal(0, result.MaxDeviationPercent, 6);
        // net readings 5000 2500 1250 312 19.5 1.2: the median is between 1250 and 312, the nearer one is the reference
        Assert.Contains(result.ReferenceNumber, new[] { 3, 4 });
        Assert.Equal(6, result.Points.Count);
    }

    [Fact]
    public void A_point_off_the_line_shows_its_deviation_and_fails_beyond_the_limit()
    {
        var result = DoseCalibratorLinearity.Evaluate(Decaying(5000, 6.0067, [0, 6, 12, 24, 48], i => i == 4 ? 1.15 : 1), 6.0067, referenceNumber: 2);
        Assert.Equal(2, result.ReferenceNumber);
        Assert.Equal(15, result.Points[^1].DeviationPercent, 6);
        Assert.False(result.Pass);
        Assert.True(DoseCalibratorLinearity.Evaluate(Decaying(5000, 6.0067, [0, 6, 12, 24, 48], i => i == 4 ? 1.15 : 1), 6.0067, 20, 2).Pass);
    }

    [Fact]
    public void A_wrong_half_life_bends_the_line_and_background_is_taken_off()
    {
        var wrong = DoseCalibratorLinearity.Evaluate(Decaying(5000, 6.0067, [0, 6, 12, 24, 48, 72]), 6.5);
        Assert.False(wrong.Pass);
        var withBackground = DoseCalibratorLinearity.Evaluate(Decaying(5000, 6.0067, [0, 6, 12, 24]).Select(r => r with { Reading = r.Reading + 3, Background = 3 }).ToList(), 6.0067);
        Assert.Equal(0, withBackground.MaxDeviationPercent, 6);
    }

    [Fact]
    public void Readings_without_a_net_signal_are_left_out_and_too_few_readings_give_no_points()
    {
        var readings = new List<LinearityReading> { new(0, 100, 2), new(6, 50, 2), new(12, 25, 2), new(100, 2, 2) };
        var result = DoseCalibratorLinearity.Evaluate(readings, 6.0067, tc99m: true);
        Assert.Equal(3, result.Points.Count);
        Assert.Contains(result.Notes, n => n.Contains("Reading 4", StringComparison.Ordinal));
        Assert.Contains(DoseCalibratorLinearity.Mo99Note, result.Notes);
        Assert.Empty(DoseCalibratorLinearity.Evaluate(readings.Take(2).ToList(), 6.0067).Points);
        Assert.Throws<ArgumentOutOfRangeException>(() => DoseCalibratorLinearity.Evaluate(readings, 0));
    }

    [Fact]
    public void Tc_99m_starts_from_6_0067_hours()
    {
        Assert.Equal(6.0067, DoseCalibratorLinearity.DefaultHalfLifeHours("Tc-99m"));
        Assert.NotNull(DoseCalibratorLinearity.DefaultHalfLifeHours("F-18"));
        Assert.Null(DoseCalibratorLinearity.DefaultHalfLifeHours("Nothing-1"));
    }

    [Fact]
    public void The_drawer_calculator_gives_the_deviation_of_each_reading_and_the_count_outside_the_limit()
    {
        var c = PhysicsCalculators.Create().Single(x => x.Name == "Dose calibrator linearity");
        Assert.Contains("Enter at least three", c.Problem);
        double[] hours = [0, 6, 12, 24];
        for (int i = 0; i < hours.Length; i++)
        {
            while (c.Fields.Count <= 5 + i) Assert.Fail("The calculator adds a row when the last one is filled.");
            c.Fields[5 + i].Text = hours[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
            c.Fields[5 + i].SecondText = (i == 3 ? 5000 * Math.Pow(2, -24 / 6.0067) * 1.2 : 5000 * Math.Pow(2, -hours[i] / 6.0067)).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }
        c.Fields[4].Text = "1";
        Assert.Contains(c.Results, r => r.Label == "Largest deviation" && Math.Abs(r.Value - 20) < 0.01);
        Assert.Contains(c.Results, r => r.Label == "Readings outside the limit" && r.Value == 1);
        Assert.Contains(c.Results, r => r.Label == "Reading 1 deviation (reference)" && r.Value == 0);
    }
}
