// Ported from Tests/Olympus_2.Tests/Formulas/FormulaEvaluatorTests.cs and FormulaFunctionsTests.cs (the old engine).
//
// Not ported: FormulaFunctionsTests.Empty_list_is_a_problem_naming_the_function: the suite engine has no list entry point
//   (FormulaFunctions.Invoke is gone); an empty input in a formula gives E301 before any function is called.
// Ported: FormulaFunctionsTests.Six_legacy_methods_match_TestEvaluator: still compares the helpers with Models/Testing/TestEvaluator,
//   which still exists; the helpers are reached through InputSlot with a list of readings (see the end of this file).
// Partly ported: FormulaFunctionsTests.Library_lists_every_function_with_a_description: the suite table has no signature,
//   no description lookup by object and no TryGet; the names and the descriptions (FormulaGuide.DescriptionFor) are checked.
// Partly ported: FormulaFunctionsTests.Linfit_returns_a_list_of_three: a list cannot be read directly in a formula, so the
//   three values are checked through the _1, _2 and _3 subscripts.
// Partly ported: FormulaFunctionsTests.Unknown_function_is_a_problem_with_suggestion: an unknown name is F103 at parse
//   time; the suite parser gives no "did you mean" suggestion, so only the code and the name are asserted.
//
// Changed expectations (documented differences, not bugs):
//   * Unit_attribute_text_compares_with_string: "ge" equals "GE" (text comparison ignores case, Stage B spec §5).
//   * N_inside_a_big_operator_is_the_count_of_the_first_input: n is the reading count of the test's first multi-reading
//     input (x, 3 readings); a sum to n over {y.i} (4 readings) is E312 (Stage B spec §2.5).
//   * Linearity: opposite readings with max + min = 0 are E302 (Stage A spec: no longer 0).
//   * N_outside_a_big_operator_keeps_the_symbol_problem: a bare n outside a big operator is F101 (variables need braces),
//     reported by the parser, not E300.
//   * Bare pi and the other Greek words are E300 on evaluation ("has no value here - use {const.pi}"), not F103.
//   * Wrong argument counts and unknown functions are E300 and F103 in the suite engine, with the same wording as the table.
using System.Globalization;
using LegacyTesting = Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

public class PortedEvaluatorTests
{
    /// <summary>Adds an input with its readings (a single reading when there is one) and its target.</summary>
    private static FormulaScope WithInput(FormulaScope scope, string id, double? target, params double?[] readings)
    {
        scope.Inputs[id] = new InputSlot(id, "Input " + id, readings, target, readings.Length > 1 ? "n" : "1");
        return scope;
    }

    /// <summary>A scope holding one input.</summary>
    private static FormulaScope Inputs(string id, double? target, params double?[] readings) =>
        WithInput(new FormulaScope(), id, target, readings);

    private static FormulaScope Readings123() => Inputs("x", null, 1, 2, 3);

    /// <summary>Sets a test's result: null is an incomplete test, a value is a test with a stored result.</summary>
    private static void WithResult(FormulaScope scope, string id, double? value) =>
        scope.Tests[id] = new TestOutcome(id, value is null ? OutcomeState.Incomplete : OutcomeState.Value, value);

    private static void Near(double expected, string formula, FormulaScope? scope = null, int precision = 9) =>
        Assert.Equal(expected, Num(formula, scope), precision);

    /// <summary>The error a formula stops with; fails the test when the formula evaluates.</summary>
    private static FormulaError Failure(string formula, FormulaScope? scope = null)
    {
        var result = Eval(formula, scope);
        Assert.False(result.Ok, $"{formula} unexpectedly evaluated");
        Assert.NotNull(result.Error);
        return result.Error!;
    }

    // ------------------------------------------------------------------ evaluator

    [Fact]
    public void Percent_error_long_form()
    {
        var scope = Inputs("kvp80", 80, 82);
        Near(2.5, "({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100", scope, 10);
    }

