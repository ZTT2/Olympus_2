using System.Globalization;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

public class FormulaFunctionsTests
{
    private static double Number(string source, FakeScope scope)
    {
        var result = FormulaEvaluator.Evaluate(source, scope);
        Assert.True(result.Ok, $"{source} → {result.Problem}");
        return Assert.IsType<NumberValue>(result.Value).Value;
    }

    private static string Problem(string source, FakeScope scope)
    {
        var result = FormulaEvaluator.Evaluate(source, scope);
        Assert.False(result.Ok, $"{source} unexpectedly evaluated");
        return result.Problem!;
    }

    private static FakeScope Empty() => FakeScope.Standard();

    private static FakeScope Readings123() => new FakeScope().WithInput("x", null, 1, 2, 3);

    // ------------------------------------------------------------------ scalar functions

    [Fact]
    public void Scalar_functions()
    {
        var s = Empty();
        Assert.Equal(3, Number("sqrt(9)", s), 9);
        Assert.Equal(3, Number("root(3, 27)", s), 9);
        Assert.Equal(-3, Number("root(3, -27)", s), 9);
        Assert.Equal(2.5, Number("abs(-2.5)", s), 9);
        Assert.Equal(2, Number("floor(2.7)", s), 9);
        Assert.Equal(3, Number("ceil(2.1)", s), 9);
        Assert.Equal(1, Number("exp(0)", s), 9);
        Assert.Equal(1, Number("ln(exp(1))", s), 9);
        Assert.Equal(2, Number("log(100)", s), 9);
    }

    [Fact]
    public void Round_goes_away_from_zero_on_midpoints()
    {
        var s = Empty();
        Assert.Equal(3, Number("round(2.5, 0)", s), 9);
        Assert.Equal(-3, Number("round(-2.5, 0)", s), 9);
        Assert.Equal(1.24, Number("round(1.235, 2)", s), 9);
        Assert.Contains("0 to 15", Problem("round(1, 16)", s));
        Assert.Contains("0 to 15", Problem("round(1, 1.5)", s));
        Assert.Contains("0 to 15", Problem("round(1, -1)", s));
    }

    [Fact]
    public void Domain_errors_are_the_not_a_number_problem()
    {
        var s = Empty();
        Assert.Contains("not a number", Problem("sqrt(-1)", s));
        Assert.Contains("not a number", Problem("ln(0)", s));
        Assert.Contains("not a number", Problem("ln(-2)", s));
        Assert.Contains("not a number", Problem("log(0)", s));
        Assert.Contains("not a number", Problem("root(2, -4)", s));
        Assert.Contains("not a number", Problem("exp(1000)", s));
    }

    [Fact]
    public void Wrong_number_of_arguments_is_a_problem()
    {
        var s = Empty();
        Assert.Contains("\"sqrt\" needs 1 argument", Problem("sqrt(1, 2)", s));
        Assert.Contains("\"round\" needs 2 arguments", Problem("round(1)", s));
        Assert.Contains("\"max\" needs at least 1 argument", Problem("max()", s));
    }

    // ------------------------------------------------------------------ list functions

    [Fact]
    public void List_functions_over_an_input()
    {
        var s = new FakeScope().WithInput("x", null, 4, 1, 3, 2);
        Assert.Equal(4, Number("max({x})", s), 9);
        Assert.Equal(1, Number("min({x})", s), 9);
        Assert.Equal(2.5, Number("avg({x})", s), 9);
        Assert.Equal(2.5, Number("median({x})", s), 9);
        Assert.Equal(4, Number("count({x})", s), 9);
        Assert.Equal(Math.Sqrt(5.0 / 3.0), Number("sd({x})", s), 9);
        Assert.Equal(4, Number("worst({x})", s), 9);
    }

    [Fact]
    public void List_functions_take_several_arguments_and_flatten_lists()
    {
        var s = new FakeScope().WithInput("a", null, 1, 2).WithInput("b", null, 10);
        Assert.Equal(10, Number("max({a}, {b})", s), 9);
        Assert.Equal(1, Number("min({a}, {b}, 5)", s), 9);
        Assert.Equal(13.0 / 3.0, Number("avg({a}, {b})", s), 9);
        Assert.Equal(3, Number("count({a}, {b})", s), 9);
        Assert.Equal(7, Number("max(3, 7, 5)", s), 9);
    }

    [Fact]
    public void Worst_keeps_the_sign()
    {
        var s = new FakeScope().WithInput("x", null, 1, -5, 3);
        Assert.Equal(-5, Number("worst({x})", s), 9);
    }

