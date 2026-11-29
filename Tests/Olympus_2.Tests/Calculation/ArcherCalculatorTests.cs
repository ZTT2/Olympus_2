using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// NCRP 147 barrier calculations. Expected thicknesses were computed independently (Python) from
/// the same equations and NCRP 147 Tables A.1, 4.5 and 4.7, and match hand checks done in the app.
/// </summary>
[Collection("Shielding constants")]
public class ArcherCalculatorTests
{
    private const double Tol = 0.001; // mm

    private static BarrierInputs Inputs(
        bool primary = true, string material = "Lead", double? n = 100, double? w = 1,
        double? d = 2, double? t = 1, double? u = 1, double? p = 0.02, int? kvp = 100,
        double? tubeOutput = 0.05, string? distribution = "Rad Room (all barriers)",
        string? preshielding = null, double? customPre = null, string? secondary = null) =>
        new(distribution, n, w, primary, material, d, t, u, p, preshielding, customPre, kvp, tubeOutput, secondary);

    // ---------------------------------------------------------------- Archer equation

    [Theory]
    [InlineData(2.5, 15.28, 0.7557)]   // lead, 100 kVp
    [InlineData(0.03925, 0.08567, 0.4273)] // concrete, 100 kVp
    [InlineData(0.00602, -0.001752, 1.483)] // wood, 150 kVp (negative beta)
    public void Thickness_is_the_inverse_of_transmission(double a, double b, double g)
    {
        foreach (var x in new[] { 0.1, 1.0, 5.0, 40.0 })
        {
            var trans = ArcherCalculator.Transmission(x, a, b, g);
            Assert.InRange(trans, 0, 1);
            Assert.Equal(x, ArcherCalculator.Thickness(trans, a, b, g), 6);
        }
    }

