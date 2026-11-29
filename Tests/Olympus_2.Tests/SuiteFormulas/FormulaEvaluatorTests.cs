using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

public class FormulaEvaluatorTests
{
    // ------------------------------------------------------------------ operators

    [Fact]
    public void Arithmetic_follows_the_precedence_of_the_grammar()
    {
        Assert.Equal(7, Num("1 + 2 times 3"));
        Assert.Equal(9, Num("(1 + 2) * 3"));
        Assert.Equal(-4, Num("-2^2"));
        Assert.Equal(512, Num("2^3^2"));
        Assert.Equal(0.125, Num("2^-3"));
        Assert.Equal(2, Num("8 / 2 / 2"));
        Assert.Equal(6, Num("2 dot 3"));
        Assert.Equal(1, Num("--1"));
    }

    [Fact]
    public void Juxtaposition_multiplies_and_matches_the_fraction_reading()
    {
        var scope = ScopeOf(("a", 6), ("b", 4), ("c", 3));
        Assert.Equal(12, Num("2 {a}", scope));
        Assert.Equal(Num("{a} ({b} / {c})", scope), Num("{a} {b} / {c}", scope), 12);
        Assert.Equal(8, Num("{a} ({b} - 2) - 4", scope));
    }

    [Fact]
    public void Variables_read_the_reading_the_average_and_the_target()
    {
        var scope = Scope(("kv80", 82, 80));
        Assert.Equal(82, Num("{kv80}", scope));
        Assert.Equal(82, Num("{kv80.average}", scope));
        Assert.Equal(82, Num("{kv80.mean}", scope));
        Assert.Equal(80, Num("{kv80.target}", scope));
    }

    [Fact]
    public void Constants_and_numbers_are_read()
    {
        var scope = new FormulaScope();
        scope.Constants["k"] = 2.5;
        Assert.Equal(5, Num("{const.k} times 2", scope));
        Assert.Equal(0.001, Num("0.001"));
        Assert.Equal(1000, Num("1 times 10^3"));
    }

    [Fact]
    public void Functions_give_the_documented_values()
    {
        Assert.Equal(2.5, Num("frac(5, 2)"));
        Assert.Equal(3, Num("sqrt(9)"));
        Assert.Equal(3, Num("root(3, 27)"), 9);
        Assert.Equal(-3, Num("root(3, -27)"), 9);
        Assert.Equal(2, Num("root(2, 4)"), 9);
        Assert.Equal(4, Num("abs(-4)"));
        Assert.Equal(Math.E, Num("exp(1)"), 12);
        Assert.Equal(1, Num("ln(exp(1))"), 12);
        Assert.Equal(3, Num("log(1000)"), 12);
        Assert.Equal(-2, Num("min(3, -2, 7)"));
        Assert.Equal(7, Num("max(3, -2, 7)"));
        Assert.Equal(4, Num("mean(2, 4, 6)"));
        Assert.Equal(2, Num("sd(2, 4, 6)"), 12);
        Assert.Equal(5, Num("min(5)"));
    }

    [Fact]
    public void Worst_keeps_the_sign_of_the_largest_magnitude_and_the_first_on_a_tie()
    {
        Assert.Equal(-5, Num("worst(1, -5, 3)"));
        Assert.Equal(5, Num("worst(1, 5, -5)"));
        Assert.Equal(-5, Num("worst(-5, 5)"));
        Assert.Equal(1, FormulaEvaluator.Evaluate("worst(1, -5, 3)", new FormulaScope()).WorstIndex);
    }

    [Fact]
    public void Comparisons_are_exact_for_less_and_greater_and_tolerant_at_the_boundary()
    {
        Assert.True(Bool("5 <= 5.0000000005", Original()));
        Assert.True(Bool("5.0000000005 <= 5", Original()));
        Assert.False(Bool("5.000000002 <= 5", Original()));
        Assert.True(Bool("5 >= 5.0000000005", Original()));
        Assert.False(Bool("5 >= 5.000000002", Original()));
        Assert.False(Bool("5 < 5", Original()));
        Assert.True(Bool("4.9999999999 < 5", Original()));
        Assert.False(Bool("5 > 5", Original()));
        Assert.True(Bool("5.0000000001 > 5", Original()));
    }