    [Fact]
    public void Empty_list_is_a_problem_naming_the_function()
    {
        var result = FormulaFunctions.Invoke("max", new FormulaValue[] { new ListValue(Array.Empty<double>()) });
        Assert.False(result.Ok);
        Assert.Equal("\"max\" needs at least one value", result.Problem);
    }

    [Fact]
    public void Sd_with_one_reading_is_a_problem()
    {
        var s = new FakeScope().WithInput("x", null, 5);
        Assert.Equal("\"x\" needs at least 2 readings for sd", Problem("sd({x})", s));
        Assert.Equal("\"x\" needs at least 2 readings for cov", Problem("cov({x})", s));
        Assert.Equal("sd needs at least 2 values", Problem("sd(5)", s));
        var fit = new FakeScope().WithInput("xs", null, 1).WithInput("ys", null, 1);
        Assert.Equal("\"xs\" needs at least 2 readings for linfit", Problem("linfit({xs}, {ys})", fit));
    }

    // ------------------------------------------------------------------ physics helpers

    [Fact]
    public void Percenterror_worst_with_sign_and_target_forms()
    {
        var s = new FakeScope().WithInput("x", 80, 79, 84.8).WithInput("t", null, 80, 80);
        // 79 → -1.25 %, 84.8 → +6 %
        Assert.Equal(6, Number("percenterror({x}, {x.target})", s), 9);
        Assert.Equal(6, Number("percenterror({x}, {t})", s), 9);
        var negative = new FakeScope().WithInput("x", 100, 90, 101);
        Assert.Equal(-10, Number("percenterror({x}, {x.target})", negative), 9);
        Assert.Contains("non-zero target", Problem("percenterror({x}, 0)", negative));
        Assert.Contains("one target", Problem("percenterror({x}, {t})", negative.WithInput("t", null, 1, 2, 3)));
    }

    [Fact]
    public void Deviation_worst_with_sign()
    {
        var s = new FakeScope().WithInput("x", 10, 9.5, 10.2, 10.4);
        // differences -0.5, 0.2, 0.4: the largest magnitude is the first reading
        Assert.Equal(-0.5, Number("deviation({x}, {x.target})", s), 9);
        // a tie in magnitude keeps the first one, as TestEvaluator (MaxBy) and {x.worst} do
        var tie = new FakeScope().WithInput("x", 10, 9.5, 10.5);
        Assert.Equal(-0.5, Number("deviation({x}, {x.target})", tie), 9);
        var below = new FakeScope().WithInput("x", 10, 9.0, 10.2);
        Assert.Equal(-1, Number("deviation({x}, {x.target})", below), 9);
    }

    [Fact]
    public void Cov_is_sd_over_mean()
    {
        var s = new FakeScope().WithInput("x", null, 10, 12, 14);
        Assert.Equal(2.0 / 12.0, Number("cov({x})", s), 9);
        Assert.Contains("not a number", Problem("cov({x})", new FakeScope().WithInput("x", null, -1, 1)));
    }

    [Fact]
    public void Linearity_is_spread_of_reading_per_target()
    {
        // r/t = 1.0, 1.1 → (1.1 − 1.0) / (1.1 + 1.0)
        var s = new FakeScope().WithInput("x", null, 10, 22).WithInput("t", null, 10, 20);
        Assert.Equal(0.1 / 2.1, Number("linearity({x}, {t})", s), 9);
        Assert.Contains("at least 2", Problem("linearity({x}, {t})", new FakeScope().WithInput("x", 1, 1).WithInput("t", null, 1)));
    }

    [Fact]
    public void Interpolate_inside_the_range()
    {
        var s = new FakeScope().WithInput("xs", null, 0, 10, 20).WithInput("ys", null, 0, 100, 150);
        Assert.Equal(50, Number("interpolate({xs}, {ys}, 5)", s), 9);
        Assert.Equal(125, Number("interpolate({xs}, {ys}, 15)", s), 9);
        Assert.Equal(100, Number("interpolate({xs}, {ys}, 10)", s), 9);
        Assert.Equal(0, Number("interpolate({xs}, {ys}, 0)", s), 9);
        Assert.Equal(150, Number("interpolate({xs}, {ys}, 20)", s), 9);
    }

    [Fact]
    public void Interpolate_works_for_descending_xs()
    {
        var s = new FakeScope().WithInput("xs", null, 20, 10, 0).WithInput("ys", null, 150, 100, 0);
        Assert.Equal(50, Number("interpolate({xs}, {ys}, 5)", s), 9);
    }

