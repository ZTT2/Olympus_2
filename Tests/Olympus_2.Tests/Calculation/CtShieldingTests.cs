using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// NCRP 147 CT shielding (DLP method). Anchors: the AAPM 2012 Summer School example (B = 2.6 × 10⁻³ →
/// 1.70 mm Pb and B = 5.7 × 10⁻² → 0.6 mm Pb at 120 kVp) and the per-procedure kermas of the NCRP 147
/// example as quoted in AAPM lectures (head 1.4 × 9×10⁻⁵ × 1200 ≈ 0.15 mGy; body 1.4 × 1.2 × 3×10⁻⁴ × 550 ≈ 0.28 mGy).
/// </summary>
public class CtShieldingTests
{
    private static CtBarrierInputs Inputs(double? head = 50, double? body = 150, double? headDlp = 1200, double? bodyDlp = 550,
        double? contrast = 40, int? kvp = 120, string material = "Lead", double? d = 4, double? t = 1, double? p = 0.02,
        bool primary = false, IReadOnlyList<SourceShare>? sources = null) =>
        new(head, body, headDlp, bodyDlp, contrast, kvp, material, d, t, p, primary, sources);

    [Theory]
    [InlineData(2.6e-3, 1.70)]
    [InlineData(5.7e-2, 0.59)]
    public void Ct_lead_fit_reproduces_the_published_examples(double b, double mm)
    {
        var f = NcrpCtData.Get(120, "Lead")!.Value;
        Assert.Equal(mm, ArcherCalculator.Thickness(b, f.Alpha, f.Beta, f.Gamma), 0.01);
    }

    [Fact]
    public void Kerma_per_procedure_matches_the_ncrp_example()
    {
        var factor = NcrpCtData.ContrastFactor(40);
        Assert.Equal(1.4, factor, 12);
        Assert.Equal(0.1512, factor * NcrpCtData.HeadKermaPerProcedure(NcrpCtData.TypicalHeadDlp), 6);
        Assert.Equal(0.2772, factor * NcrpCtData.BodyKermaPerProcedure(NcrpCtData.TypicalBodyDlp), 6);
        Assert.Equal(1, NcrpCtData.ContrastFactor(null));
        Assert.Equal(1, NcrpCtData.ContrastFactor(0));
    }

    [Fact]
    public void A_barrier_is_solved_from_the_weekly_kerma()
    {
        var r = CtShieldingCalculator.Calculate(Inputs());
        Assert.True(r.Ok, r.Problem);
        var k1 = 1.4 * (50 * 9e-5 * 1200 + 150 * 1.2 * 3e-4 * 550);
        Assert.Equal(k1, CtShieldingCalculator.WeeklyKermaAt1m(50, 150, 1200, 550, 40)!.Value, 9);
        Assert.Equal(k1 / 16, r.UnshieldedKerma!.Value, 9);
        Assert.Equal(0.02 / (k1 / 16), r.Transmission!.Value, 9);
        var f = NcrpCtData.Get(120, "Lead")!.Value;
        Assert.Equal(ArcherCalculator.Thickness(r.Transmission.Value, f.Alpha, f.Beta, f.Gamma), r.RequiredThickness!.Value, 9);
        Assert.Equal(r.RequiredThickness, r.RequiredLeadEquivalent);
        Assert.Null(r.Warning);
        Assert.Contains("K¹sec(head)", r.Detail);
        Assert.Contains("K¹sec(body)", r.Detail);
        Assert.Contains("NCRP 147 §5.6", r.Detail);
    }

    [Fact]
    public void Kvp_140_and_concrete_use_their_own_fits_and_give_a_lead_equivalent()
    {
        var lead120 = CtShieldingCalculator.Calculate(Inputs());
        var lead140 = CtShieldingCalculator.Calculate(Inputs(kvp: 140));
        Assert.NotEqual(lead120.RequiredThickness, lead140.RequiredThickness);
        Assert.Contains("140 kVp", lead140.Detail);

        var concrete = CtShieldingCalculator.Calculate(Inputs(material: "Concrete"));
        var c = NcrpCtData.Get(120, "Concrete")!.Value;
        Assert.Equal(ArcherCalculator.Thickness(concrete.Transmission!.Value, c.Alpha, c.Beta, c.Gamma), concrete.RequiredThickness!.Value, 9);
        Assert.Equal(lead120.RequiredThickness!.Value, concrete.RequiredLeadEquivalent!.Value, 9);
        Assert.True(concrete.RequiredThickness > 10 * concrete.RequiredLeadEquivalent);
        Assert.Null(concrete.Warning);
    }

