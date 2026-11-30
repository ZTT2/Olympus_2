using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

public class LegacyProtocolMapperTests
{
    private static TestProtocol ProtocolWith(params TestDefinition[] tests) =>
        new() { UnitType = Modalities.CT, Name = "Sample", Version = 3, Tests = tests.ToList() };

    private static TestDefinition Test(string id, string method, params (string Id, double? Nominal)[] inputs) => new()
    {
        Id = id, Name = "Test " + id, Method = method,
        Inputs = inputs.Select(i => new TestInput { Id = i.Id, Label = "Input " + i.Id, Nominal = i.Nominal }).ToList()
    };

    private static SuiteTest MapOne(TestDefinition test)
    {
        var result = LegacyProtocolMapper.Map(ProtocolWith(test));
        Assert.Null(result.FailureReason);
        return Assert.Single(result.Definition!.Tests);
    }

    [Fact]
    public void Value_is_the_reading_for_one_input_and_the_mean_for_several()
    {
        Assert.Equal("{a}", MapOne(Test("t", "value", ("a", null))).Formula);
        Assert.Equal("mean({a}, {b}, {c})", MapOne(Test("t", "value", ("a", null), ("b", null), ("c", null))).Formula);
    }

    [Fact]
    public void PercentError_is_the_worst_percentage_error_and_needs_no_worst_for_one_input()
    {
        Assert.Equal("({kv80} - {kv80.target}) / {kv80.target} times 100",
            MapOne(Test("t", "percentError", ("kv80", 80))).Formula);
        Assert.Equal("worst(({a} - {a.target}) / {a.target} times 100, ({b} - {b.target}) / {b.target} times 100)",
            MapOne(Test("t", "percentError", ("a", 80), ("b", 100))).Formula);
    }

    [Fact]
    public void Deviation_is_the_worst_difference_from_the_target()
    {
        Assert.Equal("{a} - {a.target}", MapOne(Test("t", "deviation", ("a", 5))).Formula);
        Assert.Equal("worst({a} - {a.target}, {b} - {b.target})", MapOne(Test("t", "deviation", ("a", 5), ("b", 6))).Formula);
    }

    [Fact]
    public void Cov_is_the_standard_deviation_over_the_mean()
    {
        Assert.Equal("sd({a}, {b}, {c}) / mean({a}, {b}, {c})", MapOne(Test("t", "cov", ("a", 1), ("b", 1), ("c", 1))).Formula);
    }

    [Fact]
    public void Linearity_is_written_out_over_the_reading_per_target()
    {
        const string p = "{a} / {a.target}, {b} / {b.target}";
        Assert.Equal($"(max({p}) - min({p})) / (max({p}) + min({p}))",
            MapOne(Test("t", "linearity", ("a", 10), ("b", 20))).Formula);
    }

    [Fact]
    public void Checklist_becomes_a_checklist_test_without_formula_or_limits()
    {
        var test = Test("lights", "checklist", ("a", null), ("b", null));
        test.Limits = new TestLimits { Min = 1, Max = 2 };
        var mapped = MapOne(test);
        Assert.Equal(SuiteTest.Checklist, mapped.Kind);
        Assert.True(mapped.IsChecklist);
        Assert.Null(mapped.Formula);
        Assert.Null(mapped.Limits);
        Assert.Equal(2, mapped.Inputs.Count);
    }

    [Fact]
    public void Limits_become_plain_number_formulas_and_open_limits_stay_open()
    {
        var test = Test("t", "value", ("a", null));
        test.Limits = new TestLimits { Min = -5, Max = 0.1 };
        Assert.Equal("-5", MapOne(test).Limits!.Min);
        Assert.Equal("0.1", MapOne(test).Limits!.Max);

        test.Limits = new TestLimits { Min = 2.9 };
        Assert.Equal("2.9", MapOne(test).Limits!.Min);
        Assert.Null(MapOne(test).Limits!.Max);

        test.Limits = new TestLimits { Max = 0.0000001 };   // no exponent: the formula grammar has none
        Assert.Equal("0.0000001", MapOne(test).Limits!.Max);

        test.Limits = null;
        Assert.Null(MapOne(test).Limits);
    }