    [Fact]
    public void Interpolate_outside_range_is_a_problem()
    {
        var s = new FakeScope().WithInput("xs", null, 0, 10).WithInput("ys", null, 0, 100);
        Assert.Contains("outside the range", Problem("interpolate({xs}, {ys}, 11)", s));
        Assert.Contains("outside the range", Problem("interpolate({xs}, {ys}, -1)", s));
    }

    [Fact]
    public void Halfvalue_log_linear()
    {
        var s = new FakeScope().WithInput("thickness", null, 0, 1, 2, 3).WithInput("reading", null, 100, 70, 49, 34);
        // half of 100 lies between the readings 70 (1 mm) and 49 (2 mm): log-linear interpolation
        Assert.Equal(1 + Math.Log(50.0 / 70) / Math.Log(49.0 / 70), Number("halfvalue({thickness}, {reading})", s), 9);
    }

    [Fact]
    public void Halfvalue_exact_on_a_pure_exponential()
    {
        // reading = 100 · 0.5^(thickness / 2) → half value at 2
        var s = new FakeScope().WithInput("t", null, 0, 1, 3, 4).WithInput("r", null, 100, 100 * Math.Pow(0.5, 0.5), 100 * Math.Pow(0.5, 1.5), 25);
        Assert.Equal(2, Number("halfvalue({t}, {r})", s), 9);
    }

    [Fact]
    public void Halfvalue_never_reached_is_a_problem()
    {
        var s = new FakeScope().WithInput("t", null, 0, 1, 2).WithInput("r", null, 100, 90, 80);
        Assert.Contains("never reaches half", Problem("halfvalue({t}, {r})", s));
    }

    [Fact]
    public void Halfvalue_edge_cases_and_problems()
    {
        var exact = new FakeScope().WithInput("t", null, 0, 1, 2).WithInput("r", null, 100, 50, 20);
        Assert.Equal(1, Number("halfvalue({t}, {r})", exact), 9);
        var zero = new FakeScope().WithInput("t", null, 0, 2).WithInput("r", null, 100, 0);
        Assert.Equal(1, Number("halfvalue({t}, {r})", zero), 9);
        var uneven = new FakeScope().WithInput("t", null, 0, 1, 2).WithInput("r", null, 100, 50);
        Assert.Contains("as many readings as thicknesses", Problem("halfvalue({t}, {r})", uneven));
        var one = new FakeScope().WithInput("t", null, 0).WithInput("r", null, 100);
        Assert.Contains("at least 2 points", Problem("halfvalue({t}, {r})", one));
        var negative = new FakeScope().WithInput("t", null, 0, 1).WithInput("r", null, 0, 0);
        Assert.Contains("positive first reading", Problem("halfvalue({t}, {r})", negative));
    }

    [Fact]
    public void Interpolate_and_linearity_problems()
    {
        var uneven = new FakeScope().WithInput("xs", null, 0, 1, 2).WithInput("ys", null, 0, 1);
        Assert.Contains("as many y values as x values", Problem("interpolate({xs}, {ys}, 0.5)", uneven));
        var one = new FakeScope().WithInput("xs", null, 0).WithInput("ys", null, 0);
        Assert.Contains("at least 2 points", Problem("interpolate({xs}, {ys}, 0)", one));

        var s = new FakeScope().WithInput("x", null, 1, 2).WithInput("t", null, 10, 0);
        Assert.Contains("positive targets", Problem("linearity({x}, {t})", s));
        var opposite = new FakeScope().WithInput("x", null, 1, -1).WithInput("t", null, 1, 1);
        Assert.Equal(0, Number("linearity({x}, {t})", opposite), 9);
        Assert.Contains("at least 2", Problem("linearity({x}, 1)", new FakeScope().WithInput("x", null, 1)));
    }

    [Fact]
    public void Numeric_functions_refuse_true_false_and_text()
    {
        Assert.Contains("true/false", Problem("sqrt(1 < 2)", Empty()));
        Assert.Contains("text", Problem("abs({unit.make})", new FakeScope().WithAttribute("make", new TextValue("GE"))));
    }
    [Fact]
    public void Linfit_slope_intercept_r2()
    {
        var s = new FakeScope().WithInput("xs", null, 1, 2, 3, 4).WithInput("ys", null, 2, 4, 6, 8);
        Assert.Equal(2, Number("linfit({xs}, {ys})_1", s), 9);
        Assert.Equal(0, Number("linfit({xs}, {ys})_2", s), 9);
        Assert.Equal(1, Number("linfit({xs}, {ys})_3", s), 9);
    }