    [Theory]
    [InlineData("Gypsum Wallboard")]
    [InlineData("Steel")]
    [InlineData("Plate Glass")]
    [InlineData("Wood")]
    public void Materials_without_a_ct_fit_fall_back_to_table_a1_with_a_warning(string material)
    {
        var r = CtShieldingCalculator.Calculate(Inputs(material: material));
        Assert.True(r.Ok, r.Problem);
        Assert.Contains("may underestimate", r.Warning);
        Assert.Contains("Table A.1", r.Detail);
        var a1 = NcrpTableA1.Get(120, material)!.Value;
        Assert.Equal(ArcherCalculator.Thickness(r.Transmission!.Value, a1.Alpha, a1.Beta, a1.Gamma), r.RequiredThickness!.Value, 9);
    }

    [Theory]
    [InlineData("Gypsum Wallboard")]
    [InlineData("Steel")]
    [InlineData("Plate Glass")]
    [InlineData("Wood")]
    public void Materials_without_a_ct_fit_fall_back_to_table_a1_at_140_kvp_too(string material)
    {
        Assert.Null(NcrpCtData.Get(140, material));
        var r = CtShieldingCalculator.Calculate(Inputs(kvp: 140, material: material));
        Assert.True(r.Ok, r.Problem);
        Assert.Contains("at 140 kVp was used", r.Warning);
        Assert.Contains("Table A.1 primary beam, 140 kVp", r.Detail);
        var a1 = NcrpTableA1.Get(140, material)!.Value;
        Assert.Equal(ArcherCalculator.Thickness(r.Transmission!.Value, a1.Alpha, a1.Beta, a1.Gamma), r.RequiredThickness!.Value, 9);
    }

    [Fact]
    public void Primary_barriers_are_calculated_as_secondary_with_a_note()
    {
        var secondary = CtShieldingCalculator.Calculate(Inputs());
        var primary = CtShieldingCalculator.Calculate(Inputs(primary: true));
        Assert.Equal(secondary.RequiredThickness, primary.RequiredThickness);
        Assert.Contains("secondary", primary.Warning);
    }

    [Fact]
    public void Head_only_or_body_only_workloads_are_fine()
    {
        var head = CtShieldingCalculator.Calculate(Inputs(body: 0, bodyDlp: null));
        var body = CtShieldingCalculator.Calculate(Inputs(head: null, headDlp: null));
        var both = CtShieldingCalculator.Calculate(Inputs());
        Assert.True(head.Ok && body.Ok);
        Assert.Equal(both.UnshieldedKerma!.Value, head.UnshieldedKerma!.Value + body.UnshieldedKerma!.Value, 12);
    }

