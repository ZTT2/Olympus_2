using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// The lead-equivalent line of a primary barrier with preshielding (A14-21, WP-01a). The legacy rule is pinned to
/// today's output; table preshielding is unchanged whatever the wall material (decision N7).
/// </summary>
[Collection("Shielding constants")]
public class LeadEquivalentRuleTests
{
    public LeadEquivalentRuleTests() => ShieldingConstantsService.Reload();

    private static BarrierInputs Primary(string material, string? preshielding, double? custom = null, int kvp = 80) =>
        new("Rad Room (floor or other barriers)", 125, 40, true, material, 2, 1, 1, 0.02, preshielding, custom, kvp, null, null);

    private static double LeadThicknessWithoutPreshielding(int kvp = 80) =>
        ArcherCalculator.Calculate(Primary("Lead", null, kvp: kvp)).RequiredThickness!.Value;

    [Fact]
    public void Legacy_rule_subtracts_custom_preshielding_as_millimetres_of_lead()
    {
        var r = ArcherCalculator.CalculateLegacy(Primary("Concrete", ShieldingConstantsService.PreshieldCustom, 0.4));

        Assert.Equal(System.Math.Max(0, LeadThicknessWithoutPreshielding() - 0.4), r.RequiredLeadEquivalent!.Value, 9);
        Assert.Equal(2.345288 - 0.4, r.RequiredLeadEquivalent!.Value, 5);   // the lead thickness pinned in ArcherCalculatorTests
    }

    [Fact]
    public void Rule_in_force_matches_the_legacy_rule_until_the_correction_lands()
    {
        var inputs = Primary("Concrete", ShieldingConstantsService.PreshieldCustom, 30);

        Assert.Equal(ArcherCalculator.CalculateLegacy(inputs).RequiredLeadEquivalent,
            ArcherCalculator.Calculate(inputs).RequiredLeadEquivalent);
    }

    [Fact]
    public void A_substituted_rule_changes_only_the_lead_line_and_the_legacy_result_stays()
    {
        var inputs = Primary("Concrete", ShieldingConstantsService.PreshieldCustom, 30);
        var legacy = ArcherCalculator.CalculateLegacy(inputs);

        BarrierResult stubbed;
        using (ArcherCalculator.UseCustomLeadCredit((_, _, _) => 0.33)) stubbed = ArcherCalculator.Calculate(inputs);

        Assert.Equal(LeadThicknessWithoutPreshielding() - 0.33, stubbed.RequiredLeadEquivalent!.Value, 9);
        Assert.Equal(legacy.RequiredThickness, stubbed.RequiredThickness);
        Assert.Equal(legacy.RequiredLeadEquivalent, ArcherCalculator.CalculateLegacy(inputs).RequiredLeadEquivalent);
        Assert.Equal(legacy.RequiredLeadEquivalent, ArcherCalculator.Calculate(inputs).RequiredLeadEquivalent);
    }

    [Theory]
    [InlineData("Steel")]
    [InlineData("Concrete")]
    [InlineData("Gypsum Wallboard")]
    public void Table_preshielding_credits_the_receptor_lead_value_whatever_the_wall(string material)
    {
        var r = ArcherCalculator.Calculate(Primary(material, ShieldingConstantsService.PreshieldTable));
        var lead = ArcherCalculator.Calculate(Primary("Lead", ShieldingConstantsService.PreshieldTable));

        Assert.True(r.Ok, r.Problem);
        Assert.Equal(System.Math.Max(0, LeadThicknessWithoutPreshielding() - lead.PreshieldingUsed),
            r.RequiredLeadEquivalent!.Value, 9);
    }

    [Fact]
    public void Lead_barrier_lead_equivalent_is_its_required_thickness()
    {
        var r = ArcherCalculator.Calculate(Primary("Lead", ShieldingConstantsService.PreshieldCustom, 0.3));

        Assert.Equal(r.RequiredThickness, r.RequiredLeadEquivalent);
    }
}
