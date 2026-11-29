using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>
/// The two formula rule sets (WP-69, architecture.md D13x): <see cref="FormulaRuleSet.Original"/> reproduces the engine as it was
/// before (each case below is today's answer), <see cref="FormulaRuleSet.Revised"/> fixes A07-05 (one comparison tolerance),
/// A07-06 (short-circuit and / or) and A07-09 (the first of a repeated constant id wins everywhere).
/// </summary>
public sealed class FormulaRulesTests
{
    private static EvalResult Run(string formula, FormulaRuleSet rules, FormulaScope? scope = null)
    {
        scope ??= new FormulaScope();
        scope.Rules = rules;
        return FormulaEvaluator.Evaluate(formula, scope);
    }

    private static string Outcome(EvalResult result) =>
        result.Error is { } error ? error.Code : result.Value is { IsBoolean: true } value ? (value.Boolean ? "true" : "false") : "number";

    // ------------------------------------------------------------------ A07-05 comparisons

    [Theory]
    [InlineData("4.9999999999 < 5", "true", "false")]          // 1e-10 apart: one tolerance makes them equal, so not less
    [InlineData("5.0000000001 > 5", "true", "false")]
    [InlineData("5.000000002 <= 5", "false", "true")]          // 2e-9 apart: equal within 1e-9 x 5, so less or equal
    [InlineData("5 >= 5.000000002", "false", "true")]
    [InlineData("0.0000000001 = 0", "true", "false")]          // near zero the tolerance is 1e-12, not 1e-9
    [InlineData("0.0000000001 != 0", "false", "true")]
    [InlineData("0.0000000001 <= 0", "true", "false")]
    [InlineData("0 >= 0.0000000001", "true", "false")]
    [InlineData("0.0000000000001 = 0", "true", "true")]        // 1e-13 is within the absolute 1e-12
    [InlineData("1000000.0001 = 1000000", "true", "true")]
    [InlineData("1000000.0001 <= 1000000", "false", "true")]   // equal, so <= agrees with =
    [InlineData("1000000 < 1000000.0001", "true", "false")]
    [InlineData("5 < 5", "false", "false")]
    [InlineData("5 = 5", "true", "true")]
    [InlineData("4 < 5", "true", "true")]
    [InlineData("6 <= 5", "false", "false")]
    public void Comparisons_follow_the_rules_of_the_session(string formula, string original, string revised)
    {
        Assert.Equal(original, Outcome(Run(formula, FormulaRuleSet.Original)));
        Assert.Equal(revised, Outcome(Run(formula, FormulaRuleSet.Revised)));
    }

    [Fact]
    public void Revised_comparisons_are_consistent_with_one_equality()
    {
        double[] values = { 0, 1e-13, 1e-12, 1e-10, 1e-9, 1, 1 + 1e-12, 1 + 1e-9, 1 + 2e-9, 5, 5 + 2e-9, 5 + 1e-8, 1e6, 1e6 + 1e-4, 1e6 + 2e-3, -5, -5 - 2e-9 };
        foreach (var a in values)
            foreach (var b in values)
            {
                var scope = new FormulaScope { Rules = FormulaRuleSet.Revised };
                scope.Constants["a"] = a;
                scope.Constants["b"] = b;
                bool B(string op) => FormulaEvaluator.Evaluate("{const.a} " + op + " {const.b}", scope).Value!.Value.Boolean;
                var (lt, le, eq, ne, ge, gt) = (B("<"), B("<="), B("="), B("!="), B(">="), B(">"));
                Assert.True(new[] { lt, eq, gt }.Count(x => x) == 1, $"{a} vs {b}: exactly one of <, =, >");
                Assert.Equal(lt || eq, le);
                Assert.Equal(gt || eq, ge);
                Assert.Equal(!eq, ne);
                var reversed = new FormulaScope { Rules = FormulaRuleSet.Revised };
                reversed.Constants["a"] = b;
                reversed.Constants["b"] = a;
                Assert.Equal(lt, FormulaEvaluator.Evaluate("{const.a} > {const.b}", reversed).Value!.Value.Boolean);
            }
    }