    [Theory]
    [InlineData(null, null, 1200.0, 550.0, 120, 4.0, 1.0, 0.02, "Lead", "procedures per week")]
    [InlineData(10.0, null, null, 550.0, 120, 4.0, 1.0, 0.02, "Lead", "head DLP")]
    [InlineData(null, 10.0, 1200.0, null, 120, 4.0, 1.0, 0.02, "Lead", "body DLP")]
    [InlineData(10.0, 10.0, 1200.0, 550.0, 100, 4.0, 1.0, 0.02, "Lead", "kVp")]
    [InlineData(10.0, 10.0, 1200.0, 550.0, 120, null, 1.0, 0.02, "Lead", "distance")]
    [InlineData(10.0, 10.0, 1200.0, 550.0, 120, 4.0, null, 0.02, "Lead", "occupancy")]
    [InlineData(10.0, 10.0, 1200.0, 550.0, 120, 4.0, 1.0, null, "Lead", "design goal")]
    [InlineData(10.0, 10.0, 1200.0, 550.0, 120, 4.0, 1.0, 0.02, "Other", "material")]
    public void Missing_inputs_are_reported_not_guessed(double? head, double? body, double? headDlp, double? bodyDlp,
        int kvp, double? d, double? t, double? p, string material, string expected)
    {
        var r = CtShieldingCalculator.Calculate(new CtBarrierInputs(head, body, headDlp, bodyDlp, 40, kvp, material, d, t, p));
        Assert.False(r.Ok);
        Assert.Contains(expected, r.Problem!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Several_isocentres_share_the_workload()
    {
        var one = CtShieldingCalculator.Calculate(Inputs(d: 3));
        var listed = CtShieldingCalculator.Calculate(Inputs(d: 99, sources: new[] { new SourceShare("Scanner", 3, 1) }));
        Assert.Equal(one.UnshieldedKerma!.Value, listed.UnshieldedKerma!.Value, 12);

        var two = CtShieldingCalculator.Calculate(Inputs(sources: new[] { new SourceShare("A", 3, 0.5), new SourceShare("B", 5, 0.5) }));
        var k1 = CtShieldingCalculator.WeeklyKermaAt1m(50, 150, 1200, 550, 40)!.Value;
        Assert.Equal(0.5 * k1 / 9 + 0.5 * k1 / 25, two.UnshieldedKerma!.Value, 12);
        Assert.Contains("2 isocentres combined", two.Detail);
    }

    [Fact]
    public void An_isocentre_on_the_barrier_is_reported_by_name()
    {
        var r = CtShieldingCalculator.Calculate(Inputs(sources: new[] { new SourceShare("Scanner A", 3, 0.5), new SourceShare("Scanner B", 0, 0.5) }));
        Assert.False(r.Ok);
        Assert.Contains("Scanner B", r.Problem);
        Assert.Contains("on the barrier", r.Problem);
    }
    [Fact]
    public void Ct_shares_come_from_the_floorplan()
    {
        var m = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0 };
        m.Walls.Add(wall);
        Assert.Null(m.CtSharesFor(wall));
        m.Sources.Add(new FloorplanSource { X = 1, Y = 2, Label = "CT 1", Kind = FloorplanSourceKinds.CtIsocentre });
        var one = Assert.Single(m.CtSharesFor(wall)!);
        Assert.Equal((2.3, 1.0), (Math.Round(one.Distance, 9), one.Fraction));

        m.Sources.Add(new FloorplanSource { X = 5, Y = 4, Label = "CT 2", Kind = FloorplanSourceKinds.CtIsocentre });
        Assert.All(m.CtSharesFor(wall)!, s => Assert.Equal(0.5, s.Fraction));
        wall.SourceIds = new List<string> { m.Sources[1].Id };
        var single = Assert.Single(m.CtSharesFor(wall)!);
        Assert.Equal("CT 2", single.Label);
        Assert.Equal(0.5, single.Fraction);                     // keeps its share
        Assert.Null(m.CtSharesFor(null));
    }

    [Fact]
    public void Ct_workload_round_trips_through_the_database()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "CT 1", CalculationMethod = ShieldingOptions.MethodCt,
            HeadProceduresPerWeek = 40, BodyProceduresPerWeek = 160, HeadDlp = 1100, BodyDlp = 600, CtKvp = 140,
            CtContrastRepeatPercent = 25
        });

        var d = ShieldingManager.GetDesign(id)!;
        Assert.True(d.IsCt);
        Assert.Equal((40.0, 160.0, 1100.0, 600.0, 140, 25.0),
            (d.HeadProceduresPerWeek!.Value, d.BodyProceduresPerWeek!.Value, d.HeadDlp!.Value, d.BodyDlp!.Value, d.CtKvp!.Value, d.CtContrastRepeatPercent!.Value));

        d.BodyDlp = null;
        d.CtKvp = 120;
        ShieldingManager.UpdateDesign(d);
        var again = ShieldingManager.GetDesign(id)!;
        Assert.Null(again.BodyDlp);
        Assert.Equal(120, again.CtKvp);
        Assert.False(new ShieldingDesign().IsCt);
    }
}
