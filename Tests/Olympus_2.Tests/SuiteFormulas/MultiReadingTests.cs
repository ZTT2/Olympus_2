using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>
/// The suite test evaluator over multi-reading inputs, Informational tests (Recorded), unit attributes and left-out
/// tests (Stage B spec §3, §4, §5).
/// </summary>
public class MultiReadingTests
{
    private static SuiteTest Multi(string id, string formula, string readings, string? kind = null, SuiteLimits? limits = null) => new()
    {
        Id = id, Name = "Test " + id, Formula = formula, Decimals = 2, Kind = kind ?? SuiteTest.Numeric, Limits = limits,
        Inputs = { new SuiteInput { Id = "x", Label = "Output", Readings = readings } }
    };

    private static IReadOnlyDictionary<string, string?> Readings(string id, params string?[] texts)
    {
        var values = new Dictionary<string, string?>();
        for (var i = 0; i < texts.Length; i++)
            if (texts[i] is not null) values[ReadingKeys.Key(id, i + 1)] = texts[i];
        return values;
    }

    private static SuiteTestResult Run(SuiteTest test, IReadOnlyDictionary<string, string?> values,
        IReadOnlyDictionary<string, UnitAttributeValue>? unit = null) =>
        SuiteTestEvaluator.Evaluate(test, values, NoConstants, null, false, unit);

    // ------------------------------------------------------------------ fixed count and "n"

    [Theory]
    [InlineData("{x.sum}", 6.0)]
    [InlineData("{x.average}", 2.0)]
    [InlineData("{x.count}", 3.0)]
    [InlineData("sum_(i=1)^(n) 1", 3.0)]
    [InlineData("sum_(i=1)^(n) {x.i}", 6.0)]
    public void A_fixed_count_input_with_every_reading_is_evaluated(string formula, double expected)
    {
        var result = Run(Multi("t", formula, "3"), Readings("x", "1", "2", "3"));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
        Assert.Equal(expected, result.Evaluation.Value);
        Assert.Null(result.Error);
    }

    [Theory]
    [InlineData("{x.sum}", 10.0)]
    [InlineData("{x.average}", 2.5)]
    [InlineData("{x.count}", 4.0)]
    [InlineData("sum_(i=1)^(n) 1", 4.0)]
    public void An_n_input_counts_up_to_the_highest_reading_entered(string formula, double expected)
    {
        var result = Run(Multi("t", formula, "n"), Readings("x", "1", "2", "3", "4"));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
        Assert.Equal(expected, result.Evaluation.Value);
    }

    [Fact]
    public void A_single_reading_input_still_uses_the_plain_key()
    {
        var result = Run(T("t", "{x}"), V("x=4"));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
        Assert.Equal(4.0, result.Evaluation.Value);
    }