    [Fact]
    public void Linfit_with_noise_has_r2_below_one()
    {
        var s = new FakeScope().WithInput("xs", null, 1, 2, 3, 4).WithInput("ys", null, 2.1, 3.9, 6.2, 7.8);
        var r2 = Number("linfit({xs}, {ys})_3", s);
        Assert.InRange(r2, 0.99, 1.0 - 1e-6);
    }

    [Fact]
    public void Linfit_returns_a_list_of_three()
    {
        var result = FormulaFunctions.Invoke("linfit", new FormulaValue[]
        {
            new ListValue(new[] { 1.0, 2.0 }), new ListValue(new[] { 3.0, 5.0 })
        });
        Assert.True(result.Ok, result.Problem);
        var list = Assert.IsType<ListValue>(result.Value);
        Assert.Equal(new[] { 2.0, 1.0, 1.0 }, list.Values.ToArray());
    }

    [Fact]
    public void Linfit_with_equal_xs_is_a_problem()
    {
        var s = new FakeScope().WithInput("xs", null, 2, 2).WithInput("ys", null, 1, 3);
        Assert.Contains("not all the same", Problem("linfit({xs}, {ys})", s));
    }

    // ------------------------------------------------------------------ guide equivalence

    [Fact]
    public void Guide_7_2_sigma_form_equals_cov_times_100()
    {
        var s = new FakeScope().WithInput("exposure", null, 10, 10.2, 9.8, 10.1, 9.9);
        var viaCov = Number("{exposure.cov} times 100", s);
        var viaSum = Number(
            "sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100",
            s);
        Assert.Equal(viaCov, viaSum, 9);
    }

    // ------------------------------------------------------------------ sum and product

    [Fact]
    public void Sum_and_product_over_an_index()
    {
        var s = Readings123();
        Assert.Equal(6, Number("sum_(i=1)^(3) {x.i}", s), 9);
        Assert.Equal(6, Number("product_(i=1)^(3) {x.i}", s), 9);
        Assert.Equal(14, Number("sum_(i=1)^(3) {x.i}^2", s), 9);
        Assert.Equal(55, Number("sum_(k=1)^(10) k", s), 9);
    }

    [Fact]
    public void N_inside_a_big_operator_is_the_count_of_the_first_input()
    {
        var s = new FakeScope().WithInput("x", null, 1, 2, 3).WithInput("y", null, 10, 20, 30, 40);
        Assert.Equal(6, Number("sum_(i=1)^(n) {x.i}", s), 9);
        Assert.Equal(100, Number("sum_(i=1)^(n) {y.i}", s), 9);
        Assert.Equal(6, Number("product_(i=1)^(n) {x.i}", s), 9);
    }

    [Fact]
    public void N_without_an_input_inside_the_operator_is_a_problem()
    {
        Assert.Equal("\"n\" needs an input inside the sum", Problem("sum_(i=1)^(n) i", Empty()));
    }

    [Fact]
    public void N_outside_a_big_operator_keeps_the_symbol_problem()
    {
        Assert.Contains("has no value", Problem("n + 1", Readings123()));
    }

    [Fact]
    public void Empty_range_gives_the_identity()
    {
        var s = Readings123();
        Assert.Equal(0, Number("sum_(i=3)^(1) {x.i}", s), 9);
        Assert.Equal(1, Number("product_(i=3)^(1) {x.i}", s), 9);
    }

    [Fact]
    public void Limits_must_be_whole_numbers()
    {
        var s = Readings123();
        Assert.Contains("whole number", Problem("sum_(i=1)^(2.5) {x.i}", s));
        Assert.Contains("whole number", Problem("sum_(i=0.5)^(2) {x.i}", s));
        Assert.Equal(6, Number("sum_(i=1)^(3.0000000001) {x.i}", s), 9);
    }

    [Fact]
    public void Too_many_terms_is_a_problem()
    {
        Assert.Contains("too many terms", Problem("sum_(i=1)^(100001) 1", Empty()));
        Assert.Equal(100000, Number("sum_(i=1)^(100000) 1", Empty()), 9);
    }

    [Fact]
    public void Index_past_the_readings_is_a_problem()
    {
        Assert.Contains("no reading number 4", Problem("sum_(i=1)^(4) {x.i}", Readings123()));
    }

    [Fact]
    public void Nested_operators()
    {
        Assert.Equal(9, Number("sum_(i=1)^(3) sum_(j=1)^(3) 1", Empty()), 9);
        Assert.Equal(18, Number("sum_(i=1)^(3) sum_(j=1)^(3) i", Empty()), 9);
    }