    [Theory]
    [InlineData("average", 2.0)]
    [InlineData("sd", 1.0)]
    [InlineData("min", 1.0)]
    [InlineData("max", 3.0)]
    [InlineData("range", 2.0)]
    [InlineData("sum", 6.0)]
    [InlineData("count", 3.0)]
    [InlineData("median", 2.0)]
    [InlineData("first", 1.0)]
    [InlineData("last", 3.0)]
    [InlineData("worst", 3.0)]
    public void Input_properties(string prop, double expected)
    {
        Near(expected, "{x." + prop + "}", Readings123(), 10);
    }

    [Fact]
    public void Worst_keeps_sign()
    {
        Near(-4, "{x.worst}", Inputs("x", null, -4, 3), 10);
    }

    [Fact]
    public void Median_of_even_count_is_mean_of_middle_two()
    {
        Near(2.5, "{x.median}", Inputs("x", null, 4, 1, 3, 2), 10);
    }

    [Fact]
    public void Cov_is_sd_over_mean()
    {
        Near(Math.Sqrt(2) / 3.0, "{x.cov}", Inputs("x", null, 2, 4), 10);
    }

    [Fact]
    public void Sd_needs_two_readings()
    {
        Assert.Equal("E304", Failure("{x.sd}", Inputs("x", null, 5)).Code);
    }

    [Fact]
    public void Index_and_out_of_range()
    {
        Near(2.0, "{x.2}", Readings123(), 10);
        var problem = Failure("{x.5}", Readings123());
        Assert.Equal("E308", problem.Code);
        Assert.Contains("\"Input x\"", problem.Message);
        Assert.Contains("reading 5 is needed", problem.Message);
    }

    [Fact]
    public void Index_variable_outside_sum_is_a_problem()
    {
        var problem = Failure("{x.i}", Readings123());
        Assert.Equal("E300", problem.Code);
        Assert.Contains("sum or product", problem.Message);
    }

    [Fact]
    public void Missing_reading_and_missing_target_are_problems()
    {
        var scope = Inputs("kvp80", null);
        Assert.Equal("E301", ErrorCode("{kvp80.average}", scope));
        Assert.Equal("E303", ErrorCode("{kvp80.target}", scope));
        Near(0.0, "{kvp80.count}", scope, 10);
    }

    [Fact]
    public void Waiting_on_another_test()
    {
        var scope = new FormulaScope();
        WithResult(scope, "hvl", null);
        var problem = Failure("{test.hvl.result} + 1", scope);
        Assert.Equal("E306", problem.Code);
        Assert.Contains("\"hvl\"", problem.Message);
    }

    [Fact]
    public void Test_result_is_used_when_present()
    {
        var scope = new FormulaScope();
        WithResult(scope, "hvl", 3.5);
        Near(7.0, "{test.hvl.result} times 2", scope, 10);
    }

    [Fact]
    public void Division_by_zero_is_a_problem_not_infinity()
    {
        var scope = new FormulaScope();
        Assert.Equal("E302", ErrorCode("1 / 0", scope));
        Assert.Equal("E302", ErrorCode("0 / 0", scope));
    }

    [Fact]
    public void Comparisons_are_inclusive_and_logic_works()
    {
        var scope = WithInput(Inputs("a", null, 5), "b", null, 1);
        Assert.True(Bool("{a.average} <= 5 and not ({b.average} > 1)", scope));
        Assert.False(Bool("{a.average} >= 6 or {b.average} > 1", scope));
    }

    [Fact]
    public void And_needs_true_false_values()
    {
        Assert.Equal("E300", ErrorCode("1 and 2", new FormulaScope()));
    }

    [Fact]
    public void Cases_picks_first_true_then_otherwise()
    {
        const string formula = "cases(1 \"if\" {a.average} < 3, 2 \"if\" {a.average} < 10, 3 \"otherwise\")";
        Near(2.0, formula, Inputs("a", null, 5), 10);
        Near(3.0, formula, Inputs("a", null, 50), 10);
    }

    [Fact]
    public void Cases_without_a_match_is_a_problem()
    {
        var problem = Failure("cases(1 \"if\" {a.average} < 3)", Inputs("a", null, 50));
        Assert.Equal("E313", problem.Code);
        Assert.Equal("No case applies", problem.Message);
    }

