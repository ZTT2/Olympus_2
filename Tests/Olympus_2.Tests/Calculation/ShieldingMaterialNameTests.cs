using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// Shielding material names (A15-05, A01-04): every physics lookup matches a barrier material by its exact spelling in the
/// drop-down list (<see cref="ShieldingOptions.Materials"/>). The fingerprint pins every lookup and calculator for every
/// listed material (taken on the code before the change), so the change of comparison moved no result; an odd-cased name
/// is matched by none of them.
/// </summary>
public class ShieldingMaterialNameTests
{
    private static readonly int[] VerificationKvps = { 25, 40, 50, 80, 100, 120, 150 };

    private static string R(double? v) => v is { } d ? d.ToString("R", CultureInfo.InvariantCulture) : "null";

    private static string R(BarrierResult r) =>
        $"{R(r.RequiredThickness)}|{R(r.RequiredLeadEquivalent)}|{R(r.Transmission)}|{R(r.UnshieldedKerma)}|{R(r.PreshieldingUsed)}|{r.Problem}|{r.Warning}|{r.Detail}";

    private static IReadOnlyList<Radionuclide> BuiltInNuclides => RadionuclideDataService.Build(new RadionuclideDataFile());

    /// <summary>Every lookup and calculator that takes a material name, run for <paramref name="m"/>, one line per result.</summary>
    private static IEnumerable<string> Results(string m)
    {
        foreach (var kvp in NcrpTableA1.KvpValues)
            yield return $"A1 {kvp} {(NcrpTableA1.Get(kvp, m) is { } f ? $"{R(f.Alpha)} {R(f.Beta)} {R(f.Gamma)}" : "none")}";
        foreach (var kvp in new[] { 120, 140 })
            yield return $"CT {kvp} {(NcrpCtData.Get(kvp, m) is { } f ? $"{R(f.Alpha)} {R(f.Beta)} {R(f.Gamma)}" : "none")}";

        foreach (var n in BuiltInNuclides)
        {
            yield return $"N {n.Name} {n.HasData(m)} {n.DataSource(m)} {R(n.Transmission(m, 0))} {R(n.Transmission(m, 1.5))} {R(n.Transmission(m, 40))} " +
                         $"{R(n.Thickness(m, 0.5))} {R(n.Thickness(m, 1e-3))} {R(n.LeadEquivalentOf(m, 2))} {R(n.LeadEquivalent(0.1))}";
            var e = VerificationEnergy.ForNuclide(n);
            yield return $"VN {n.Name} {R(e.Transmission(m, 1.5))} {R(e.Thickness(m, 0.1))} {R(e.LeadEquivalentOf(m, 2))} {e.DataSource(m)}";
        }

        foreach (var kvp in VerificationKvps)
        {
            var e = VerificationEnergy.ForKvp(kvp);
            yield return $"VK {kvp} {R(e.Transmission(m, 1.5))} {R(e.Thickness(m, 0.1))} {R(e.LeadEquivalentOf(m, 2))} {e.DataSource(m)} {R(e.LeadThickness(0.1))}";
            var resolved = LeadSpecification.Resolve(m, 2, true, new[] { e }, out var problem);
            yield return $"LS {kvp} {resolved?.Material} {R(resolved?.Millimetres)} {resolved?.Note} {problem}";
        }

        yield return $"LS {LeadSpecification.IsNonLead(m)} {LeadSpecification.Applies(m, "2 mm Pb")} {LeadSpecification.Applies(m, "5 cm")}";
        var plain = LeadSpecification.Resolve(m, 3, false, null, out var plainProblem);
        yield return $"LS plain {plain?.Material} {R(plain?.Millimetres)} {plainProblem}";

        foreach (var text in new[] { "1.6 mm Pb", "1/16 in", "6 in", "" })
            yield return $"OD {text} {R(OutsideDesign.RequirementFrom(text, m))}";

        foreach (var existing in new[] { null, "", "1 mm", "0.8 mm Pb", "nonsense" })
        {
            var add = ThicknessParser.AdditionalNeeded(existing, 2.5, 1.2, m);
            yield return $"AN {existing} {R(add?.Millimetres)} {add?.InLead}";
        }

        foreach (var primary in new[] { true, false })
        foreach (var kvp in new int?[] { 100, 60, null })
        {
            var i = new BarrierInputs("Rad Room (all barriers)", 100, 1, primary, m, 2, 1, 1, 0.02, null, null, kvp, 0.05);
            yield return $"RAD {primary} {kvp} {R(ArcherCalculator.Calculate(i))}";
            var custom = i with { Preshielding = ShieldingConstantsService.PreshieldCustom, CustomPreshielding = 1 };
            yield return $"RAD custom {primary} {kvp} {R(ArcherCalculator.Calculate(custom))}";
        }

        foreach (var kvp in new int?[] { 120, 140, 100 })
            yield return $"CTB {kvp} {R(CtShieldingCalculator.Calculate(new CtBarrierInputs(50, 150, 1200, 550, 40, kvp, m, 4, 1, 0.02)))}";

        foreach (var nuclide in new[] { "F-18", "Tc-99m", "I-131" })
        {
            var source = new NmSourceInput("Uptake 1", nuclide, 370, 20, 0, 1, false, null, false, 2);
            yield return $"NM {nuclide} {R(NmShieldingCalculator.Calculate(new NmBarrierInputs(new[] { source }, m, 1, 0.1)))}";
        }
    }