    [Fact]
    public void Equality_is_relative_to_the_size_of_the_numbers()
    {
        Assert.True(Bool("1000000.0000001 = 1000000", Original()));
        Assert.False(Bool("1000000.01 = 1000000", Original()));
        Assert.True(Bool("0.0000000001 = 0", Original()));
        Assert.False(Bool("0.00000001 = 0", Original()));
        Assert.True(Bool("2 != 3", Original()));
        Assert.False(Bool("2 != 2.0000000001", Original()));
        Assert.True(Bool("2 eq 2", Original()));
        Assert.True(Bool("2 eq.not 3", Original()));
    }

    /// <summary>The two tests above pin the original formula rules (WP-69), which stored signed test sessions keep.</summary>
    private static FormulaScope Original() => new() { Rules = FormulaRuleSet.Original };

    [Fact]
    public void Logic_combines_comparisons()
    {
        Assert.True(Bool("1 < 2 and 2 < 3"));
        Assert.False(Bool("1 < 2 and 3 < 2"));
        Assert.True(Bool("3 < 2 or 1 < 2"));
        Assert.True(Bool("not 3 < 2"));
        Assert.False(Bool("not (1 < 2)"));
    }

    [Theory]
    [InlineData("frac", 2, 2)]
    [InlineData("sqrt", 1, 1)]
    [InlineData("root", 2, 2)]
    [InlineData("abs", 1, 1)]
    [InlineData("exp", 1, 1)]
    [InlineData("ln", 1, 1)]
    [InlineData("log", 1, 1)]
    [InlineData("min", 1, int.MaxValue)]
    [InlineData("max", 1, int.MaxValue)]
    [InlineData("mean", 1, int.MaxValue)]
    [InlineData("sd", 1, int.MaxValue)]
    [InlineData("worst", 1, int.MaxValue)]
    public void Every_function_accepts_exactly_its_argument_counts(string name, int min, int max)
    {
        Assert.Contains(name, FormulaFunctions.Names);
        Assert.NotNull(FormulaFunctions.ArityProblem(name, min - 1));
        Assert.Null(FormulaFunctions.ArityProblem(name, min));
        if (max == int.MaxValue) Assert.Null(FormulaFunctions.ArityProblem(name, 50));
        else
        {
            Assert.Null(FormulaFunctions.ArityProblem(name, max));
            Assert.NotNull(FormulaFunctions.ArityProblem(name, max + 1));
        }
    }
    // ------------------------------------------------------------------ evaluation errors

    [Fact]
    public void E301_an_empty_reading_names_the_input()
    {
        var result = Eval("{a} + 1", Scope(("a", null, null)));
        Assert.Equal("E301", result.Error!.Code);
        Assert.Contains("Reading \"Input a\" is empty", result.Error.Message);
    }

    [Fact]
    public void E302_division_by_zero_in_every_form()
    {
        Assert.Equal("E302", ErrorCode("1 / 0"));
        Assert.Equal("E302", ErrorCode("frac(1, 0)"));
        Assert.Equal("E302", ErrorCode("1 / (2 - 2)"));
        Assert.Equal("E302", ErrorCode("0^-1"));
        Assert.Equal("E302", ErrorCode("root(0, 4)"));
    }

    [Fact]
    public void E303_missing_target_names_the_input()
    {
        var result = Eval("{a.target} + 1", Scope(("a", 1, null)));
        Assert.Equal("E303", result.Error!.Code);
        Assert.Contains("No target for \"Input a\"", result.Error.Message);
    }

    [Fact]
    public void E304_sd_of_one_value()
    {
        Assert.Equal("E304", ErrorCode("sd(1)"));
    }

    [Fact]
    public void E305_results_that_are_not_finite_numbers()
    {
        Assert.Equal("E305", ErrorCode("sqrt(-1)"));
        Assert.Equal("E305", ErrorCode("ln(0)"));
        Assert.Equal("E305", ErrorCode("ln(-1)"));
        Assert.Equal("E305", ErrorCode("log(0)"));
        Assert.Equal("E305", ErrorCode("exp(1000)"));
        Assert.Equal("E305", ErrorCode("(-8)^0.5"));
        Assert.Equal("E305", ErrorCode("root(2, -4)"));
        Assert.Equal("E305", ErrorCode("10^400"));
    }