    [Fact]
    public void Unit_attribute_text_compares_with_string()
    {
        var scope = new FormulaScope();
        scope.Unit["make"] = new UnitAttributeValue("Make", FormulaValue.Of("GE"));
        Assert.True(Bool("{unit.make} = \"GE\"", scope));
        Assert.False(Bool("{unit.make} != \"GE\"", scope));
        // Changed: text comparison ignores case (Stage B spec §5), so "ge" equals "GE".
        Assert.True(Bool("{unit.make} = \"ge\"", scope));
    }

    [Fact]
    public void Unit_attribute_bool_works_with_logic()
    {
        var scope = new FormulaScope();
        scope.Unit["digital"] = new UnitAttributeValue("Digital", FormulaValue.Of(true));
        Assert.False(Bool("not {unit.digital}", scope));
    }

    [Fact]
    public void Bare_greek_word_is_a_problem()
    {
        var problem = Failure("pi times 2", new FormulaScope());
        Assert.Equal("E300", problem.Code);
        Assert.Contains("{const.pi}", problem.Message);
    }

    [Fact]
    public void Constants_resolve()
    {
        Near(Math.PI * 2, "{const.pi} times 2", new FormulaScope(), 10);
    }

    [Fact]
    public void Juxtaposition_and_unicode_input_evaluate()
    {
        var scope = Inputs("x", null, 2);
        Near(4.0, "2 {x.average}", scope, 10);
        Near(4.0, "2 × {x.average}", scope, 10);
    }

    [Fact]
    public void Subscript_indexes_a_list_and_superscript_powers()
    {
        Near(3.0, "{x}_3", Readings123(), 10);
        Near(4.0, "{x}_2^2", Readings123(), 10);
        Assert.Equal("E300", ErrorCode("{x}_5", Readings123()));
    }

    [Fact]
    public void Single_element_list_acts_as_number()
    {
        Near(14.0, "{x} times 2", Inputs("x", null, 7), 10);
    }

    [Fact]
    public void Unknown_references_are_problems()
    {
        var scope = new FormulaScope();
        var unknownInput = Failure("{nope.average}", scope);
        Assert.Equal("E300", unknownInput.Code);
        Assert.Contains("nope", unknownInput.Message);
        var unknownTest = Failure("{test.nope.result}", scope);
        Assert.Equal("E306", unknownTest.Code);
        Assert.Contains("\"nope\"", unknownTest.Message);
        var unknownConstant = Failure("{const.nope}", scope);
        Assert.Equal("E300", unknownConstant.Code);
        Assert.Contains("nope", unknownConstant.Message);
    }

    [Fact]
    public void Parse_errors_become_problems()
    {
        Assert.False(FormulaEvaluator.Evaluate("1 +", new FormulaScope()).Ok);
        Assert.Equal("F101", ErrorCode("1 +"));
    }

    [Fact]
    public void Property_overload_uses_input_as_the_id()
    {
        // The old Property(InputValues, …) entry point is gone; the same case runs as a formula on an input called "input".
        Assert.Equal("E304", ErrorCode("{input.sd}", Inputs("input", null, 1)));
    }

    [Fact]
    public void Long_flat_chain_evaluates()
    {
        // 999 terms is the longest chain the parser's 2000-character limit allows.
        var source = string.Join("+", Enumerable.Repeat("1", 999));
        Near(999.0, source, new FormulaScope(), 10);
    }

    // ------------------------------------------------------------------ scalar functions

    [Fact]
    public void Scalar_functions()
    {
        var s = new FormulaScope();
        Near(3, "sqrt(9)", s);
        Near(3, "root(3, 27)", s);
        Near(-3, "root(3, -27)", s);
        Near(2.5, "abs(-2.5)", s);
        Near(2, "floor(2.7)", s);
        Near(3, "ceil(2.1)", s);
        Near(1, "exp(0)", s);
        Near(1, "ln(exp(1))", s);
        Near(2, "log(100)", s);
    }

