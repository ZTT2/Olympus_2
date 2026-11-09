using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing.Suites;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

public class FormulaValidatorTests
{
    private static readonly Dictionary<string, bool> Tests = new()
    {
        ["hvl"] = false, ["kvpAccuracy"] = false, ["lightField"] = true, ["self"] = false
    };

    private static FormulaCheck Check(string text, FormulaPart part = FormulaPart.Formula, string testId = "self", string[]? consts = null) =>
        FormulaValidator.Validate(text, new ValidationContext(part, testId, new[] { "kv80", "kv60", "dose" }, consts ?? new[] { "k" }, Tests));

    private static FormulaError Single(string text, FormulaPart part = FormulaPart.Formula, string testId = "self") =>
        Assert.Single(Check(text, part, testId).Errors);

    [Fact]
    public void A_valid_formula_has_no_errors_and_lists_what_it_reads()
    {
        var check = Check("({kv80} - {kv80.target}) / {kv80.target} times 100 + {const.k} + {test.hvl.result}");
        Assert.True(check.Ok);
        Assert.Equal(new[] { "kv80" }, check.UsedInputs);
        Assert.Equal(new[] { "hvl" }, check.TestReferences);
    }

    [Fact]
    public void Parse_errors_come_back_unchanged()
    {
        Assert.Equal("F101", Single("1 +").Code);
        Assert.Equal("F102", Single("{kv80").Code);
    }

    [Fact]
    public void F201_unknown_variable_suggests_the_closest_name()
    {
        var error = Single("{kv08} + 1");
        Assert.Equal("F201", error.Code);
        Assert.Equal("kv80", error.Suggestion);
        Assert.Contains("did you mean {kv80}?", error.Message);
        Assert.Null(Single("{zzzzzz}").Suggestion);
    }

    [Fact]
    public void F201_names_are_case_sensitive_and_unknown_constants_are_reported()
    {
        Assert.Equal("F201", Single("{KV80}").Code);
        Assert.Equal("F201", Single("{const.zz}").Code);
        Assert.Equal("F201", Single("{a.b.c}").Code);
    }

    [Fact]
    public void F202_unknown_property_suggests_average()
    {
        var error = Single("{kv80.avg}");
        Assert.Equal("F202", error.Code);
        Assert.Equal("average", error.Suggestion);
        Assert.True(Check("{kv80.average} + {kv80.mean} + {kv80.target}").Ok);
    }

    [Fact]
    public void F203_result_is_only_allowed_in_limits()
    {
        Assert.Equal("F203", Single("{result} + 1").Code);
        Assert.True(Check("{result} + 1", FormulaPart.Max).Ok);
        Assert.True(Check("{result} < 5", FormulaPart.Pass).Ok);
    }

    [Fact]
    public void F204_wrong_argument_count()
    {
        Assert.Equal("F204", Single("max()").Code);
        Assert.Contains("max needs at least 1 argument", Single("max()").Message);
        Assert.Equal("F204", Single("sd({kv80})").Code);
        Assert.Equal("F204", Single("sqrt(1, 2)").Code);
        Assert.Equal("F204", Single("frac(1)").Code);
        Assert.True(Check("sd({kv80}, {kv60})").Ok);
    }

    [Fact]
    public void F205_a_comparison_is_not_a_number()
    {
        Assert.Equal("F205", Single("{kv80} < 1").Code);
        Assert.Equal("F205", Single("{kv80} < 1", FormulaPart.Min).Code);
        Assert.Equal("F205", Single("{kv80} < 1 and {kv60} > 1", FormulaPart.Max).Code);
    }

    [Fact]
    public void F206_unknown_test_suggests_the_closest_id()
    {
        var error = Single("{test.hvll.result}");
        Assert.Equal("F206", error.Code);
        Assert.Equal("hvl", error.Suggestion);
        Assert.Contains("did you mean hvl?", error.Message);
    }

    [Fact]
    public void F207_a_checklist_has_no_numeric_result()
    {
        var error = Single("{test.lightField.result}");
        Assert.Equal("F207", error.Code);
    }

    [Fact]
    public void F208_a_test_cannot_use_its_own_result()
    {
        Assert.Equal("F208", Single("{test.self.result} + 1").Code);
        Assert.Equal("F208", Single("{test.self.result}", FormulaPart.Max).Code);
    }

    [Fact]
    public void F210_only_result_is_supported_for_another_test()
    {
        Assert.Equal("F210", Single("{test.hvl.passed}").Code);
        Assert.Equal("F210", Single("{test.hvl}").Code);
        Assert.Equal("F210", Single("{test.hvl.kv80}").Code);
    }

