using Olympus_2.Data;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// Branches of <see cref="ShieldingVerificationCalculator"/> that need unusual readings: negative readings, a
/// shielded reading above the open one, a shielded distance of zero and a point whose barrier is missing
/// (OLY-78 audit H8). The Cs-137 anchors are the ones in <see cref="VerificationCalculatorTests"/>.
/// </summary>
public class VerificationCalculatorBranchTests
{
    private static ShieldingVerification CheckSource(double? background = null) => new()
    {
        DesignId = 1, UnitId = 1, Date = new DateTime(2026, 11, 7), Method = VerificationMethods.CheckSource,
        SourceNuclide = "Cs-137", ReadingUnit = ReadingUnits.MicroGrayPerHour,
        DetectionMode = ReadingUnits.ModeFor(ReadingUnits.MicroGrayPerHour), Background = background
    };

    private static ShieldingVerificationBarrier Barrier(string key = "w1") =>
        new() { BarrierKey = key, BarrierName = key, Material = "Lead", SpecifiedThickness = "1/16 in Pb" };

    private static ShieldingVerificationPoint Point(double? open, double? shielded, string key = "w1") =>
        new() { BarrierKey = key, OpenReading = open, ShieldedReading = shielded };

    private static PointEvaluation Eval(ShieldingVerification v, ShieldingVerificationBarrier b, ShieldingVerificationPoint p)
    {
        var energy = ShieldingVerificationCalculator.EnergyFor(v, out var problem);
        return ShieldingVerificationCalculator.EvaluatePoint(v, b, p, energy, problem);
    }

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(10, -0.5)]
    [InlineData(-1, -1)]
    public void A_negative_reading_is_incomplete_and_gives_no_transmission(double open, double shielded)
    {
        var e = Eval(CheckSource(), Barrier(), Point(open, shielded));

        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Equal("Readings can't be negative.", e.Reason);
        Assert.Null(e.Transmission);
        Assert.Null(e.InferredLeadEquivalent);
    }

    [Fact]
    public void A_missing_reading_is_incomplete()
    {
        Assert.Equal(VerificationResults.Incomplete, Eval(CheckSource(), Barrier(), Point(null, 5)).Result);
        Assert.Equal(VerificationResults.Incomplete, Eval(CheckSource(), Barrier(), Point(10, null)).Result);
    }

    [Fact]
    public void An_open_reading_not_above_background_is_incomplete()
    {
        var e = Eval(CheckSource(background: 5), Barrier(), Point(5, 1));

        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Equal("The open reading isn't above background.", e.Reason);
    }

    [Fact]
    public void A_shielded_reading_above_the_open_one_clamps_the_transmission_to_1_and_the_lead_to_0()
    {
        var e = Eval(CheckSource(), Barrier(), Point(100, 200));

        Assert.Equal(1.0, e.Transmission!.Value, 9);
        Assert.Equal(0.0, e.InferredLeadEquivalent!.Value, 9);
        Assert.False(e.BelowDetection);
        Assert.Equal(VerificationResults.Fail, e.Result);   // no lead found behind a 1/16 in Pb specification
    }

    [Fact]
    public void A_shielded_reading_at_background_above_the_open_signal_clamps_to_1_and_is_inconclusive()
    {
        // Net open 2, shielded = background: the bound background / open = 4 is clamped to 1.
        var e = Eval(CheckSource(background: 8), Barrier(), Point(10, 8));

        Assert.True(e.BelowDetection);
        Assert.Equal(1.0, e.Transmission!.Value, 9);
        Assert.Equal(0.0, e.InferredLeadEquivalent!.Value, 9);
        Assert.Equal(VerificationResults.Inconclusive, e.Result);
    }

    [Theory]
    [InlineData(null, null)]   // no distances at all
    [InlineData(0.0, null)]    // source at the detector
    [InlineData(0.0, 0.0)]
    [InlineData(-0.5, 0.25)]   // shielded distance <= 0
    public void An_open_distance_without_a_positive_shielded_distance_is_incomplete(double? source, double? detector)
    {
        var p = Point(25, 50);
        p.OpenDistance = 2;
        p.SourceDistance = source;
        p.DetectorDistance = detector;

        var e = Eval(CheckSource(), Barrier(), p);

        Assert.Equal(VerificationResults.Incomplete, e.Result);
        Assert.Equal("Enter the source and detector distances to correct the open reading.", e.Reason);
        Assert.Null(e.Transmission);
    }

    [Fact]
    public void A_point_whose_barrier_is_missing_is_incomplete_and_does_not_count_for_any_barrier()
    {
        var v = CheckSource();
        v.Barriers.Add(Barrier("w1"));
        var good = Point(100, 50, "w1");
        var orphan = Point(100, 50, "ghost");
        v.Points.Add(good);
        v.Points.Add(orphan);

        ShieldingVerificationCalculator.Evaluate(v);

        Assert.Equal(VerificationResults.Incomplete, orphan.Result);
        Assert.Equal("The point's barrier is not in this verification.", orphan.ResultReason);
        Assert.NotEqual(VerificationResults.Incomplete, good.Result);
        Assert.Equal(good.Result, v.Barriers.Single().ThicknessResult);
    }

    [Fact]
    public void A_verification_without_barriers_is_incomplete()
    {
        var v = CheckSource();
        v.Points.Add(Point(100, 50, "ghost"));

        ShieldingVerificationCalculator.Evaluate(v);

        Assert.Equal(VerificationResults.Incomplete, v.Result);
        Assert.Equal("The design has no barriers to verify.", v.ResultReason);
        Assert.Equal(VerificationResults.Incomplete, v.Points.Single().Result);
    }
}