    [Fact]
    public void Round_takes_midpoints_to_the_even_digit()
    {
        var s = new FormulaScope();
        Near(2, "round(2.5, 0)", s);
        Near(4, "round(3.5, 0)", s);
        Near(-2, "round(-2.5, 0)", s);
        Near(1.24, "round(1.235, 2)", s);   // 1.235 is stored a little above the half
        Assert.Contains("0 to 15", Failure("round(1, 16)", s).Message);
        Assert.Contains("0 to 15", Failure("round(1, 1.5)", s).Message);
        Assert.Contains("0 to 15", Failure("round(1, -1)", s).Message);
    }

    [Fact]
    public void Domain_errors_are_the_not_a_number_problem()
    {
        var s = new FormulaScope();
        Assert.Equal("E305", ErrorCode("sqrt(-1)", s));
        Assert.Equal("E305", ErrorCode("ln(0)", s));
        Assert.Equal("E305", ErrorCode("ln(-2)", s));
        Assert.Equal("E305", ErrorCode("log(0)", s));
        Assert.Equal("E305", ErrorCode("root(2, -4)", s));
        Assert.Equal("E305", ErrorCode("exp(1000)", s));
    }

    [Fact]
    public void Wrong_number_of_arguments_is_a_problem()
    {
        var s = new FormulaScope();
        Assert.Contains("needs 1 argument", Failure("sqrt(1, 2)", s).Message);
        Assert.Contains("needs 2 arguments", Failure("round(1)", s).Message);
        Assert.Contains("needs at least 1 argument", Failure("max()", s).Message);
    }

    // ------------------------------------------------------------------ list functions

    [Fact]
    public void List_functions_over_an_input()
    {
        var s = Inputs("x", null, 4, 1, 3, 2);
        Near(4, "max({x})", s);
        Near(1, "min({x})", s);
        Near(2.5, "avg({x})", s);
        Near(2.5, "median({x})", s);
        Near(4, "count({x})", s);
        Near(Math.Sqrt(5.0 / 3.0), "sd({x})", s);
        Near(4, "worst({x})", s);
    }

    [Fact]
    public void List_functions_take_several_arguments_and_flatten_lists()
    {
        var s = WithInput(Inputs("a", null, 1, 2), "b", null, 10);
        Near(10, "max({a}, {b})", s);
        Near(1, "min({a}, {b}, 5)", s);
        Near(13.0 / 3.0, "avg({a}, {b})", s);
        Near(3, "count({a}, {b})", s);
        Near(7, "max(3, 7, 5)", s);
    }

    [Fact]
    public void Worst_keeps_the_sign()
    {
        Near(-5, "worst({x})", Inputs("x", null, 1, -5, 3));
    }

    [Fact]
    public void Sd_with_one_reading_is_a_problem()
    {
        var s = Inputs("x", null, 5);
        Assert.Equal("E304", ErrorCode("sd({x})", s));
        Assert.Equal("E304", ErrorCode("cov({x})", s));
        Assert.Equal("E304", ErrorCode("sd(5)", s));
        var fit = WithInput(Inputs("xs", null, 1), "ys", null, 1);
        Assert.Equal("E304", ErrorCode("linfit({xs}, {ys})", fit));
    }

    // ------------------------------------------------------------------ physics helpers

    [Fact]
    public void Percenterror_worst_with_sign_and_target_forms()
    {
        var s = WithInput(Inputs("x", 80, 79, 84.8), "t", null, 80, 80);
        // 79 → -1.25 %, 84.8 → +6 %
        Near(6, "percenterror({x}, {x.target})", s);
        Near(6, "percenterror({x}, {t})", s);
        var negative = Inputs("x", 100, 90, 101);
        Near(-10, "percenterror({x}, {x.target})", negative);
        Assert.Contains("non-zero target", Failure("percenterror({x}, 0)", negative).Message);
        Assert.Equal("E312", ErrorCode("percenterror({x}, {t})", WithInput(negative, "t", null, 1, 2, 3)));
    }

    [Fact]
    public void Deviation_worst_with_sign()
    {
        Near(-0.5, "deviation({x}, {x.target})", Inputs("x", 10, 9.5, 10.2, 10.4));
        // a tie in magnitude keeps the first one, as TestEvaluator (MaxBy) and {x.worst} do
        Near(-0.5, "deviation({x}, {x.target})", Inputs("x", 10, 9.5, 10.5));
        Near(-1, "deviation({x}, {x.target})", Inputs("x", 10, 9.0, 10.2));
    }

