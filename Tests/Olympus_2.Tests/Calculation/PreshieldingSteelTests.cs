using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// N7 (WP-73, D138): NCRP 147 Table 4.6 gets a steel column, 7 mm for "Table / chest bucky" and 2 mm for "Cross-table" (NCRP 147
/// Table 4.6, after Dixon 1994). Every other material and option is pinned as it was (characterisation,
/// green before the change). A constants file holding the old template's Steel: null takes the built-in value; a number
/// in the file still wins.
/// </summary>
[Collection("Shielding constants")]   // reloads the constants
public class PreshieldingSteelTests
{
    private static readonly string[] TableOptions = { ShieldingConstantsService.PreshieldTable, ShieldingConstantsService.PreshieldCrossTable };

    private static BarrierInputs Primary(string material, string? preshielding) =>
        new("Rad Room (floor or other barriers)", 125, 40, true, material, 2, 1, 1, 0.02, preshielding, null, 80, null, null);

    private static void WithFile(Action<JsonObject> change, Action check)
    {
        try
        {
            if (File.Exists(ShieldingConstantsService.FilePath)) File.Delete(ShieldingConstantsService.FilePath);
            ShieldingConstantsService.Reload();   // writes the template
            var root = JsonNode.Parse(File.ReadAllText(ShieldingConstantsService.FilePath))!.AsObject();
            change(root);
            File.WriteAllText(ShieldingConstantsService.FilePath, root.ToJsonString());
            ShieldingConstantsService.Reload();
            check();
        }
        finally
        {
            File.Delete(ShieldingConstantsService.FilePath);
            ShieldingConstantsService.Reload();
        }
    }

    private static void SetSteel(JsonObject root, double? mm)
    {
        var preshielding = root["Preshielding"]!.AsObject();
        foreach (var option in TableOptions) preshielding[option]!.AsObject()["Steel"] = mm is { } v ? JsonValue.Create(v) : null;
    }

    [Fact]
    public void Every_material_but_steel_keeps_its_table_4_6_value_with_each_option()
    {
        ShieldingConstantsService.Reload();
        var expected = new Dictionary<(string, string), double?>
        {
            [(ShieldingConstantsService.PreshieldTable, "Lead")] = 0.85, [(ShieldingConstantsService.PreshieldTable, "Concrete")] = 72.0,
            [(ShieldingConstantsService.PreshieldCrossTable, "Lead")] = 0.3, [(ShieldingConstantsService.PreshieldCrossTable, "Concrete")] = 30.0,
        };
        foreach (var option in TableOptions)
            foreach (var material in ShieldingOptions.CalculationMaterials.Where(m => m != "Steel"))
                Assert.Equal(expected.GetValueOrDefault((option, material)), ShieldingConstantsService.PreshieldingFor(option, material));
        foreach (var material in ShieldingOptions.CalculationMaterials)
        {
            Assert.Null(ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldNone, material));
            Assert.Null(ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldCustom, material));
        }
    }

    [Theory]
    [InlineData(ShieldingConstantsService.PreshieldTable, 7.0)]
    [InlineData(ShieldingConstantsService.PreshieldCrossTable, 2.0)]
    public void Steel_with_a_table_option_is_credited_the_built_in_steel_value(string option, double steelMm)
    {
        ShieldingConstantsService.Reload();
        Assert.Equal(steelMm, ShieldingConstantsService.PreshieldingFor(option, "Steel"));

        var none = ArcherCalculator.Calculate(Primary("Steel", ShieldingConstantsService.PreshieldNone));
        var r = ArcherCalculator.Calculate(Primary("Steel", option));
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(steelMm, r.PreshieldingUsed, 9);
        Assert.Equal(System.Math.Max(0, none.RequiredThickness!.Value - steelMm), r.RequiredThickness!.Value, 9);
        Assert.DoesNotContain("no preshielding credit", r.Detail);
        // The lead-equivalent line still credits the receptor's lead value (decision N7), so it does not change.
        var lead = ArcherCalculator.Calculate(Primary("Lead", option));
        Assert.Equal(System.Math.Max(0, none.RequiredLeadEquivalent!.Value - lead.PreshieldingUsed), r.RequiredLeadEquivalent!.Value, 9);
    }

    [Fact]
    public void A_file_with_the_old_templates_null_steel_takes_the_built_in_values()
    {
        WithFile(root => SetSteel(root, null), () =>
        {
            Assert.Equal(7.0, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Steel"));
            Assert.Equal(2.0, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldCrossTable, "Steel"));
            Assert.Null(ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Wood"));
            // Written back whole, through a temporary file that is gone afterwards.
            var written = JsonNode.Parse(File.ReadAllText(ShieldingConstantsService.FilePath))!["Preshielding"]!;
            Assert.Equal(7.0, written[ShieldingConstantsService.PreshieldTable]!["Steel"]!.GetValue<double>());
            Assert.Equal(2.0, written[ShieldingConstantsService.PreshieldCrossTable]!["Steel"]!.GetValue<double>());
            Assert.False(File.Exists(ShieldingConstantsService.FilePath + ".tmp"));
        });
    }

    [Fact]
    public void A_number_in_the_file_wins_over_the_built_in_steel_value()
    {
        WithFile(root => SetSteel(root, 5.5), () =>
        {
            Assert.Equal(5.5, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldTable, "Steel"));
            Assert.Equal(5.5, ShieldingConstantsService.PreshieldingFor(ShieldingConstantsService.PreshieldCrossTable, "Steel"));
        });
    }
}