    // ------------------------------------------------------------------ A07-06 and / or

    [Theory]
    [InlineData("1 > 2 and 1 / 0 > 0", "E302", "false")]     // the left side decides: the right is not evaluated
    [InlineData("1 < 2 or 1 / 0 > 0", "E302", "true")]
    [InlineData("1 < 2 and 1 / 0 > 0", "E302", "E302")]      // the left side does not decide: the right is evaluated
    [InlineData("1 > 2 or 1 / 0 > 0", "E302", "E302")]
    [InlineData("not (1 > 2 and {x} > 1)", "E301", "true")]
    [InlineData("1 < 2 and 2 < 3", "true", "true")]
    public void And_and_or_follow_the_rules_of_the_session(string formula, string original, string revised)
    {
        FormulaScope Empty() => Scope(("x", null, null));
        Assert.Equal(original, Outcome(Run(formula, FormulaRuleSet.Original, Empty())));
        Assert.Equal(revised, Outcome(Run(formula, FormulaRuleSet.Revised, Empty())));
    }

    // ------------------------------------------------------------------ A07-09 repeated constant ids

    private static readonly IReadOnlyList<SuiteConstant> Repeated = new[] { new SuiteConstant { Id = "k", Value = 5 }, new SuiteConstant { Id = "k", Value = 10 } };

    private static SuitePage CellPage() => new() { Id = "p", Cells = { new PageCell { Id = "c", Label = "C", Kind = PageColumn.Calculated, Formula = "{const.k}" } } };

    [Theory]
    [InlineData(FormulaRuleSet.Original, 10.0)]   // the last one won in page cells
    [InlineData(FormulaRuleSet.Revised, 5.0)]
    public void A_page_cell_reads_the_constant_the_rules_choose(FormulaRuleSet rules, double expected)
    {
        var page = PageSlots.From(CellPage(), new PageEntries());
        PageEvaluator.Evaluate(page, new[] { new SuiteTest { Id = "a", Formula = "{data.p.c}" } }, Repeated, rules: rules);
        Assert.Equal(expected, page.Cells["c"].Value!.Value.Number);
    }

    [Theory]
    [InlineData(FormulaRuleSet.Original, TestStatus.NotPerformed)]   // the last one (10) won in applies, so "k = 5" was false
    [InlineData(FormulaRuleSet.Revised, TestStatus.Pass)]
    public void An_applies_condition_reads_the_constant_the_rules_choose(FormulaRuleSet rules, string status)
    {
        var test = T("a", "{x}", max: "10");
        test.Applies = "{const.k} = 5";
        var result = SuiteTestEvaluator.Evaluate(test, V("x=3"), Repeated, rules: rules);
        Assert.Equal(status, result.Evaluation.Status);
    }

    [Theory]
    [InlineData(FormulaRuleSet.Original)]
    [InlineData(FormulaRuleSet.Revised)]
    public void A_test_formula_and_a_condition_read_the_first_constant_under_both_rules(FormulaRuleSet rules)
    {
        var result = SuiteTestEvaluator.Evaluate(T("a", "{const.k}", inputs: "", max: "100"), V(), Repeated, rules: rules);
        Assert.Equal(5, result.StoredValue);

        var definition = new SuiteDefinition { Constants = Repeated.ToList(), Tests = { T("a", "{x}", max: "10"), T("b", "{x}", max: "10") } };
        definition.Tests[1].When = "{const.k} = 10";
        var resolved = SuiteResolver.Resolve(definition, null, null, null, rules);
        Assert.Equal(new[] { "b" }, resolved.LeftOutIds);
    }

    // ------------------------------------------------------------------ defaults

    [Fact]
    public void New_evaluations_use_the_revised_rules()
    {
        Assert.Equal(FormulaRuleSet.Revised, FormulaRuleSets.Newest);
        Assert.Equal(FormulaRuleSet.Revised, new FormulaScope().Rules);
        Assert.Equal("false", Outcome(FormulaEvaluator.Evaluate("1 > 2 and 1 / 0 > 0", new FormulaScope())));
        var page = PageSlots.From(CellPage(), new PageEntries());
        PageEvaluator.Evaluate(page, new[] { new SuiteTest { Id = "a", Formula = "{data.p.c}" } }, Repeated);
        Assert.Equal(5, page.Cells["c"].Value!.Value.Number);
    }