    [Fact]
    public void Cov_of_a_list_is_sd_over_mean()
    {
        Near(2.0 / 12.0, "cov({x})", Inputs("x", null, 10, 12, 14));
        var problem = Failure("cov({x})", Inputs("x", null, -1, 1));
        Assert.Equal("E302", problem.Code);
        Assert.Contains("not a number", problem.Message);
    }

    [Fact]
    public void Linearity_is_spread_of_reading_per_target()
    {
        // r/t = 1.0, 1.1 → (1.1 − 1.0) / (1.1 + 1.0)
        var s = WithInput(Inputs("x", null, 10, 22), "t", null, 10, 20);
        Near(0.1 / 2.1, "linearity({x}, {t})", s);
        var single = WithInput(Inputs("x", 1, 1), "t", null, 1);
        Assert.Contains("at least 2", Failure("linearity({x}, {t})", single).Message);
    }

    [Fact]
    public void Interpolate_inside_the_range()
    {
        var s = WithInput(Inputs("xs", null, 0, 10, 20), "ys", null, 0, 100, 150);
        Near(50, "interpolate({xs}, {ys}, 5)", s);
        Near(125, "interpolate({xs}, {ys}, 15)", s);
        Near(100, "interpolate({xs}, {ys}, 10)", s);
        Near(0, "interpolate({xs}, {ys}, 0)", s);
        Near(150, "interpolate({xs}, {ys}, 20)", s);
    }

    [Fact]
    public void Interpolate_works_for_descending_xs()
    {
        var s = WithInput(Inputs("xs", null, 20, 10, 0), "ys", null, 150, 100, 0);
        Near(50, "interpolate({xs}, {ys}, 5)", s);
    }

    [Fact]
    public void Interpolate_outside_range_is_a_problem()
    {
        var s = WithInput(Inputs("xs", null, 0, 10), "ys", null, 0, 100);
        Assert.Equal("E309", ErrorCode("interpolate({xs}, {ys}, 11)", s));
        Assert.Contains("outside the measured range", Failure("interpolate({xs}, {ys}, 11)", s).Message);
        Assert.Equal("E309", ErrorCode("interpolate({xs}, {ys}, -1)", s));
    }

    [Fact]
    public void Halfvalue_log_linear()
    {
        var s = WithInput(Inputs("thickness", null, 0, 1, 2, 3), "reading", null, 100, 70, 49, 34);
        // half of 100 lies between the readings 70 (1 mm) and 49 (2 mm): log-linear interpolation
        Near(1 + Math.Log(50.0 / 70) / Math.Log(49.0 / 70), "halfvalue({thickness}, {reading})", s);
    }

    [Fact]
    public void Halfvalue_exact_on_a_pure_exponential()
    {
        // reading = 100 · 0.5^(thickness / 2) → half value at 2
        var s = WithInput(Inputs("t", null, 0, 1, 3, 4), "r", null, 100, 100 * Math.Pow(0.5, 0.5), 100 * Math.Pow(0.5, 1.5), 25);
        Near(2, "halfvalue({t}, {r})", s);
    }

    [Fact]
    public void Halfvalue_never_reached_is_a_problem()
    {
        var s = WithInput(Inputs("t", null, 0, 1, 2), "r", null, 100, 90, 80);
        Assert.Equal("E309", ErrorCode("halfvalue({t}, {r})", s));
    }

    [Fact]
    public void Halfvalue_edge_cases_and_problems()
    {
        var exact = WithInput(Inputs("t", null, 0, 1, 2), "r", null, 100, 50, 20);
        Near(1, "halfvalue({t}, {r})", exact);
        var zero = WithInput(Inputs("t", null, 0, 2), "r", null, 100, 0);
        Near(1, "halfvalue({t}, {r})", zero);
        var uneven = WithInput(Inputs("t", null, 0, 1, 2), "r", null, 100, 50);
        Assert.Equal("E312", ErrorCode("halfvalue({t}, {r})", uneven));
        var one = WithInput(Inputs("t", null, 0), "r", null, 100);
        Assert.Contains("at least 2", Failure("halfvalue({t}, {r})", one).Message);
        var negative = WithInput(Inputs("t", null, 0, 1), "r", null, 0, 0);
        Assert.Contains("positive first reading", Failure("halfvalue({t}, {r})", negative).Message);
    }