    [Fact]
    public void Header_and_test_text_are_copied_unchanged()
    {
        var protocol = ProtocolWith(Test("t", "value", ("a", 4)));
        protocol.Description = "Desc";
        protocol.Equipment = new List<string> { "Phantom" };
        protocol.GeneralNotes = new List<string> { "Note" };
        var test = protocol.Tests[0];
        test.Section = "Generator"; test.Reference = "AAPM 74"; test.Criteria = "Within 5 %"; test.ResultUnit = "%";
        test.Walkthrough.Purpose = "Why"; test.Walkthrough.Steps.Add(new WalkthroughStep { Text = "Step" });
        test.Walkthrough.ManufacturerNotes.Add(new ManufacturerNote { Make = "Siemens", Note = "Hint" });

        var definition = LegacyProtocolMapper.Map(protocol).Definition!;
        Assert.Equal(new[] { "Phantom" }, definition.Equipment);
        Assert.Equal(new[] { "Note" }, definition.GeneralNotes);
        Assert.Empty(definition.Overrides);                           // manufacturer notes stay walkthrough content
        var mapped = definition.Tests[0];
        Assert.Equal("Generator", mapped.Section);
        Assert.Equal("AAPM 74", mapped.Reference);
        Assert.Equal("Within 5 %", mapped.Criteria);
        Assert.Equal("%", mapped.ResultUnit);
        Assert.Equal("Why", mapped.Walkthrough.Purpose);
        Assert.Equal("Siemens", Assert.Single(mapped.Walkthrough.ManufacturerNotes).Make);
        Assert.Equal(4, mapped.Inputs[0].Nominal);
    }

    [Fact]
    public void Sample_style_is_set_for_linearity_and_cov_only()
    {
        TestDefinition WithSample(string method, params (string, double?)[] inputs)
        {
            var t = Test("t", method, inputs);
            t.Sample = new TestSample { Spread = 0.02, Bias = 0.01, Absolute = true, Scale = 2 };
            return t;
        }

        var lin = MapOne(WithSample("linearity", ("a", 1), ("b", 2))).Sample!;
        Assert.Equal(SuiteSample.LinearityStyle, lin.Style);
        Assert.Equal((0.02, 0.01, true, 2.0), (lin.Spread, lin.Bias, lin.Absolute, lin.Scale));
        Assert.Equal(SuiteSample.RepeatStyle, MapOne(WithSample("cov", ("a", 1), ("b", 2))).Sample!.Style);
        Assert.Null(MapOne(WithSample("value", ("a", 1))).Sample!.Style);
        Assert.Null(MapOne(Test("t", "value", ("a", 1))).Sample);
    }

    [Theory]
    [InlineData(-3, 0)]
    [InlineData(9, 6)]
    public void Decimals_outside_zero_to_six_are_clamped_with_a_warning_not_a_failure(int decimals, int expected)
    {
        var test = Test("t", "value", ("a", null));
        test.Decimals = decimals;
        var result = LegacyProtocolMapper.Map(ProtocolWith(test));
        Assert.Null(result.FailureReason);
        Assert.Equal(expected, result.Definition!.Tests[0].Decimals);
        Assert.Contains("clamped", Assert.Single(result.Warnings));
    }

    [Fact]
    public void An_id_that_breaks_the_pattern_is_a_fallback_reason()
    {
        foreach (var id in new[] { "Bad", "1st", "has_underscore", "has-dash", new string('a', 41) })
            Assert.Contains("^[a-z][A-Za-z0-9]*$", LegacyProtocolMapper.Map(ProtocolWith(Test(id, "value", ("a", null)))).FailureReason);

        var input = LegacyProtocolMapper.Map(ProtocolWith(Test("ok", "value", ("Bad_Input", null))));
        Assert.Contains("input id in test 'ok'", input.FailureReason);
        Assert.Null(input.Definition);
    }

    [Fact]
    public void A_reserved_word_is_a_fallback_reason()
    {
        Assert.Contains("reserved word", LegacyProtocolMapper.Map(ProtocolWith(Test("ok", "value", ("result", null)))).FailureReason);
        Assert.Contains("reserved word", LegacyProtocolMapper.Map(ProtocolWith(Test("test", "value", ("a", null)))).FailureReason);
    }

    [Fact]
    public void Ids_that_differ_only_by_case_are_a_fallback_reason()
    {
        var tests = ProtocolWith(Test("abc", "value", ("a", null)), Test("aBc", "value", ("a", null)));
        Assert.Contains("differ only by case", LegacyProtocolMapper.Map(tests).FailureReason);

        var inputs = LegacyProtocolMapper.Map(ProtocolWith(Test("t", "value", ("kv", null), ("kV", null))));
        Assert.Contains("input ids 'kv' that differ only by case", inputs.FailureReason);
    }