    [Fact]
    public void F212_operands_must_be_the_right_kind()
    {
        Assert.Equal("F212", Single("({kv80} < 1) + 2").Code);
        Assert.Equal("F212", Single("{kv80} and {kv60} > 1", FormulaPart.Pass).Code);
        Assert.Equal("F212", Single("not {kv80}", FormulaPart.Pass).Code);
        Assert.Equal("F212", Single("sqrt({kv80} < 1)").Code);
        Assert.Equal("F212", Single("{kv80} + 1", FormulaPart.Pass).Code);
    }

    [Fact]
    public void A_type_error_is_reported_once_not_repeated_upwards()
    {
        Assert.Single(Check("(({kv80} < 1) + 2) * 3").Errors);
    }

    [Fact]
    public void Several_problems_in_one_formula_are_all_reported_with_positions()
    {
        var errors = Check("{kv08} + {kv80.avg}").Errors;
        Assert.Equal(new[] { "F201", "F202" }, errors.Select(e => e.Code));
        Assert.Equal(0, errors[0].Start);
        Assert.True(errors[1].Start > errors[0].Start);
    }

    // ------------------------------------------------------------------ whole suites

    private static IReadOnlyList<FormulaProblem> Problems(params SuiteTest[] tests) => FormulaValidator.ValidateTests(tests, new[] { new SuiteConstant { Id = "k", Value = 2 } });

    [Fact]
    public void A_clean_suite_has_no_problems_and_checklists_are_skipped()
    {
        Assert.Empty(Problems(T("a", "{x}"), T("b", "{test.a.result} times {const.k} + {y}", "y", max: "{result} times 2"), Checklist("c", "i1")));
    }

    [Fact]
    public void F211_decimals_outside_zero_to_six()
    {
        Assert.Contains(Problems(T("a", "{x}", decimals: 7)), p => p.Error.Code == "F211" && p.Part == "decimals");
        Assert.Contains(Problems(T("a", "{x}", decimals: -1)), p => p.Error.Code == "F211");
        Assert.Empty(Problems(T("a", "{x}", decimals: 0), T("b", "{x}", decimals: 6)));
    }

    [Fact]
    public void A_numeric_test_needs_a_formula()
    {
        var problem = Assert.Single(Problems(T("a", null)));
        Assert.Equal("F101", problem.Error.Code);
        Assert.Equal("formula", problem.Part);
    }

    [Fact]
    public void Each_part_is_checked_and_named()
    {
        var problems = Problems(T("a", "{nope}", min: "{nope2}", max: "{nope3}"));
        Assert.Equal(new[] { "formula", "min", "max" }, problems.Select(p => p.Part!));
        Assert.All(problems, p => Assert.Equal("a", p.TestId));
    }

    [Fact]
    public void Pass_cannot_be_combined_with_min_or_max()
    {
        var problem = Assert.Single(Problems(T("a", "{x}", pass: "{result} < 1", max: "5")));
        Assert.Equal("F212", problem.Error.Code);
    }

    [Fact]
    public void Dangling_and_checklist_references_are_found_in_suite_context()
    {
        var problems = Problems(T("a", "{test.gone.result}"), T("b", "{test.c.result}"), Checklist("c", "i1"));
        Assert.Equal(new[] { "F206", "F207" }, problems.Select(p => p.Error.Code));
    }

    [Fact]
    public void F209_direct_cycle_lists_the_path_in_suite_order()
    {
        var problem = Assert.Single(Problems(T("a", "{test.b.result}"), T("b", "{test.a.result}")));
        Assert.Equal("F209", problem.Error.Code);
        Assert.Equal("Circular reference: a → b → a", problem.Error.Message);
    }

    [Fact]
    public void F209_indirect_cycle_and_cycle_through_limits()
    {
        var indirect = Assert.Single(Problems(T("a", "{test.b.result}"), T("b", "{test.c.result}"), T("c", "{test.a.result}")));
        Assert.Equal("Circular reference: a → b → c → a", indirect.Error.Message);

        var viaLimits = Assert.Single(Problems(T("a", "{x}", max: "{test.b.result}"), T("b", "{test.a.result}")));
        Assert.Equal("F209", viaLimits.Error.Code);
        Assert.Contains("a → b → a", viaLimits.Error.Message);
    }

    [Fact]
    public void A_self_reference_is_F208_and_not_also_a_cycle()
    {
        var problem = Assert.Single(Problems(T("a", "{test.a.result}")));
        Assert.Equal("F208", problem.Error.Code);
    }

    [Fact]
    public void Two_separate_cycles_are_both_reported()
    {
        var problems = Problems(T("a", "{test.b.result}"), T("b", "{test.a.result}"), T("c", "{test.d.result}"), T("d", "{test.c.result}"));
        Assert.Equal(2, problems.Count(p => p.Error.Code == "F209"));
    }
}
