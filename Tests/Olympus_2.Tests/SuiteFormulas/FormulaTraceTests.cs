using System.Globalization;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>The evaluation trace (shared block 22, TST.09): how a result was reached, in words and numbers.</summary>
public class FormulaTraceTests
{
    private static FormulaExplanation Explain(SuiteTest test, Dictionary<string, string?> values)
    {
        var result = SuiteTestEvaluator.Evaluate(test, values, NoConstants);
        return FormulaTrace.Explain(test, result, values, NoConstants, culture: CultureInfo.InvariantCulture);
    }

    [Fact]
    public void A_pass_shows_the_formula_with_the_numbers_and_the_limits()
    {
        var test = T("a", "({x} + {y}) / 2", inputs: "x,y", decimals: 1, min: "10", max: "14");
        test.Reference = "AAPM Report 233";

        var why = Explain(test, new() { ["x"] = "12", ["y"] = "12.5" });

        Assert.Equal("({x} + {y}) / 2", why.Formula);
        Assert.Equal("(12 + 12.5) / 2", why.WithNumbers);
        Assert.Equal(2, why.Values.Count);
        Assert.StartsWith("12.2", why.Result);
        Assert.Contains("12.25 before rounding", why.Result);
        Assert.Equal("Limits: 10 to 14", why.Limits);
        Assert.Equal("Pass: 12.2 is between 10 and 14.", why.Verdict);
        Assert.StartsWith("Margin", why.Margin);
        Assert.Equal("AAPM Report 233", why.Source);
        Assert.Contains("With your numbers: (12 + 12.5) / 2", why.Text);
    }

    [Fact]
    public void Steps_list_each_sub_expression_innermost_first()
    {
        var test = T("a", "abs({x} - {y}) / {y} * 100", inputs: "x,y", decimals: 1, max: "5");

        var steps = Explain(test, new() { ["x"] = "100.4", ["y"] = "100" }).Steps.Select(s => s.Text).ToList();

        Assert.Equal("{x} - {y} = 0.4", steps[0]);
        Assert.Contains("abs({x} - {y}) = 0.4", steps);
        Assert.Equal("abs({x} - {y}) / {y} * 100 = 0.4", steps[^1]);
    }

    [Fact]
    public void A_fail_says_which_limit_and_an_incomplete_says_what_is_missing()
    {
        var test = T("a", "{x}", decimals: 1, max: "5");

        Assert.Equal("Fail: 6.2 is above the maximum 5.", Explain(test, new() { ["x"] = "6.2" }).Verdict);
        var empty = Explain(test, new() { ["x"] = null });
        Assert.StartsWith("Incomplete:", empty.Verdict);
        Assert.Equal("{x}", empty.WithNumbers);
    }

    [Fact]
    public void A_pass_condition_is_shown_with_its_numbers()
    {
        var test = T("a", "{x}", decimals: 0, pass: "{result} <= 3");

        var why = Explain(test, new() { ["x"] = "2" });

        Assert.Equal("Pass when: {result} <= 3 → 2 <= 3", why.Limits);
        Assert.Equal("Pass: the pass condition is true for 2.", why.Verdict);
    }
}