    [Fact]
    public void E306_and_E307_when_another_test_has_no_result()
    {
        var scope = new FormulaScope();
        scope.Tests["a"] = new TestOutcome("Output A", OutcomeState.Incomplete, null);
        scope.Tests["b"] = new TestOutcome("Output B", OutcomeState.NotPerformed, null);
        var missing = Eval("{test.a.result}", scope).Error!;
        Assert.Equal("E306", missing.Code);
        Assert.Equal("Needs the result of \"Output A\" first", missing.Message);
        var skipped = Eval("{test.b.result}", scope).Error!;
        Assert.Equal("E307", skipped.Code);
        Assert.Equal("Not performed: needs \"Output B\", which was not performed", skipped.Message);
        Assert.Equal("E306", ErrorCode("{test.zzz.result}", scope));
    }

    [Fact]
    public void Unvalidated_input_gives_E300_not_an_exception()
    {
        Assert.Equal("E300", ErrorCode("{nope}"));
        Assert.Equal("E300", ErrorCode("{result}"));
        Assert.Equal("E300", ErrorCode("1 + (2 < 3)"));
        Assert.Equal("E300", ErrorCode("not 1"));
        Assert.Equal("E300", ErrorCode("{const.zz}"));
        Assert.Equal("E300", ErrorCode("{a.avg}", ScopeOf(("a", 1))));
        Assert.Equal("E300", ErrorCode("max()"));
        Assert.Equal("F101", ErrorCode("1 +"));
    }

    [Fact]
    public void An_error_never_comes_with_a_value()
    {
        var result = Eval("1 / 0");
        Assert.Null(result.Value);
        Assert.False(result.Ok);
        Assert.Null(result.Number);
    }

    // ------------------------------------------------------------------ rounding (spec §4.4)

    [Fact]
    public void Result_is_compared_at_the_decimals_with_midpoints_to_even()
    {
        var down = Run(T("t", "{x}", decimals: 2, max: "0.12"), "x=0.125");
        Assert.Equal(0.12, down.CompareValue);
        Assert.Equal("Pass", down.Evaluation.Status);

        var up = Run(T("t", "{x}", decimals: 2, max: "0.37"), "x=0.375");
        Assert.Equal(0.38, up.CompareValue);
        Assert.Equal("Fail", up.Evaluation.Status);

        Assert.Equal(0.62, Run(T("t", "{x}", decimals: 2), "x=0.625").CompareValue);
    }

    [Fact]
    public void Result_is_stored_at_two_more_decimals()
    {
        var result = Run(T("t", "{x}", decimals: 2), "x=1.23456789");
        Assert.Equal(1.23, result.CompareValue);
        Assert.Equal(1.2346, result.StoredValue);
        Assert.Equal(1.23456789, result.Evaluation.Value!.Value, 12);
    }

    [Fact]
    public void Stored_midpoints_also_go_to_even()
    {
        var result = Run(T("t", "{x}", decimals: 0), "x=0.125");
        Assert.Equal(0, result.CompareValue);
        Assert.Equal(0.12, result.StoredValue);
    }

    [Fact]
    public void Decimals_default_to_two()
    {
        var test = new Olympus_2.Models.Testing.Suites.SuiteTest { Id = "t", Name = "T", Formula = "{x}", Inputs = { new() { Id = "x", Label = "X" } } };
        var result = Run(test, "x=3.14159");
        Assert.Equal(3.14, result.CompareValue);
        Assert.Equal(3.1416, result.StoredValue);
    }

    [Fact]
    public void Decimals_are_clamped_to_zero_to_six_and_stored_to_eight()
    {
        var high = Run(T("t", "{x}", decimals: 9), "x=1.123456789123");
        Assert.Equal(1.123457, high.CompareValue);
        Assert.Equal(1.12345679, high.StoredValue);
        Assert.Equal(1, Run(T("t", "{x}", decimals: -3), "x=1.4").CompareValue);
    }