    [Theory]
    [InlineData("=", true, false, false, false)]       // operands: (inf, inf), (inf, 5), (5, inf), (NaN, NaN)
    [InlineData("!=", false, true, true, true)]
    [InlineData("<", false, false, true, false)]
    [InlineData("<=", true, false, true, false)]
    [InlineData(">", false, true, false, false)]
    [InlineData(">=", true, true, false, false)]
    public void Revised_comparisons_of_a_value_that_is_not_finite_are_exact(string op, bool infInf, bool infFive, bool fiveInf, bool nan)
    {
        const double inf = double.PositiveInfinity;
        Assert.Equal(infInf, FormulaComparison.Compare(op, inf, inf, FormulaRuleSet.Revised));
        Assert.Equal(infFive, FormulaComparison.Compare(op, inf, 5, FormulaRuleSet.Revised));
        Assert.Equal(fiveInf, FormulaComparison.Compare(op, 5, inf, FormulaRuleSet.Revised));
        Assert.Equal(nan, FormulaComparison.Compare(op, double.NaN, double.NaN, FormulaRuleSet.Revised));
        Assert.Equal(nan, FormulaComparison.Compare(op, 5, double.NaN, FormulaRuleSet.Revised));
        Assert.Equal(op is "<" or "<=" or "!=", FormulaComparison.Compare(op, -inf, inf, FormulaRuleSet.Revised));
    }

    [Fact]
    public void Original_comparisons_of_a_value_that_is_not_finite_are_unchanged()
    {
        const double inf = double.PositiveInfinity;
        Assert.False(FormulaComparison.Compare("=", inf, inf, FormulaRuleSet.Original));   // |inf - inf| is NaN
        Assert.True(FormulaComparison.Compare("=", inf, 5, FormulaRuleSet.Original));      // inf <= 1e-9 x inf
        Assert.True(FormulaComparison.Compare("<=", inf, inf, FormulaRuleSet.Original));
        Assert.True(FormulaComparison.Compare("<", 5, inf, FormulaRuleSet.Original));
        Assert.True(FormulaComparison.Compare("!=", double.NaN, double.NaN, FormulaRuleSet.Original));
    }

    [Fact]
    public void A_stored_value_newer_than_this_build_is_marked_and_read_as_the_revised_rules()
    {
        Assert.False(FormulaRuleSets.IsNewer(null));
        Assert.False(FormulaRuleSets.IsNewer(2));
        Assert.True(FormulaRuleSets.IsNewer(3));
        Assert.Equal(FormulaRuleSet.Revised, FormulaRuleSets.Of(3));
        Assert.True(new TestSession { FormulaRules = 3 }.HasNewerRules);
        Assert.False(new TestSession { FormulaRules = null, Status = TestSession.Complete }.HasNewerRules);
    }

    [Fact]
    public void The_stored_value_maps_null_to_the_original_rules()
    {
        Assert.Equal(FormulaRuleSet.Original, FormulaRuleSets.Of(null));
        Assert.Equal(FormulaRuleSet.Revised, FormulaRuleSets.Of(2));
        Assert.Null(FormulaRuleSets.Stored(FormulaRuleSet.Original));
        Assert.Equal(2, FormulaRuleSets.Stored(FormulaRuleSet.Revised));
        Assert.Null(new TestSession().FormulaRules);   // as a stored row without the value; the factories set 2
        Assert.Equal(FormulaRuleSet.Revised, new TestSession { FormulaRules = null }.Rules);   // a draft always uses the newest
        Assert.Equal(FormulaRuleSet.Original, new TestSession { FormulaRules = null, Status = TestSession.Complete }.Rules);
        Assert.Equal(FormulaRuleSet.Revised, new TestSession { FormulaRules = 2, Status = TestSession.Complete }.Rules);
    }
}