    [Fact]
    public void Interpolate_and_linearity_problems()
    {
        var uneven = WithInput(Inputs("xs", null, 0, 1, 2), "ys", null, 0, 1);
        Assert.Equal("E312", ErrorCode("interpolate({xs}, {ys}, 0.5)", uneven));
        var one = WithInput(Inputs("xs", null, 0), "ys", null, 0);
        Assert.Equal("E304", ErrorCode("interpolate({xs}, {ys}, 0)", one));

        var s = WithInput(Inputs("x", null, 1, 2), "t", null, 10, 0);
        Assert.Contains("target above zero", Failure("linearity({x}, {t})", s).Message);
        // Changed (Stage A spec): max + min = 0 is E302 instead of 0.
        var opposite = WithInput(Inputs("x", null, 1, -1), "t", null, 1, 1);
        Assert.Equal("E302", ErrorCode("linearity({x}, {t})", opposite));
        Assert.Equal("E304", ErrorCode("linearity({x}, 1)", Inputs("x", null, 1)));
    }

    [Fact]
    public void Numeric_functions_refuse_true_false_and_text()
    {
        Assert.Contains("true/false", Failure("sqrt(1 < 2)", new FormulaScope()).Message);
        var scope = new FormulaScope();
        scope.Unit["make"] = new UnitAttributeValue("Make", FormulaValue.Of("GE"));
        Assert.Contains("text", Failure("abs({unit.make})", scope).Message);
    }

    [Fact]
    public void Linfit_slope_intercept_r2()
    {
        var s = WithInput(Inputs("xs", null, 1, 2, 3, 4), "ys", null, 2, 4, 6, 8);
        Near(2, "linfit({xs}, {ys})_1", s);
        Near(0, "linfit({xs}, {ys})_2", s);
        Near(1, "linfit({xs}, {ys})_3", s);
    }

    [Fact]
    public void Linfit_with_noise_has_r2_below_one()
    {
        var s = WithInput(Inputs("xs", null, 1, 2, 3, 4), "ys", null, 2.1, 3.9, 6.2, 7.8);
        var r2 = Num("linfit({xs}, {ys})_3", s);
        Assert.InRange(r2, 0.99, 1.0 - 1e-6);
    }

    [Fact]
    public void Linfit_returns_a_list_of_three()
    {
        // The list itself is not readable in a formula: the three values are checked through the subscripts.
        var s = WithInput(Inputs("a", null, 1, 2), "b", null, 3, 5);
        Near(2, "linfit({a}, {b})_1", s);
        Near(1, "linfit({a}, {b})_2", s);
        Near(1, "linfit({a}, {b})_3", s);
    }

    [Fact]
    public void Linfit_with_equal_xs_is_a_problem()
    {
        var s = WithInput(Inputs("xs", null, 2, 2), "ys", null, 1, 3);
        var problem = Failure("linfit({xs}, {ys})", s);
        Assert.Equal("E302", problem.Code);
        Assert.Contains("not all the same", problem.Message);
    }

    // ------------------------------------------------------------------ guide equivalence

    [Fact]
    public void Guide_7_2_sigma_form_equals_cov_times_100()
    {
        var s = Inputs("exposure", null, 10, 10.2, 9.8, 10.1, 9.9);
        var viaCov = Num("{exposure.cov} times 100", s);
        var viaSum = Num(
            "sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100",
            s);
        Assert.Equal(viaCov, viaSum, 9);
    }

    // ------------------------------------------------------------------ sum and product

    [Fact]
    public void Sum_and_product_over_an_index()
    {
        var s = Readings123();
        Near(6, "sum_(i=1)^(3) {x.i}", s);
        Near(6, "product_(i=1)^(3) {x.i}", s);
        Near(14, "sum_(i=1)^(3) {x.i}^2", s);
        Near(55, "sum_(k=1)^(10) k", s);
    }