    [Fact]
    public void A_reading_typed_with_a_comma_still_reads_in_a_comma_culture()
    {
        var previous = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var result = Run(Multi("t", "{x.sum}", "2"), Readings("x", "1,5", "2,5"));
            Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
            Assert.Equal(4.0, result.Evaluation.Value);
        }
        finally
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("{x.sum}")]
    [InlineData("{x.count}")]
    [InlineData("sum_(i=1)^(n) 1")]
    [InlineData("sum_(i=1)^(n) {x.i}")]
    public void An_n_input_with_no_readings_is_Incomplete_with_E301(string formula)
    {
        var result = Run(Multi("t", formula, "n"), new Dictionary<string, string?>());
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E301", result.Error?.Code);
    }

    [Theory]
    [InlineData("{x.sum}")]
    [InlineData("{x.count}")]
    [InlineData("sum_(i=1)^(n) 1")]
    public void A_hole_below_the_highest_reading_of_an_n_input_is_Incomplete_with_E301(string formula)
    {
        var result = Run(Multi("t", formula, "n"), Readings("x", "1", null, "3"));
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E301", result.Error?.Code);
    }

    [Fact]
    public void A_fixed_count_input_short_by_one_reading_is_Incomplete_with_E301()
    {
        var result = Run(Multi("t", "{x.sum}", "3"), Readings("x", "1", "2"));
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E301", result.Error?.Code);
    }

    [Fact]
    public void A_fixed_count_input_with_no_readings_is_Incomplete()
    {
        var result = Run(Multi("t", "{x.sum}", "2"), new Dictionary<string, string?>());
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E301", result.Error?.Code);
    }

    // ------------------------------------------------------------------ Informational and Recorded

    [Fact]
    public void An_informational_test_with_a_value_is_Recorded_and_keeps_its_stored_value()
    {
        var result = Run(Multi("t", "{x.average}", "2", SuiteTest.Informational), Readings("x", "1", "2"));
        Assert.Equal(TestStatus.Recorded, result.Evaluation.Status);
        Assert.Equal(1.5, result.Evaluation.Value);
        Assert.Equal(1.5, result.StoredValue);
        Assert.Equal(1.5, result.CompareValue);
        Assert.Null(result.LimitMin);
        Assert.Null(result.LimitMax);
        Assert.Null(result.Error);
    }

    [Fact]
    public void An_informational_test_does_not_read_limits()
    {
        var limits = new SuiteLimits { Max = "1" };
        var result = Run(Multi("t", "{x.average}", "2", SuiteTest.Informational, limits), Readings("x", "5", "7"));
        Assert.Equal(TestStatus.Recorded, result.Evaluation.Status);
        Assert.Null(result.LimitMax);
    }

    [Fact]
    public void An_informational_test_without_a_value_is_Incomplete()
    {
        var result = Run(Multi("t", "{x.average}", "2", SuiteTest.Informational), Readings("x", "1"));
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E301", result.Error?.Code);
    }

    [Fact]
    public void Recorded_counts_towards_the_Overall_result_like_Pass()
    {
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(new[] { TestStatus.Recorded }));
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.NotPerformed }));
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.Incomplete }));
        Assert.Equal(TestStatus.Fail, TestStatus.Overall(new[] { TestStatus.Recorded, TestStatus.Fail }));
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(new[] { TestStatus.NotPerformed }));
    }

    [Fact]
    public void A_numeric_test_with_no_limits_keeps_its_Pass()
    {
        var result = Run(T("t", "{x}"), V("x=3"));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
    }

    [Fact]
    public void A_test_that_reads_a_Recorded_result_sees_its_stored_value()
    {
        var info = Multi("a", "{x.average}", "2", SuiteTest.Informational);
        var reader = T("b", "{test.a.result} * 2", "y");
        var values = new Dictionary<string, IReadOnlyDictionary<string, string?>>
        {
            ["a"] = Readings("x", "1", "2"),
            ["b"] = V("y=1")
        };
        var results = SuiteTestEvaluator.EvaluateSuite(new[] { reader, info }, NoConstants, values).ToDictionary(r => r.TestId);
        Assert.Equal(TestStatus.Recorded, results["a"].Evaluation.Status);
        Assert.Equal(TestStatus.Pass, results["b"].Evaluation.Status);
        Assert.Equal(3.0, results["b"].Evaluation.Value);
    }

    // ------------------------------------------------------------------ unit attributes

    private static IReadOnlyDictionary<string, UnitAttributeValue> Unit(double? factor) => new Dictionary<string, UnitAttributeValue>
    {
        ["factor"] = new("Calibration factor", factor is { } f ? FormulaValue.Of(f) : null),
        ["kvpMax"] = new("Max tube potential", FormulaValue.Of(150.0))
    };

    [Fact]
    public void A_unit_attribute_can_be_used_in_a_formula()
    {
        var result = Run(T("t", "{x} * {unit.factor}"), V("x=4"), Unit(2.5));
        Assert.Equal(TestStatus.Pass, result.Evaluation.Status);
        Assert.Equal(10.0, result.Evaluation.Value);
    }

    [Fact]
    public void A_unit_attribute_can_be_used_in_a_limit()
    {
        var test = T("t", "{x}", max: "{unit.kvpMax}");
        var pass = Run(test, V("x=120"), Unit(1));
        Assert.Equal(TestStatus.Pass, pass.Evaluation.Status);
        Assert.Equal(150.0, pass.LimitMax);
        Assert.Equal(TestStatus.Fail, Run(test, V("x=160"), Unit(1)).Evaluation.Status);
    }

    [Fact]
    public void A_unit_attribute_without_a_value_gives_E310_and_Incomplete()
    {
        var result = Run(T("t", "{x} * {unit.factor}"), V("x=4"), Unit(null));
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E310", result.Error?.Code);
        Assert.Contains("Calibration factor", result.Error!.Message);
    }

    [Fact]
    public void A_unit_attribute_without_a_value_in_a_limit_gives_E310()
    {
        var result = Run(T("t", "{x}", max: "{unit.factor}"), V("x=4"), Unit(null));
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E310", result.Error?.Code);
    }

    // ------------------------------------------------------------------ left-out tests

    private static IReadOnlyList<SuiteTestResult> RunSuiteLeftOut(IReadOnlyList<SuiteTest> tests, Dictionary<string, IReadOnlyDictionary<string, string?>> values,
        params string[] leftOut) =>
        SuiteTestEvaluator.EvaluateSuite(tests, NoConstants, values, null, null, leftOut);

    [Fact]
    public void A_test_that_reads_a_left_out_test_is_Not_performed_with_E311()
    {
        var reader = T("b", "{test.gone.result} + {x}");
        var results = RunSuiteLeftOut(new[] { reader }, new() { ["b"] = V("x=1") }, "gone");
        var b = Assert.Single(results);
        Assert.Equal(TestStatus.NotPerformed, b.Evaluation.Status);
        Assert.Equal("E311", b.Error?.Code);
        Assert.False(b.MarkedNotPerformed);
        Assert.Null(b.StoredValue);
    }

    [Fact]
    public void A_left_out_read_wins_over_the_tests_own_empty_readings()
    {
        var reader = T("b", "{test.gone.result} + {x}");
        var results = RunSuiteLeftOut(new[] { reader }, new(), "gone");
        var b = Assert.Single(results);
        Assert.Equal(TestStatus.NotPerformed, b.Evaluation.Status);
        Assert.Equal("E311", b.Error?.Code);
    }

    [Fact]
    public void A_left_out_test_read_in_a_limit_is_Not_performed_with_E311()
    {
        var reader = T("b", "{x}", max: "{test.gone.result}");
        var b = Assert.Single(RunSuiteLeftOut(new[] { reader }, new() { ["b"] = V("x=1") }, "gone"));
        Assert.Equal(TestStatus.NotPerformed, b.Evaluation.Status);
        Assert.Equal("E311", b.Error?.Code);
    }

    [Fact]
    public void A_test_that_reads_a_test_that_reads_a_left_out_test_is_Not_performed_with_E311()
    {
        var b = T("b", "{test.gone.result} + {x}", name: "Second");
        var c = T("c", "{test.b.result} + {x}", name: "Third");
        var d = T("d", "{test.c.result}", name: "Fourth");
        var results = RunSuiteLeftOut(new[] { d, c, b }, new() { ["b"] = V("x=1"), ["c"] = V("x=1") }, "gone")
            .ToDictionary(r => r.TestId);
        foreach (var id in new[] { "b", "c", "d" })
        {
            Assert.Equal(TestStatus.NotPerformed, results[id].Evaluation.Status);
            Assert.Equal("E311", results[id].Error?.Code);
            Assert.False(results[id].MarkedNotPerformed);
        }

        // The name that comes through is the left-out test, not the direct parent.
        Assert.Equal("gone", results["c"].PropagatedFrom);
        Assert.Equal("gone", results["d"].PropagatedFrom);
    }

    [Fact]
    public void A_test_that_does_not_read_a_left_out_test_is_not_affected()
    {
        var a = T("a", "{x}");
        var results = RunSuiteLeftOut(new[] { a }, new() { ["a"] = V("x=1") }, "gone");
        Assert.Equal(TestStatus.Pass, Assert.Single(results).Evaluation.Status);
    }
}