    [Fact]
    public void Limits_allow_one_billionth_at_the_boundary_and_are_not_rounded()
    {
        Assert.Equal("Pass", Run(T("t", "{x}", decimals: 2, max: "4.9999999995"), "x=5").Evaluation.Status);
        Assert.Equal("Fail", Run(T("t", "{x}", decimals: 2, max: "4.999999998"), "x=5").Evaluation.Status);
        Assert.Equal("Pass", Run(T("t", "{x}", decimals: 2, min: "5.0000000005"), "x=5").Evaluation.Status);
        Assert.Equal("Fail", Run(T("t", "{x}", decimals: 2, min: "5.000000002"), "x=5").Evaluation.Status);
        var unrounded = Run(T("t", "{x}", decimals: 0, max: "2.6"), "x=2.6");
        Assert.Equal(2.6, unrounded.LimitMax);
        Assert.Equal("Fail", unrounded.Evaluation.Status);   // 2.6 rounds to 3 at 0 decimals, and 3 > 2.6
    }

    [Fact]
    public void Evaluated_limits_are_stored_and_open_limits_stay_null()
    {
        var result = Run(T("t", "{x}", min: "-5", max: "2 times 2.5"), "x=1");
        Assert.Equal((-5.0, 5.0), (result.LimitMin!.Value, result.LimitMax!.Value));
        var open = Run(T("t", "{x}", max: "3"), "x=1");
        Assert.Null(open.LimitMin);
        Assert.Equal(3, open.LimitMax);
    }

    [Fact]
    public void A_pass_formula_decides_over_result_and_stores_no_limits()
    {
        var test = T("t", "{x}", pass: "abs({result}) <= 2 or {result} = 10");
        Assert.Equal("Pass", Run(test, "x=-1.5").Evaluation.Status);
        Assert.Equal("Pass", Run(test, "x=10").Evaluation.Status);
        var failed = Run(test, "x=5");
        Assert.Equal("Fail", failed.Evaluation.Status);
        Assert.Null(failed.LimitMin);
        Assert.Null(failed.LimitMax);
    }

    [Fact]
    public void A_test_without_limits_passes_once_it_has_a_result()
    {
        Assert.Equal("Pass", Run(T("t", "{x}"), "x=123").Evaluation.Status);
    }

    [Fact]
    public void Result_in_limits_is_the_compared_value()
    {
        var result = Run(T("t", "{x}", decimals: 1, max: "{result}"), "x=1.04");
        Assert.Equal(1.0, result.LimitMax);
        Assert.Equal("Pass", result.Evaluation.Status);
    }

    [Fact]
    public void Missing_readings_leave_the_test_incomplete_with_todays_wording()
    {
        var test = T("t", "{a} + {b}", "a,b");
        var none = Run(test);
        Assert.Equal(("Incomplete", "No readings entered yet."), (none.Evaluation.Status, none.Evaluation.Detail));
        var one = Run(test, "a=1");
        Assert.Equal("1 of 2 readings still to enter.", one.Evaluation.Detail);
        Assert.Equal("E301", one.Error!.Code);
        Assert.Equal("Incomplete", Run(test, "a=1", "b=abc").Evaluation.Status);
    }

    [Fact]
    public void An_unused_input_still_has_to_be_read()
    {
        Assert.Equal("Incomplete", Run(T("t", "{a}", "a,b"), "a=1").Evaluation.Status);
    }

    [Fact]
    public void A_formula_error_makes_the_test_incomplete_with_its_message()
    {
        var result = Run(T("t", "1 / {x}"), "x=0");
        Assert.Equal("Incomplete", result.Evaluation.Status);
        Assert.Equal("Division by zero", result.Evaluation.Detail);
        Assert.Equal("E302", result.Error!.Code);
        Assert.Null(result.Evaluation.Value);
        Assert.Null(result.StoredValue);
        Assert.Equal("Incomplete", Run(T("t", "1 +"), "x=1").Evaluation.Status);
        Assert.Equal("Incomplete", Run(T("t", null), "x=1").Evaluation.Status);
    }

    [Fact]
    public void A_limit_that_cannot_be_evaluated_makes_the_test_incomplete()
    {
        Assert.Equal("E302", Run(T("t", "{x}", max: "1 / 0"), "x=1").Error!.Code);
        Assert.Equal("Incomplete", Run(T("t", "{x}", pass: "{result} + 1"), "x=1").Evaluation.Status);
    }