    [Fact]
    public void N_inside_a_big_operator_is_the_count_of_the_first_input()
    {
        // Changed: n is the reading count of the first multi-reading input (x, 3 readings); y has 4, so a sum over {y.i} is E312.
        var s = WithInput(Inputs("x", null, 1, 2, 3), "y", null, 10, 20, 30, 40);
        Near(6, "sum_(i=1)^(n) {x.i}", s);
        Assert.Equal("E312", ErrorCode("sum_(i=1)^(n) {y.i}", s));
        Near(6, "product_(i=1)^(n) {x.i}", s);
    }

    [Fact]
    public void N_without_an_input_inside_the_operator_is_a_problem()
    {
        Assert.Equal("E308", ErrorCode("sum_(i=1)^(n) i", new FormulaScope()));
    }

    [Fact]
    public void N_outside_a_big_operator_keeps_the_symbol_problem()
    {
        // Changed: the parser rejects a bare n (variables need braces), F101.
        Assert.Equal("F101", ErrorCode("n + 1", Readings123()));
    }

    [Fact]
    public void Empty_range_gives_the_identity()
    {
        var s = Readings123();
        Near(0, "sum_(i=3)^(1) {x.i}", s);
        Near(1, "product_(i=3)^(1) {x.i}", s);
    }

    [Fact]
    public void Limits_must_be_whole_numbers()
    {
        var s = Readings123();
        Assert.Contains("whole number", Failure("sum_(i=1)^(2.5) {x.i}", s).Message);
        Assert.Contains("whole number", Failure("sum_(i=0.5)^(2) {x.i}", s).Message);
        Near(6, "sum_(i=1)^(3.0000000001) {x.i}", s);
    }

    [Fact]
    public void Too_many_terms_is_a_problem()
    {
        Assert.Contains("too many terms", Failure("sum_(i=1)^(100001) 1", new FormulaScope()).Message);
        Near(100000, "sum_(i=1)^(100000) 1", new FormulaScope());
    }

    [Fact]
    public void Index_past_the_readings_is_a_problem()
    {
        var problem = Failure("sum_(i=1)^(4) {x.i}", Readings123());
        Assert.Equal("E308", problem.Code);
        Assert.Contains("reading 4 is needed", problem.Message);
    }

    [Fact]
    public void Nested_operators()
    {
        Near(9, "sum_(i=1)^(3) sum_(j=1)^(3) 1", new FormulaScope());
        Near(18, "sum_(i=1)^(3) sum_(j=1)^(3) i", new FormulaScope());
    }

    [Fact]
    public void Index_variable_is_not_bound_after_the_operator()
    {
        var problem = Failure("(sum_(i=1)^(3) {x.i}) + {x.i}", Readings123());
        Assert.Equal("E300", problem.Code);
        Assert.Contains("only allowed inside sum or product", problem.Message);
    }

    // ------------------------------------------------------------------ unknown function, library listing

    [Fact]
    public void Unknown_function_is_F103_and_names_the_function()
    {
        // The suite parser gives no suggestion; the code and the name are asserted.
        var sqr = Failure("sqr(4)", new FormulaScope());
        Assert.Equal("F103", sqr.Code);
        Assert.Contains("\"sqr\"", sqr.Message);
        var foo = Failure("foo(4)", new FormulaScope());
        Assert.Equal("F103", foo.Code);
        Assert.Contains("\"foo\"", foo.Message);
    }

    [Fact]
    public void Library_lists_every_function_with_a_description()
    {
        var names = FormulaFunctions.Names.ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        foreach (var expected in new[]
                 {
                     "sqrt", "root", "abs", "floor", "ceil", "round", "exp", "ln", "log", "max", "min", "avg", "sd",
                     "median", "count", "percenterror", "deviation", "cov", "linearity", "worst", "interpolate",
                     "halfvalue", "linfit"
                 })
        {
            Assert.Contains(expected, names);
            Assert.True(FormulaFunctions.IsKnown(expected));
            Assert.False(string.IsNullOrWhiteSpace(FormulaGuide.DescriptionFor(expected)));
        }

        Assert.False(FormulaFunctions.IsKnown("nope"));
    }