    [Fact]
    public void An_unknown_method_is_a_fallback_reason()
    {
        Assert.Contains("unknown method 'magic'", LegacyProtocolMapper.Map(ProtocolWith(Test("t", "magic", ("a", null)))).FailureReason);
    }

    [Theory]
    [InlineData(0.30000000000000004, "0.30000000000000004")]
    [InlineData(1e-30, "0.000000000000000000000000000001")]
    [InlineData(-2.5e-8, "-0.000000025")]
    [InlineData(1.5e30, "1500000000000000000000000000000")]
    [InlineData(123456.789, "123456.789")]
    public void Limit_numbers_round_trip_exactly_without_an_exponent(double limit, string expected)
    {
        var test = Test("t", "value", ("a", null));
        test.Limits = new TestLimits { Max = limit };
        var text = MapOne(test).Limits!.Max;
        Assert.Equal(expected, text);
        Assert.Equal(limit, double.Parse(text!, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void An_input_nominal_value_that_is_not_finite_is_a_fallback_reason()
    {
        var result = LegacyProtocolMapper.Map(ProtocolWith(Test("t", "value", ("a", double.NaN))));
        Assert.Contains("nominal value that isn't a finite number", result.FailureReason);
        Assert.Null(result.Definition);
    }

    [Fact]
    public void A_blank_section_becomes_General()
    {
        var test = Test("t", "value", ("a", null));
        test.Section = "  ";
        Assert.Equal("General", MapOne(test).Section);
    }

    [Fact]
    public void A_limit_that_is_not_finite_is_a_fallback_reason()
    {
        var test = Test("t", "value", ("a", null));
        test.Limits = new TestLimits { Max = double.PositiveInfinity };
        Assert.Contains("isn't a finite number", LegacyProtocolMapper.Map(ProtocolWith(test)).FailureReason);
        test.Limits = new TestLimits { Min = double.NaN };
        Assert.Contains("isn't a finite number", LegacyProtocolMapper.Map(ProtocolWith(test)).FailureReason);
    }

    [Theory]
    [InlineData("linearity")]
    [InlineData("cov")]
    public void Linearity_and_cov_with_fewer_than_two_inputs_are_a_fallback_reason(string method)
    {
        var result = LegacyProtocolMapper.Map(ProtocolWith(Test("t", method, ("a", 1))));
        Assert.Contains("needs at least two inputs", result.FailureReason);
        Assert.Null(result.Definition);
    }

    [Fact]
    public void Every_built_in_protocol_maps_to_126_tests_with_valid_ids()
    {
        var total = 0;
        foreach (var modality in Modalities.All)
        {
            var result = LegacyProtocolMapper.Map(TestProtocolService.Default(modality)!);
            Assert.True(result.FailureReason is null, $"{modality}: {result.FailureReason}");
            Assert.Empty(result.Warnings);
            total += result.Definition!.Tests.Count;
            foreach (var test in result.Definition.Tests)
                Assert.Equal(test.IsChecklist, test.Formula is null);
        }

        Assert.Equal(Modalities.All.Sum(m => TestProtocolService.Default(m)!.Tests.Count), total);
        Assert.Equal(126, total);
    }

    [Fact]
    public void A_definition_survives_its_own_json()
    {
        var definition = LegacyProtocolMapper.Map(TestProtocolService.Default(Modalities.CT)!).Definition!;
        definition.Constants.Add(new SuiteConstant { Id = "mmAlPerMmCu", Value = 30.5, Label = "mm Al per mm Cu" });
        definition.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens", Note = "All Siemens",
            Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = definition.Tests[0].Id, Set = System.Text.Json.Nodes.JsonNode.Parse("{\"limits\":{\"max\":\"4\"}}")!.AsObject() } }
        });

        var json = definition.ToJson();
        var back = SuiteDefinition.FromJson(json);
        Assert.Equal(json, back.ToJson());
        Assert.Equal(definition.Tests.Count, back.Tests.Count);
        Assert.Equal("4", back.Overrides[0].Ops[0].Set!["limits"]!["max"]!.GetValue<string>());
        Assert.Equal(30.5, back.Constants[0].Value);
        Assert.DoesNotContain("\n", json);                                   // canonical: no whitespace
    }
}
