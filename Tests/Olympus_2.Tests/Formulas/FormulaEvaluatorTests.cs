using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

public class FormulaEvaluatorTests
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

    private static FakeScope Readings123() => new FakeScope().WithInput("x", null, 1, 2, 3);

    [Fact]
    public void Percent_error_long_form()
    {
        var scope = new FakeScope().WithInput("kvp80", 80, 82);
        Assert.Equal(2.5,
            Number("({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100", scope), 10);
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
        Assert.Equal(expected, Number("{x." + prop + "}", Readings123()), 10);
    }

    [Fact]
    public void Worst_keeps_sign()
    {
        var scope = new FakeScope().WithInput("x", null, -4, 3);
        Assert.Equal(-4.0, Number("{x.worst}", scope), 10);
    }

    [Fact]
    public void Median_of_even_count_is_mean_of_middle_two()
    {
        var scope = new FakeScope().WithInput("x", null, 4, 1, 3, 2);
        Assert.Equal(2.5, Number("{x.median}", scope), 10);
    }

    [Fact]
    public void Cov_is_sd_over_mean()
    {
        var scope = new FakeScope().WithInput("x", null, 2, 4);
        Assert.Equal(Math.Sqrt(2) / 3.0, Number("{x.cov}", scope), 10);
    }

    [Fact]
    public void Sd_needs_two_readings()
    {
        var scope = new FakeScope().WithInput("x", null, 5);
        Assert.Equal("\"x\" needs at least 2 readings for sd", Problem("{x.sd}", scope));
    }

    [Fact]
    public void Index_and_out_of_range()
    {
        Assert.Equal(2.0, Number("{x.2}", Readings123()), 10);
        var problem = Problem("{x.5}", Readings123());
        Assert.Contains("5", problem);
        Assert.Contains("\"x\"", problem);
    }

    [Fact]
    public void Index_variable_outside_sum_is_a_problem()
    {
        Assert.Contains("sum or product", Problem("{x.i}", Readings123()));
    }

    [Fact]
    public void Missing_reading_and_missing_target_are_problems()
    {
        var scope = new FakeScope().WithInput("kvp80", null);
        Assert.Equal("\"kvp80\" has no readings yet", Problem("{kvp80.average}", scope));
        Assert.Equal("\"kvp80\" has no target", Problem("{kvp80.target}", scope));
        Assert.Equal(0.0, Number("{kvp80.count}", scope), 10);
    }

    [Fact]
    public void Waiting_on_another_test()
    {
        var scope = new FakeScope().WithResult("hvl", null);
        Assert.Equal("Waiting for \"hvl\"", Problem("{test.hvl.result} + 1", scope));
    }

    [Fact]
    public void Test_result_is_used_when_present()
    {
        var scope = new FakeScope().WithResult("hvl", 3.5);
        Assert.Equal(7.0, Number("{test.hvl.result} times 2", scope), 10);
    }

    [Fact]
    public void Division_by_zero_is_a_problem_not_infinity()
    {
        var scope = new FakeScope();
        Assert.Contains("not a number", Problem("1 / 0", scope));
        Assert.Contains("not a number", Problem("0 / 0", scope));
    }

    [Fact]
    public void Comparisons_are_inclusive_and_logic_works()
    {
        var scope = new FakeScope().WithInput("a", null, 5).WithInput("b", null, 1);
        var result = FormulaEvaluator.Evaluate("{a.average} <= 5 and not ({b.average} > 1)", scope);
        Assert.True(result.Ok, result.Problem);
        Assert.Equal(new BoolValue(true), result.Value);

        var result2 = FormulaEvaluator.Evaluate("{a.average} >= 6 or {b.average} > 1", scope);
        Assert.Equal(new BoolValue(false), result2.Value);
    }

    [Fact]
    public void And_needs_true_false_values()
    {
        Assert.Equal("\"and\" needs true/false values", Problem("1 and 2", new FakeScope()));
    }

    [Fact]
    public void Cases_picks_first_true_then_otherwise()
    {
        var scope = new FakeScope().WithInput("a", null, 5);
        const string formula = "cases(1 \"if\" {a.average} < 3, 2 \"if\" {a.average} < 10, 3 \"otherwise\")";
        Assert.Equal(2.0, Number(formula, scope), 10);
        var big = new FakeScope().WithInput("a", null, 50);
        Assert.Equal(3.0, Number(formula, big), 10);
    }

    [Fact]
    public void Cases_without_a_match_is_a_problem()
    {
        var scope = new FakeScope().WithInput("a", null, 50);
        Assert.Equal("No case matched", Problem("cases(1 \"if\" {a.average} < 3)", scope));
    }

    [Fact]
    public void Unit_attribute_text_compares_with_string()
    {
        var scope = new FakeScope().WithAttribute("make", new TextValue("GE"));
        var result = FormulaEvaluator.Evaluate("{unit.make} = \"GE\"", scope);
        Assert.True(result.Ok, result.Problem);
        Assert.Equal(new BoolValue(true), result.Value);
        Assert.Equal(new BoolValue(false), FormulaEvaluator.Evaluate("{unit.make} != \"GE\"", scope).Value);
        Assert.Equal(new BoolValue(false), FormulaEvaluator.Evaluate("{unit.make} = \"ge\"", scope).Value);
    }

    [Fact]
    public void Unit_attribute_bool_works_with_logic()
    {
        var scope = new FakeScope().WithAttribute("digital", new BoolValue(true));
        Assert.Equal(new BoolValue(false), FormulaEvaluator.Evaluate("not {unit.digital}", scope).Value);
    }

    [Fact]
    public void Bare_greek_word_is_a_problem()
    {
        Assert.Contains("{const.pi}", Problem("pi times 2", FakeScope.Standard()));
    }

    [Fact]
    public void Constants_resolve()
    {
        Assert.Equal(Math.PI * 2, Number("{const.pi} times 2", FakeScope.Standard()), 10);
    }

    [Fact]
    public void Juxtaposition_and_unicode_input_evaluate()
    {
        var scope = new FakeScope().WithInput("x", null, 2);
        Assert.Equal(4.0, Number("2 {x.average}", scope), 10);
        Assert.Equal(4.0, Number("2 × {x.average}", scope), 10);
    }

    [Fact]
    public void Subscript_indexes_a_list_and_superscript_powers()
    {
        Assert.Equal(3.0, Number("{x}_3", Readings123()), 10);
        Assert.Equal(4.0, Number("{x}_2^2", Readings123()), 10);
        Assert.Contains("5", Problem("{x}_5", Readings123()));
    }

    [Fact]
    public void Single_element_list_acts_as_number()
    {
        var scope = new FakeScope().WithInput("x", null, 7);
        Assert.Equal(14.0, Number("{x} times 2", scope), 10);
    }

    [Fact]
    public void Unknown_references_are_problems()
    {
        var scope = new FakeScope();
        Assert.Contains("\"nope\"", Problem("{nope.average}", scope));
        Assert.Contains("\"nope\"", Problem("{test.nope.result}", scope));
        Assert.Contains("\"nope\"", Problem("{const.nope}", scope));
    }

    [Fact]
    public void Parse_errors_become_problems()
    {
        Assert.False(FormulaEvaluator.Evaluate("1 +", new FakeScope()).Ok);
    }

    [Fact]
    public void Property_overload_uses_input_as_the_id()
    {
        var result = FormulaEvaluator.Property(new InputValues(new[] { 1.0 }, null), "sd");
        Assert.Equal("\"input\" needs at least 2 readings for sd", result.Problem);
    }

    [Fact]
    public void Long_flat_chain_evaluates()
    {
        var source = string.Join("+", Enumerable.Repeat("1", 5000));
        Assert.Equal(5000.0, Number(source, new FakeScope()), 10);
    }
}