    [Fact]
    public void Transmission_is_one_through_zero_thickness_and_falls_with_thickness()
    {
        Assert.Equal(1, ArcherCalculator.Transmission(0, 2.5, 15.28, 0.7557), 9);
        var previous = 1.0;
        for (var x = 0.25; x <= 3; x += 0.25)
        {
            var b = ArcherCalculator.Transmission(x, 2.5, 15.28, 0.7557);
            Assert.True(b < previous);
            previous = b;
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void No_thickness_is_needed_when_transmission_is_at_least_one(double b) =>
        Assert.Equal(0, ArcherCalculator.Thickness(b, 2.5, 15.28, 0.7557));

    [Fact]
    public void Lead_at_100_kVp_one_mm_matches_published_transmission() =>
        Assert.Equal(0.0074, ArcherCalculator.Transmission(1, 2.5, 15.28, 0.7557), 4);

    // ---------------------------------------------------------------- primary barriers

    [Fact]
    public void Primary_lead_from_tube_output()
    {
        var r = ArcherCalculator.Calculate(Inputs());
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(1.25, r.UnshieldedKerma!.Value, 6);   // 0.05·1·1·100/2²
        Assert.Equal(0.016, r.Transmission!.Value, 6);     // 0.02/(1·1.25)
        Assert.Equal(0.741586, r.RequiredThickness!.Value, 5);
        Assert.Equal(r.RequiredThickness, r.RequiredLeadEquivalent);
    }

    [Fact]
    public void Primary_concrete_reports_a_lead_equivalent()
    {
        var r = ArcherCalculator.Calculate(Inputs(material: "Concrete"));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(55.222803, r.RequiredThickness!.Value, 4);
        Assert.Equal(0.741586, r.RequiredLeadEquivalent!.Value, 5);
    }

    [Fact]
    public void Primary_kerma_from_table_4_5_is_scaled_by_workload()
    {
        // Rad Room (floor or other barriers): K_P¹ = 5.2 mGy at W_norm 1.9 mA·min → × 40/1.9
        var r = ArcherCalculator.Calculate(Inputs(distribution: "Rad Room (floor or other barriers)",
            tubeOutput: null, n: 125, w: 40, kvp: 80));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(3421.0526, r.UnshieldedKerma!.Value, 3);
        Assert.Equal(2.345288, r.RequiredThickness!.Value, 5);
        Assert.Contains("Table 4.5", r.Detail);
    }

    [Fact]
    public void Table_preshielding_is_subtracted_for_primary_barriers()
    {
        ShieldingConstantsService.Reload();
        var r = ArcherCalculator.Calculate(Inputs(distribution: "Rad Room (floor or other barriers)",
            tubeOutput: null, n: 125, w: 40, kvp: 80, preshielding: ShieldingConstantsService.PreshieldTable));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(0.85, r.PreshieldingUsed, 6);         // NCRP 147 Table 4.6, lead
        Assert.Equal(2.345288 - 0.85, r.RequiredThickness!.Value, 5);
    }

    [Fact]
    public void Custom_preshielding_and_use_factor()
    {
        var r = ArcherCalculator.Calculate(Inputs(n: 200, w: 2, d: 1.5, u: 0.25,
            preshielding: ShieldingConstantsService.PreshieldCustom, customPre: 0.5));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(0.930668 - 0.5, r.RequiredThickness!.Value, 5);
    }

    [Fact]
    public void Preshielding_never_makes_the_requirement_negative()
    {
        var r = ArcherCalculator.Calculate(Inputs(preshielding: ShieldingConstantsService.PreshieldCustom, customPre: 5));
        Assert.True(r.Ok);
        Assert.Equal(0, r.RequiredThickness!.Value);
    }

    [Fact]
    public void Cross_table_preshielding_is_subtracted_for_lead_and_concrete_with_the_lead_equivalent_corrected()
    {
        ShieldingConstantsService.Reload();
        var lead = ArcherCalculator.Calculate(Inputs(distribution: "Rad Room (floor or other barriers)",
            tubeOutput: null, n: 125, w: 40, kvp: 80, preshielding: ShieldingConstantsService.PreshieldCrossTable));
        var concrete = ArcherCalculator.Calculate(Inputs(material: "Concrete", distribution: "Rad Room (floor or other barriers)",
            tubeOutput: null, n: 125, w: 40, kvp: 80, preshielding: ShieldingConstantsService.PreshieldCrossTable));
        Assert.True(lead.Ok && concrete.Ok);
        Assert.Equal(0.3, lead.PreshieldingUsed, 6);
        Assert.Equal(30.0, concrete.PreshieldingUsed, 6);
        Assert.Equal(2.345288 - 0.3, lead.RequiredThickness!.Value, 5);
        Assert.Equal(lead.RequiredThickness!.Value, concrete.RequiredLeadEquivalent!.Value, 5);
    }

    [Fact]
    public void A_material_with_no_tabulated_preshielding_gets_no_credit_and_says_so()
    {
        ShieldingConstantsService.Reload();
        // Wood, not Steel: steel has a Table 4.6 value since D138.
        var r = ArcherCalculator.Calculate(Inputs(material: "Wood", distribution: "Rad Room (floor or other barriers)",
            tubeOutput: null, n: 125, w: 40, kvp: 80, preshielding: ShieldingConstantsService.PreshieldTable));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(0, r.PreshieldingUsed);
        Assert.Contains("no preshielding credit", r.Detail);
    }
    // ---------------------------------------------------------------- secondary barriers

    [Theory]
    [InlineData(NcrpTable47.LeakageForwardBackscatter, 0.735226)]
    [InlineData(NcrpTable47.SideScatter, 0.623940)]
    public void Secondary_kerma_comes_from_table_4_7(string component, double expected)
    {
        var r = ArcherCalculator.Calculate(Inputs(primary: false, w: 2.5, tubeOutput: null, secondary: component));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(expected, r.RequiredThickness!.Value, 5);
        Assert.Contains("Table 4.7", r.Detail);
    }

    [Fact]
    public void Secondary_leakage_only_needs_no_shielding_here()
    {
        var r = ArcherCalculator.Calculate(Inputs(primary: false, w: 2.5, tubeOutput: null, secondary: NcrpTable47.Leakage));
        Assert.True(r.Ok, r.Problem);
        Assert.True(r.Transmission > 1);
        Assert.Equal(0, r.RequiredThickness!.Value);
    }

    [Fact]
    public void Secondary_kerma_is_scaled_and_ignores_use_factor_and_preshielding()
    {
        // Gypsum, K_sec¹ 4.9e-2 × 5/2.5, N 150, d 3 m, T 0.5, P 0.1
        var r = ArcherCalculator.Calculate(Inputs(primary: false, material: "Gypsum Wallboard", n: 150, w: 5, d: 3,
            t: 0.5, p: 0.1, u: 0.1, tubeOutput: null, preshielding: ShieldingConstantsService.PreshieldTable));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(68.055037, r.RequiredThickness!.Value, 4);
        Assert.Equal(0.230893, r.RequiredLeadEquivalent!.Value, 5);
        Assert.Equal(0, r.PreshieldingUsed);
    }

    [Fact]
    public void Secondary_barriers_with_table_a1_carry_a_primary_beam_warning()
    {
        var r = ArcherCalculator.Calculate(Inputs(primary: false, w: 2.5, tubeOutput: null));
        Assert.NotNull(r.Warning);
        Assert.Contains("primary beams", r.Warning);
    }

    [Fact]
    public void Mammography_kvp_carries_a_molybdenum_anode_warning()
    {
        var r = ArcherCalculator.Calculate(Inputs(kvp: 30));
        Assert.True(r.Ok, r.Problem);
        Assert.Contains("molybdenum", r.Warning);
    }

    [Fact]
    public void Mammography_room_secondary_barriers_carry_the_ncrp_conservative_kerma_note()
    {
        var single = ArcherCalculator.Calculate(Inputs(primary: false, distribution: "Mammography Room", kvp: 30, tubeOutput: null));
        Assert.True(single.Ok, single.Problem);
        Assert.Contains("conservatively safe", single.Detail);

        var combined = ArcherCalculator.Calculate(Inputs(primary: false, distribution: "Mammography Room", kvp: 30, tubeOutput: null)
            with { Sources = new[] { new SourceContribution("A", 2, 50), new SourceContribution("B", 3, 50) } });
        Assert.True(combined.Ok, combined.Problem);
        Assert.Contains("conservatively safe", combined.Detail);
    }
    // ---------------------------------------------------------------- problems reported

    [Theory]
    [InlineData(null, 2.0, 1.0, 0.02, "patients per week")]
    [InlineData(100.0, null, 1.0, 0.02, "distance")]
    [InlineData(100.0, 2.0, null, 0.02, "occupancy")]
    [InlineData(100.0, 2.0, 1.0, null, "design goal")]
    public void Missing_inputs_are_reported(double? n, double? d, double? t, double? p, string expected)
    {
        var r = ArcherCalculator.Calculate(Inputs(n: n, d: d, t: t, p: p));
        Assert.False(r.Ok);
        Assert.Null(r.RequiredThickness);
        Assert.Contains(expected, r.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Materials_without_transmission_data_are_reported() =>
        Assert.Contains("No transmission data", ArcherCalculator.Calculate(Inputs(material: "Other")).Problem);

    [Fact]
    public void Gaps_in_table_a1_are_reported_not_guessed()
    {
        var r = ArcherCalculator.Calculate(Inputs(kvp: 40));
        Assert.False(r.Ok);
        Assert.Contains("no Lead data at 40 kVp", r.Problem);
    }

    [Fact]
    public void Primary_distribution_without_table_4_5_entry_is_explained()
    {
        var r = ArcherCalculator.Calculate(Inputs(tubeOutput: null, distribution: "Rad Room (all barriers)"));
        Assert.False(r.Ok);
        Assert.Contains("Table 4.5 has no primary kerma", r.Problem);
    }

    [Fact]
    public void Secondary_barriers_need_a_workload_distribution()
    {
        var r = ArcherCalculator.Calculate(Inputs(primary: false, tubeOutput: null, distribution: null));
        Assert.False(r.Ok);
        Assert.Contains("workload distribution", r.Problem);
    }

    [Fact]
    public void Primary_use_factor_of_zero_is_rejected() =>
        Assert.Contains("use factor", ArcherCalculator.Calculate(Inputs(u: 0)).Problem);

    // ---------------------------------------------------------------- no beam kVp: the constants-file fit

    [Fact]
    public void Without_a_kvp_the_fit_comes_from_the_constants_file_for_the_distribution_and_beam()
    {
        // The shipped constants file has no fits (a user enters them), so the test fills one in memory and puts it back.
        // Every test class that reloads the constants is in the "Shielding constants" collection, so none runs meanwhile.
        var fit = ShieldingConstantsService.Parameters("Chest Room", true, "Lead")!;
        var (alpha, beta, gamma) = (fit.Alpha, fit.Beta, fit.Gamma);
        try
        {
            (fit.Alpha, fit.Beta, fit.Gamma) = (null, null, null);
            var missing = ArcherCalculator.Calculate(Inputs(distribution: "Chest Room", kvp: null));
            Assert.False(missing.Ok);
            Assert.Contains("Missing α/β/γ", missing.Problem);

            (fit.Alpha, fit.Beta, fit.Gamma) = (2.5, 15.28, 0.7557);   // the lead fit the Archer-equation tests above use
            var viaFile = ArcherCalculator.Calculate(Inputs(distribution: "Chest Room", kvp: null));

            Assert.True(viaFile.Ok, viaFile.Problem);
            Assert.Contains("Chest Room primary fit", viaFile.Detail);
            Assert.DoesNotContain("Table A.1", viaFile.Detail);
            Assert.Null(viaFile.Warning);   // no molybdenum-anode or secondary-barrier note without a kVp
            Assert.Equal(ArcherCalculator.Thickness(viaFile.Transmission!.Value, 2.5, 15.28, 0.7557), viaFile.RequiredThickness!.Value, 9);
        }
        finally
        {
            (fit.Alpha, fit.Beta, fit.Gamma) = (alpha, beta, gamma);
        }
    }
}