    [Fact]
    public void Worst_names_the_input_that_won_when_it_uses_one_input()
    {
        var test = T("t", "worst({a} - 10, {b} - 10, {c} - 10)", "a,b,c");
        var result = Run(test, "a=11", "b=7", "c=10");
        Assert.Equal(-3, result.Evaluation.Value);
        Assert.Equal("Worst: Reading b", result.Evaluation.Detail);
        Assert.Empty(Run(T("t", "worst({a} + {b}, 1)", "a,b"), "a=5", "b=5").Evaluation.Detail);
        Assert.Empty(Run(T("t", "{a} - 10", "a"), "a=11").Evaluation.Detail);
    }

    [Fact]
    public void Checklist_tests_pass_when_no_item_fails()
    {
        var test = Checklist("c", "i1", "i2", "i3");
        Assert.Equal("Pass", Run(test, "i1=Pass", "i2=N/A", "i3=Pass").Evaluation.Status);
        Assert.Equal("Fail", Run(test, "i1=Pass", "i2=Fail").Evaluation.Status);
        var open = Run(test, "i1=Pass");
        Assert.Equal(("Incomplete", "2 of 3 items not checked yet."), (open.Evaluation.Status, open.Evaluation.Detail));
        Assert.Null(open.Evaluation.Value);
        Assert.Null(open.StoredValue);
    }

    [Fact]
    public void A_target_changed_in_the_session_replaces_the_nominal()
    {
        var test = T("t", "{x} - {x.target}");
        test.Inputs[0].Nominal = 80;
        Assert.Equal(2, Run(test, "x=82").Evaluation.Value);
        Assert.Equal(7, Run(test, "x=82", "x:target=75").Evaluation.Value);
    }

    [Fact]
    public void Suite_constants_are_available_to_formulas_and_limits()
    {
        var test = T("t", "{x} times {const.k}", max: "{const.k} times 10");
        var result = SuiteTestEvaluator.Evaluate(test, V("x=3"), new[] { new Olympus_2.Models.Testing.Suites.SuiteConstant { Id = "k", Value = 2 } });
        Assert.Equal(6, result.Evaluation.Value);
        Assert.Equal(20, result.LimitMax);
    }

    [Theory]
    [InlineData("{x}", "NaN")]
    [InlineData("{x}", "Infinity")]
    [InlineData("{x}", "-Infinity")]
    [InlineData("{x}", "1e400")]
    [InlineData("abs({x})", "NaN")]
    [InlineData("abs({x})", "1e400")]
    [InlineData("max({x}, 1)", "NaN")]
    [InlineData("max({x}, 1)", "Infinity")]
    [InlineData("max({x}, 1)", "1e400")]
    public void A_result_that_is_not_finite_is_incomplete_with_E305(string formula, string reading)
    {
        var result = Run(T("t", formula, max: "10"), "x=" + reading);
        Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
        Assert.Equal("E305", result.Error!.Code);
        Assert.Null(result.Evaluation.Value);
        Assert.Null(result.StoredValue);
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e400")]
    public void A_limit_that_is_not_finite_is_incomplete_with_E305(string reading)
    {
        var maxResult = Run(T("t", "{x}", "x,y", max: "{y}"), "x=1", "y=" + reading);
        Assert.Equal(TestStatus.Incomplete, maxResult.Evaluation.Status);
        Assert.Equal("E305", maxResult.Error!.Code);
        var minResult = Run(T("t", "{x}", "x,y", min: "{y}"), "x=1", "y=" + reading);
        Assert.Equal(TestStatus.Incomplete, minResult.Evaluation.Status);
        Assert.Equal("E305", minResult.Error!.Code);
    }

    [Fact]
    public void A_min_or_max_that_is_true_or_false_is_incomplete_with_E300()
    {
        foreach (var test in new[] { T("t", "{x}", max: "{x} < 5"), T("t", "{x}", min: "{x} < 5") })
        {
            var result = Run(test, "x=1");
            Assert.Equal(TestStatus.Incomplete, result.Evaluation.Status);
            Assert.Equal("E300", result.Error!.Code);
        }
    }

    [Fact]
    public void Marked_not_performed_skips_the_formula()
    {
        var result = SuiteTestEvaluator.Evaluate(T("t", "{x}"), V("x=1"), NoConstants, null, notPerformed: true);
        Assert.Equal(TestStatus.NotPerformed, result.Evaluation.Status);
        Assert.True(result.MarkedNotPerformed);
        Assert.Null(result.Evaluation.Value);
    }
}