    [Fact]
    public void Greek_symbols_include_the_usual_names()
    {
        // A bare Greek word is a symbol for typesetting: as a value it has no value (E300), naming the constant to use.
        foreach (var name in new[] { "alpha", "beta", "gamma", "delta", "epsilon", "theta", "lambda", "mu", "pi", "rho", "sigma", "tau", "phi", "omega" })
        {
            var problem = Failure(name, new FormulaScope());
            Assert.Equal("E300", problem.Code);
            Assert.Contains(name, problem.Message);
        }
    }

    // ------------------------------------------------------------------ Ruling K (Property and nesting)

    [Fact]
    public void Index_zero_is_a_problem()
    {
        Assert.Equal("E308", ErrorCode("{x.0}", Readings123()));
    }

    [Fact]
    public void Index_on_an_input_with_no_readings_is_a_problem()
    {
        Assert.Equal("E308", ErrorCode("{x.1}", Inputs("x", null)));
    }

    [Fact]
    public void Deeply_right_nested_power_is_not_ok_and_does_not_throw()
    {
        var source = "2" + string.Concat(Enumerable.Repeat("^2", 500));
        var result = FormulaEvaluator.Evaluate(source, new FormulaScope());
        Assert.False(result.Ok);
    }

    [Fact]
    public void Property_with_a_non_finite_result_is_the_not_a_number_problem()
    {
        var scope = new FormulaScope();
        WithInput(scope, "x", null, double.PositiveInfinity, 1.0);
        Assert.Equal("E305", ErrorCode("{x.sum}", scope));
    }

    // ------------------------------------------------------------------ legacy comparison

    private static LegacyTesting.TestEvaluation Legacy(string method, double[] readings, double[] targets, int decimals)
    {
        var test = new LegacyTesting.TestDefinition { Id = "t", Method = method, Decimals = decimals };
        var values = new Dictionary<string, string?>();
        for (var k = 0; k < readings.Length; k++)
        {
            var id = "i" + k.ToString(CultureInfo.InvariantCulture);
            test.Inputs.Add(new LegacyTesting.TestInput { Id = id, Label = id, Nominal = targets[k] });
            values[id] = readings[k].ToString("R", CultureInfo.InvariantCulture);
        }

        return LegacyTesting.TestEvaluator.Evaluate(test, values);
    }

    [Fact]
    public void Six_legacy_methods_match_TestEvaluator()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var rng = new Random(20261107);
            for (var round = 0; round < 200; round++)
            {
                var count = rng.Next(2, 7);
                var targets = Enumerable.Range(0, count).Select(_ => 40 + rng.NextDouble() * 20).ToArray();
                var readings = targets.Select(t => t * (0.9 + rng.NextDouble() * 0.2)).ToArray();
                var scope = new FormulaScope();
                WithInput(scope, "x", null, readings.Select(r => (double?)r).ToArray());
                WithInput(scope, "t", null, targets.Select(t => (double?)t).ToArray());

                void Check(string method, string formula)
                {
                    var legacy = Legacy(method, readings, targets, 6);
                    Assert.NotNull(legacy.Value);
                    Assert.Equal(legacy.Value!.Value, Num(formula, scope), 9);
                }

                Check(LegacyTesting.TestMethods.PercentError, "percenterror({x}, {t})");
                Check(LegacyTesting.TestMethods.Deviation, "deviation({x}, {t})");
                Check(LegacyTesting.TestMethods.Cov, "cov({x})");
                Check(LegacyTesting.TestMethods.Linearity, "linearity({x}, {t})");
                Check(LegacyTesting.TestMethods.Value, "avg({x})");
                // the sixth method, a single reading with a number target
                var single = Legacy(LegacyTesting.TestMethods.PercentError, readings[..1], targets[..1], 6);
                var one = WithInput(new FormulaScope(), "x", targets[0], readings[0]);
                Assert.Equal(single.Value!.Value, Num("percenterror({x}, {x.target})", one), 9);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