    [Fact]
    public void Index_variable_is_not_bound_after_the_operator()
    {
        Assert.Contains("only be used inside", Problem("(sum_(i=1)^(3) {x.i}) + {x.i}", Readings123()));
    }

    // ------------------------------------------------------------------ unknown function, library listing

    [Fact]
    public void Unknown_function_is_a_problem_with_suggestion()
    {
        Assert.Equal("Unknown function \"sqr\" — did you mean \"sqrt\"?", Problem("sqr(4)", Empty()));
        Assert.Equal("Unknown function \"foo\"", Problem("foo(4)", Empty()));
    }

    [Fact]
    public void Library_lists_every_function_with_a_description()
    {
        var names = FormulaFunctions.All.Select(f => f.Name).ToHashSet();
        foreach (var expected in new[]
                 {
                     "sqrt", "root", "abs", "floor", "ceil", "round", "exp", "ln", "log", "max", "min", "avg", "sd",
                     "median", "count", "percenterror", "deviation", "cov", "linearity", "worst", "interpolate",
                     "halfvalue", "linfit"
                 })
        {
            Assert.Contains(expected, names);
        }
        Assert.Equal(FormulaFunctions.All.Count, names.Count);
        Assert.All(FormulaFunctions.All, f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Description));
            Assert.StartsWith(f.Name + "(", f.Signature);
            Assert.True(FormulaFunctions.TryGet(f.Name, out var found));
            Assert.Same(f, found);
        });
        Assert.False(FormulaFunctions.TryGet("nope", out _));
    }

    [Fact]
    public void Greek_symbols_include_the_usual_names()
    {
        foreach (var name in new[] { "alpha", "beta", "gamma", "delta", "epsilon", "theta", "lambda", "mu", "pi", "rho", "sigma", "tau", "phi", "omega" })
            Assert.Contains(name, FormulaFunctions.GreekSymbols);
    }

    // ------------------------------------------------------------------ Ruling K (Property and nesting)

    [Fact]
    public void Index_zero_is_a_problem()
    {
        Assert.Contains("0", Problem("{x.0}", Readings123()));
    }

    [Fact]
    public void Index_on_an_input_with_no_readings_is_a_problem()
    {
        Assert.False(FormulaEvaluator.Evaluate("{x.1}", new FakeScope().WithInput("x", null)).Ok);
    }

    [Fact]
    public void Deeply_right_nested_power_is_not_ok_and_does_not_throw()
    {
        var source = "2" + string.Concat(Enumerable.Repeat("^2", 500));
        var result = FormulaEvaluator.Evaluate(source, Empty());
        Assert.False(result.Ok);
    }

    [Fact]
    public void Property_with_a_non_finite_result_is_the_not_a_number_problem()
    {
        var values = new InputValues(new[] { double.PositiveInfinity, 1.0 }, null);
        var result = FormulaEvaluator.Property(values, "sum", "x");
        Assert.False(result.Ok);
        Assert.Contains("not a number", result.Problem);
    }

    // ------------------------------------------------------------------ legacy comparison

    private static TestEvaluation Legacy(string method, double[] readings, double[] targets, int decimals)
    {
        var test = new TestDefinition { Id = "t", Method = method, Decimals = decimals };
        var values = new Dictionary<string, string?>();
        for (var k = 0; k < readings.Length; k++)
        {
            var id = "i" + k.ToString(CultureInfo.InvariantCulture);
            test.Inputs.Add(new TestInput { Id = id, Label = id, Nominal = targets[k] });
            values[id] = readings[k].ToString("R", CultureInfo.InvariantCulture);
        }
        return TestEvaluator.Evaluate(test, values);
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
                var scope = new FakeScope().WithInput("x", null, readings).WithInput("t", null, targets);

                void Check(string method, string formula)
                {
                    var legacy = Legacy(method, readings, targets, 6);
                    Assert.NotNull(legacy.Value);
                    var actual = Number(formula, scope);
                    Assert.Equal(legacy.Value!.Value, actual, 9);
                }

                Check(TestMethods.PercentError, "percenterror({x}, {t})");
                Check(TestMethods.Deviation, "deviation({x}, {t})");
                Check(TestMethods.Cov, "cov({x})");
                Check(TestMethods.Linearity, "linearity({x}, {t})");
                Check(TestMethods.Value, "avg({x})");
                // the sixth method, a single reading with a number target
                var single = Legacy(TestMethods.PercentError, readings[..1], targets[..1], 6);
                var one = new FakeScope().WithInput("x", targets[0], readings[0]);
                Assert.Equal(single.Value!.Value, Number("percenterror({x}, {x.target})", one), 9);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
