using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>Barrier calculations that combine several floorplan sources: K(0) = Σ K¹ᵢ·U·Nᵢ/dᵢ².</summary>
public class CombinedSourcesTests
{
    private static BarrierInputs Inputs(IReadOnlyList<SourceContribution>? sources, double? n = 100, double? w = 1, double? d = 2,
        bool primary = true) =>
        new("Rad Room (all barriers)", n, w, primary, "Lead", d, 1, 1, 0.02, null, null, 100, 0.05, null, sources);

    [Fact]
    public void One_source_is_the_same_as_its_own_distance_and_workload()
    {
        var direct = ArcherCalculator.Calculate(Inputs(null, n: 80, w: 1.5, d: 3));
        var listed = ArcherCalculator.Calculate(Inputs(new[] { new SourceContribution("Tube", 3, 80, 1.5) }, n: 999, w: 9, d: 99));
        Assert.True(direct.Ok);
        Assert.Equal(direct.RequiredThickness!.Value, listed.RequiredThickness!.Value, 9);
        Assert.Equal(direct.UnshieldedKerma!.Value, listed.UnshieldedKerma!.Value, 12);
    }

    [Fact]
    public void Kerma_from_every_source_is_summed_before_the_thickness_is_found()
    {
        var a = ArcherCalculator.Calculate(Inputs(null, n: 60, d: 2));
        var b = ArcherCalculator.Calculate(Inputs(null, n: 40, d: 3));
        var both = ArcherCalculator.Calculate(Inputs(new[]
        {
            new SourceContribution("Table", 2, 60), new SourceContribution("Bucky", 3, 40)
        }));

        Assert.True(both.Ok, both.Problem);
        Assert.Equal(a.UnshieldedKerma!.Value + b.UnshieldedKerma!.Value, both.UnshieldedKerma!.Value, 12);
        Assert.True(both.RequiredThickness > a.RequiredThickness);
        Assert.True(both.RequiredThickness > b.RequiredThickness);
        Assert.Equal(0.02 / both.UnshieldedKerma.Value, both.Transmission!.Value, 12);
        Assert.Contains("2 sources combined", both.Detail);
        Assert.Contains("Table", both.Detail);
        Assert.Contains("Bucky", both.Detail);
    }

    [Fact]
    public void Two_equal_sources_at_the_same_distance_double_the_kerma()
    {
        var single = ArcherCalculator.Calculate(Inputs(null, n: 50, d: 2));
        var pair = ArcherCalculator.Calculate(Inputs(new[] { new SourceContribution("A", 2, 50), new SourceContribution("B", 2, 50) }));
        var hundred = ArcherCalculator.Calculate(Inputs(null, n: 100, d: 2));
        Assert.Equal(2 * single.UnshieldedKerma!.Value, pair.UnshieldedKerma!.Value, 12);
        Assert.Equal(hundred.RequiredThickness!.Value, pair.RequiredThickness!.Value, 9);
    }

    [Fact]
    public void A_source_uses_its_own_workload_per_patient_or_the_designs()
    {
        var own = ArcherCalculator.Calculate(Inputs(new[] { new SourceContribution("A", 2, 50, 2), new SourceContribution("B", 2, 50) }, w: 1));
        var k1 = ArcherCalculator.Calculate(Inputs(null, n: 50, w: 2, d: 2)).UnshieldedKerma!.Value;
        var k2 = ArcherCalculator.Calculate(Inputs(null, n: 50, w: 1, d: 2)).UnshieldedKerma!.Value;
        Assert.Equal(k1 + k2, own.UnshieldedKerma!.Value, 12);
    }

    [Fact]
    public void A_source_that_cannot_be_calculated_names_itself()
    {
        var r = ArcherCalculator.Calculate(Inputs(new[] { new SourceContribution("Table", 2, 50), new SourceContribution("Bucky", 0, 50) }));
        Assert.False(r.Ok);
        Assert.StartsWith("Bucky:", r.Problem);
    }

    [Fact]
    public void Secondary_barriers_combine_sources_too()
    {
        var a = ArcherCalculator.Calculate(Inputs(null, n: 60, d: 2, primary: false));
        var b = ArcherCalculator.Calculate(Inputs(null, n: 40, d: 4, primary: false));
        var both = ArcherCalculator.Calculate(Inputs(new[] { new SourceContribution("A", 2, 60), new SourceContribution("B", 4, 40) }, primary: false));
        Assert.True(both.Ok, both.Problem);
        Assert.Equal(a.UnshieldedKerma!.Value + b.UnshieldedKerma!.Value, both.UnshieldedKerma!.Value, 12);
    }

    [Fact]
    public void Preshielding_is_taken_off_the_combined_thickness_once_not_once_per_source()
    {
        var sources = new[] { new SourceContribution("Table", 2, 60), new SourceContribution("Bucky", 3, 40) };
        var plain = ArcherCalculator.Calculate(Inputs(sources));
        var shielded = ArcherCalculator.Calculate(Inputs(sources) with
        {
            Preshielding = ShieldingConstantsService.PreshieldCustom, CustomPreshielding = 0.2
        });

        Assert.True(plain.Ok && shielded.Ok, plain.Problem ?? shielded.Problem);
        Assert.Equal(0.2, shielded.PreshieldingUsed, 12);
        Assert.Equal(plain.UnshieldedKerma!.Value, shielded.UnshieldedKerma!.Value, 12);
        Assert.Equal(plain.RequiredThickness!.Value - 0.2, shielded.RequiredThickness!.Value, 9);
        Assert.True(shielded.RequiredThickness < plain.RequiredThickness);
    }

    [Fact]
    public void Combined_sources_with_preshielding_equal_one_source_with_the_same_total_kerma()
    {
        var pair = Inputs(new[] { new SourceContribution("A", 2, 50), new SourceContribution("B", 2, 50) }) with
        {
            Preshielding = ShieldingConstantsService.PreshieldCustom, CustomPreshielding = 0.3
        };
        var single = Inputs(null, n: 100, d: 2) with
        {
            Preshielding = ShieldingConstantsService.PreshieldCustom, CustomPreshielding = 0.3
        };

        var combined = ArcherCalculator.Calculate(pair);
        var one = ArcherCalculator.Calculate(single);
        Assert.Equal(one.RequiredThickness!.Value, combined.RequiredThickness!.Value, 9);
        Assert.Equal(one.PreshieldingUsed, combined.PreshieldingUsed, 12);
    }

    [Fact]
    public void Preshielding_larger_than_the_combined_thickness_leaves_none_to_build_and_secondary_barriers_get_no_credit()
    {
        var sources = new[] { new SourceContribution("A", 2, 60), new SourceContribution("B", 3, 40) };
        var covered = ArcherCalculator.Calculate(Inputs(sources) with
        {
            Preshielding = ShieldingConstantsService.PreshieldCustom, CustomPreshielding = 50
        });
        Assert.True(covered.Ok, covered.Problem);
        Assert.Equal(0, covered.RequiredThickness!.Value);

        var secondary = Inputs(sources, primary: false) with
        {
            Preshielding = ShieldingConstantsService.PreshieldCustom, CustomPreshielding = 0.3
        };
        var without = secondary with { Preshielding = null, CustomPreshielding = null };
        var withPre = ArcherCalculator.Calculate(secondary);
        var noPre = ArcherCalculator.Calculate(without);
        Assert.True(withPre.Ok, withPre.Problem);
        Assert.Equal(0, withPre.PreshieldingUsed);
        Assert.Equal(noPre.RequiredThickness!.Value, withPre.RequiredThickness!.Value, 12);
    }
}
