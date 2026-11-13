using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// The <c>{fleet.id.stat}</c> variable: the pure averaging of <see cref="FleetAverages.FromResults"/>, the parser, the
/// validator's rules, the evaluator, and the snapshot keys.
/// </summary>
public class FleetAveragesTests
{
    private static ResultPoint Point(int unit, int session, int day, string test, double? value) =>
        new(unit, session, new DateTime(2026, 1, day), test, test, null, null, value, null, 2, TestStatus.Pass, null, null);

    [Fact]
    public void The_latest_result_of_each_unit_is_averaged()
    {
        var values = FleetAverages.FromResults(new[]
        {
            Point(1, 10, 1, "output80", 5.0),
            Point(1, 11, 9, "output80", 7.0),     // unit 1's latest
            Point(2, 20, 5, "output80", 9.0),
            Point(3, 30, 5, "output80", null),    // no value: left out
            Point(2, 20, 5, "kvp", 1.0)
        });

        Assert.Equal(8.0, values[FleetAverages.Key("output80", "mean")].Value!.Value.Number);
        Assert.Equal(7.0, values[FleetAverages.Key("output80", "min")].Value!.Value.Number);
        Assert.Equal(9.0, values[FleetAverages.Key("output80", "max")].Value!.Value.Number);
        Assert.Equal(2.0, values[FleetAverages.Key("output80", "count")].Value!.Value.Number);
        Assert.Equal(1.0, values[FleetAverages.Key("kvp", "count")].Value!.Value.Number);
    }

    [Fact]
    public void The_parser_reads_a_fleet_variable()
    {
        var parsed = FormulaParser.Parse("{fleet.output80.mean}");
        var v = Assert.IsType<VariableExpr>(parsed.Root);
        Assert.Equal(VariableKind.Fleet, v.Kind);
        Assert.Equal("output80", v.Name);
        Assert.Equal("mean", v.Property);
    }

    [Fact]
    public void The_evaluator_reads_the_value_and_is_E306_without_one()
    {
        var scope = new FormulaScope();
        scope.Unit[FleetAverages.Key("output80", "mean")] = new UnitAttributeValue("Fleet", FormulaValue.Of(4.0));
        Assert.Equal(2.0, Num("{fleet.output80.mean} / 2", scope), 12);
        Assert.Equal("E306", ErrorCode("{fleet.output90.mean}", scope));
    }

    [Fact]
    public void The_validator_allows_it_in_formulas_and_limits_only()
    {
        var tests = new Dictionary<string, bool> { ["output80"] = false, ["self"] = false, ["safety"] = true };
        FormulaCheck Check(string text, FormulaPart part) =>
            FormulaValidator.Validate(text, new ValidationContext(part, "self", Array.Empty<string>(), Array.Empty<string>(), tests));

        Assert.Empty(Check("{fleet.output80.mean}", FormulaPart.Formula).Errors);
        Assert.Empty(Check("{fleet.self.max}", FormulaPart.Max).Errors);
        Assert.Equal("F210", Assert.Single(Check("{fleet.output80.average}", FormulaPart.Formula).Errors).Code);
        Assert.Equal("F206", Assert.Single(Check("{fleet.nothing.mean}", FormulaPart.Formula).Errors).Code);
        Assert.Equal("F207", Assert.Single(Check("{fleet.safety.mean}", FormulaPart.Formula).Errors).Code);
        Assert.NotEmpty(Check("{fleet.output80.mean} > 1", FormulaPart.When).Errors);
        Assert.NotEmpty(Check("{fleet.output80.mean} > 1", FormulaPart.Applies).Errors);
    }

    [Fact]
    public void A_suite_that_reads_fleet_values_keeps_them_in_the_snapshot()
    {
        var definition = new SuiteDefinition();
        definition.Tests.Add(T("health", "abs({x} - {fleet.output80.mean})"));
        var keys = UnitAttributeReader.UsedKeys(definition);
        Assert.Contains(FleetAverages.Key("output80", "mean"), keys);

        var values = new Dictionary<string, UnitAttributeValue>
        {
            [FleetAverages.Key("output80", "mean")] = new("Fleet mean of output80", FormulaValue.Of(3.5))
        };
        var snapshot = UnitAttributeReader.ToSnapshot(values, keys);
        var back = UnitAttributeReader.FromSnapshot(snapshot, Modalities.XRayRoom);
        Assert.Equal(3.5, back[FleetAverages.Key("output80", "mean")].Value!.Value.Number);
    }
}