    private static string Fingerprint(IEnumerable<string> materials)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;   // the calculation details format with the current culture
        try
        {
            var text = string.Join("\n", materials.SelectMany(m => Results(m).Select(line => m + ": " + line)));
            return $"{text.Split('\n').Length} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}";
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Every_listed_material_gives_the_same_results_as_before_the_exact_match_rule()
    {
        Assert.Equal(new[] { "Lead", "Concrete", "Gypsum Wallboard", "Steel", "Plate Glass", "Wood", "Other" }, ShieldingOptions.Materials);
        // Pinned on the code before the exact-match rule (WP-71): 1,174 results, their SHA-256.
        Assert.Equal("1174 B484D6554E942628C454F5A2A1B7D4C4F3301091B34180257A509EB3521DE298", Fingerprint(ShieldingOptions.Materials));
    }

    public static TheoryData<string> OddCasedNames => new()
    {
        "lead", "LEAD", "concrete", "CONCRETE", "gypsum wallboard", "steel", "plate glass", "wood", "Lead ", " Lead"
    };

    [Theory]
    [MemberData(nameof(OddCasedNames))]
    public void An_odd_cased_material_is_matched_by_no_lookup(string m)
    {
        Assert.False(ShieldingMaterials.IsListed(m));
        Assert.False(ShieldingMaterials.Is(m, ShieldingMaterials.Lead));

        foreach (var kvp in NcrpTableA1.KvpValues) Assert.Null(NcrpTableA1.Get(kvp, m));
        Assert.Null(NcrpCtData.Get(120, m));

        foreach (var n in BuiltInNuclides)
        {
            Assert.False(n.HasData(m), n.Name);
            Assert.Null(n.DataSource(m));
            Assert.Null(n.Transmission(m, 1.5));
            Assert.Null(n.Thickness(m, 0.5));
            Assert.Null(n.LeadEquivalentOf(m, 2));
            Assert.Null(VerificationEnergy.ForNuclide(n).LeadEquivalentOf(m, 2));
        }

        foreach (var kvp in VerificationKvps)
        {
            var e = VerificationEnergy.ForKvp(kvp);
            Assert.Null(e.Transmission(m, 1.5));
            Assert.Null(e.LeadEquivalentOf(m, 2));
            Assert.Null(e.DataSource(m));
        }

        // Not lead anywhere: a lead specification on it is a lead-equivalent requirement, and an outside designer's mm Pb is kept only as the lead equivalent.
        Assert.True(LeadSpecification.IsNonLead(m));
        var outside = OutsideDesign.RequirementFrom("1.6 mm Pb", m);
        Assert.Null(outside.RequiredThickness);
        Assert.Equal(1.6, outside.RequiredLeadEquivalent!.Value, 12);
        Assert.False(ThicknessParser.AdditionalNeeded(null, 2.5, 1.2, m)!.Value.InLead);

        Assert.False(ArcherCalculator.Calculate(new BarrierInputs("Rad Room (all barriers)", 100, 1, true, m, 2, 1, 1, 0.02, null, null, 100, 0.05)).Ok);
        Assert.False(CtShieldingCalculator.Calculate(new CtBarrierInputs(50, 150, 1200, 550, 40, 120, m, 4, 1, 0.02)).Ok);
        var source = new NmSourceInput("Uptake 1", "F-18", 370, 20, 0, 1, false, null, false, 2);
        Assert.False(NmShieldingCalculator.Calculate(new NmBarrierInputs(new[] { source }, m, 1, 0.1)).Ok);
    }

    [Fact]
    public void The_helper_matches_each_listed_name_exactly()
    {
        Assert.Equal(ShieldingOptions.Materials, ShieldingMaterials.All);
        foreach (var m in ShieldingOptions.Materials)
        {
            Assert.True(ShieldingMaterials.IsListed(m));
            Assert.True(ShieldingMaterials.Is(m, m));
            Assert.Equal(m == "Lead", ShieldingMaterials.IsLead(m));
        }
        Assert.False(ShieldingMaterials.IsListed(null));
        Assert.False(ShieldingMaterials.IsLead(null));
        Assert.True(ShieldingMaterials.Comparer.Equals("Lead", ShieldingMaterials.Lead));
        Assert.False(ShieldingMaterials.Comparer.Equals("lead", ShieldingMaterials.Lead));
        Assert.True(ShieldingMaterials.IsListed(new FloorplanWall().Material));   // a drawn wall starts as Lead, spelled as the list
    }
}
