using Olympus.Simulation.Geometry.Scanner;

namespace Olympus.Simulation.Tests;

/// <summary>The patient outline used for positioning (D258).</summary>
public class PatientBodyProfileTests
{
    private static readonly PatientBodyProfile Man = new(178, 78, female: false);

    [Fact]
    public void An_adult_chest_is_wider_than_the_head_and_has_a_plausible_thickness()
    {
        var head = Man.At(Man.CentreOf(BodyRegion.Head));
        var chest = Man.At(Man.CentreOf(BodyRegion.Chest));
        Assert.True(chest.HalfWidthMm > head.HalfWidthMm * 1.8);
        Assert.InRange(chest.HalfThicknessMm * 2, 190, 260);   // adult chest AP is roughly 20–26 cm
        Assert.InRange(head.HalfWidthMm * 2, 130, 170);
    }

    [Fact]
    public void Off_the_body_is_zero_and_has_no_region()
    {
        Assert.Equal((0.0, 0.0), Man.At(-5));
        Assert.Equal((0.0, 0.0), Man.At(Man.HeightMm + 5));
        Assert.Null(Man.RegionAt(-1));
    }

    [Theory]
    [InlineData(0.05, BodyRegion.Head)]
    [InlineData(0.145, BodyRegion.Neck)]
    [InlineData(0.25, BodyRegion.Chest)]
    [InlineData(0.38, BodyRegion.Abdomen)]
    [InlineData(0.46, BodyRegion.Pelvis)]
    [InlineData(0.85, BodyRegion.Legs)]
    public void Regions_run_from_the_head_down(double fraction, BodyRegion region) =>
        Assert.Equal(region, Man.RegionAt(fraction * Man.HeightMm));

    [Fact]
    public void A_heavier_patient_has_a_thicker_trunk_but_the_same_head()
    {
        var heavy = new PatientBodyProfile(178, 130, female: false);
        Assert.True(heavy.At(heavy.CentreOf(BodyRegion.Abdomen)).HalfThicknessMm > Man.At(Man.CentreOf(BodyRegion.Abdomen)).HalfThicknessMm * 1.2);
        Assert.Equal(Man.At(Man.CentreOf(BodyRegion.Head)), heavy.At(heavy.CentreOf(BodyRegion.Head)));
        Assert.True(heavy.MaxThicknessMm > Man.MaxThicknessMm);
    }

    [Fact]
    public void A_woman_has_relatively_wider_hips()
    {
        var woman = new PatientBodyProfile(178, 78, female: true);
        double Ratio(PatientBodyProfile p) => p.At(0.48 * p.HeightMm).HalfWidthMm / p.At(0.20 * p.HeightMm).HalfWidthMm;
        Assert.True(Ratio(woman) > Ratio(Man));
    }

    [Fact]
    public void The_table_sees_the_centre_at_half_the_thickness()
    {
        var p = Man.TablePatientAt(Man.CentreOf(BodyRegion.Abdomen));
        Assert.Equal(p.ThicknessMm / 2, p.CentreAboveTableMm, 9);
        Assert.Equal(78, p.WeightKg);
    }
}
