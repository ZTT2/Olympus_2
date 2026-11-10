using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>The validator over the whole language (Stage B spec §2.2, §2.3, §5): kinds, lists, F103 and F213 to F217.</summary>
public class FormulaValidatorLanguageTests
{
    private static readonly Dictionary<string, bool> Tests = new() { ["hvl"] = false, ["self"] = false };

    private static readonly Dictionary<string, string> Readings = new()
    {
        ["lots"] = "n", ["two"] = "2", ["one"] = "1", ["output"] = "n", ["mas"] = "n"
    };

    private static readonly Dictionary<string, UnitAttributeInfo> Units = new()
    {
        ["maxKvp"] = new UnitAttributeInfo("Max tube potential", UnitAttributeKind.Number),
        ["hasTomo"] = new UnitAttributeInfo("Has tomosynthesis", UnitAttributeKind.Boolean),
        ["make"] = new UnitAttributeInfo("Make", UnitAttributeKind.Text)
    };

    private static FormulaCheck Check(string text, FormulaPart part = FormulaPart.Formula, string[]? consts = null) =>
        FormulaValidator.Validate(text, new ValidationContext(part, "self", new[] { "lots", "two", "one", "output", "mas" },
            consts ?? new[] { "k" }, Tests)
        { InputReadings = Readings, UnitAttributes = Units });

    private static FormulaError Single(string text, FormulaPart part = FormulaPart.Formula) => Assert.Single(Check(text, part).Errors);

    // ------------------------------------------------------------------ F213

    [Fact]
    public void F213_bare_n_needs_an_input_with_several_readings()
    {
        var singles = new ValidationContext(FormulaPart.Formula, "self", new[] { "one" }, Array.Empty<string>(), Tests)
        { InputReadings = new Dictionary<string, string> { ["one"] = "1" } };
        var error = Assert.Single(FormulaValidator.Validate("sum_(i=1)^(n) {one}", singles).Errors);
        Assert.Equal("F213", error.Code);
        Assert.Contains("several readings", error.Message);
        Assert.True(Check("sum_(i=1)^(n) {lots.i}").Ok);
        // A fixed count of two or more counts as several readings.
        Assert.True(Check("sum_(i=1)^(n) {two.i}").Ok);
    }

    [Fact]
    public void F216_bare_n_in_a_condition()
    {
        Assert.Equal("F216", Single("sum_(i=1)^(n) 1 > 0", FormulaPart.When).Code);
    }

    [Fact]
    public void F213_reading_zero_on_an_n_input()
    {
        var error = Single("{lots.0}");
        Assert.Equal("F213", error.Code);
        Assert.Equal("F213", Single("{two.0}").Code);
        Assert.True(Check("{lots.1}").Ok);
    }

    [Fact]
    public void F103_suggests_a_constant_only_when_it_exists()
    {
        var pi = Single("pi times 2");
        Assert.Equal("F103", pi.Code);
        Assert.Equal("{const.pi}", pi.Suggestion);
        var kappa = Assert.Single(Check("kappa + 1", FormulaPart.Formula, new[] { "kappa" }).Errors);
        Assert.Equal("{const.kappa}", kappa.Suggestion);
        var mu = Single("mu times 2");
        Assert.Equal("F103", mu.Code);
        Assert.Null(mu.Suggestion);
    }

    [Fact]
    public void F213_a_reading_beyond_a_fixed_count()
    {
        var error = Single("{two.3}");
        Assert.Equal("F213", error.Code);
        Assert.Equal("{two.3}: \"two\" takes 2 readings", error.Message);
        Assert.Equal("F213", Single("{one.2}").Code);
        Assert.Equal("{one.2}: \"one\" takes 1 reading", Single("{one.2}").Message);
        Assert.Equal("F213", Single("{two.0}").Code);
    }

    [Fact]
    public void A_reading_within_the_count_or_of_an_unbounded_input_is_fine()
    {
        Assert.True(Check("{two.1} + {two.2} + {lots.40} + {one.1}").Ok);
    }

    // ------------------------------------------------------------------ F214

    [Fact]
    public void F214_the_index_outside_sum_or_product()
    {
        var error = Single("{lots.i}");
        Assert.Equal("F214", error.Code);
        Assert.Equal("{lots.i} is only allowed inside sum or product", error.Message);
    }

    [Fact]
    public void F214_an_index_no_enclosing_operator_binds()
    {
        Assert.Equal("F214", Single("sum_(i=1)^(n) {lots.j}").Code);
    }

    [Fact]
    public void The_index_inside_sum_and_product_is_fine_and_counts_as_a_read()
    {
        var check = Check("sum_(i=1)^({lots.count}) ({lots.i} - {lots.average})^2 + product_(j=1)^(n) {two.j}");
        Assert.True(check.Ok, string.Join("; ", check.Errors));
        Assert.Equal(new[] { "lots", "two" }, check.UsedInputs);
    }

    [Fact]
    public void The_index_name_is_scoped_to_its_own_operator()
    {
        Assert.Equal("F214", Single("sum_(i=1)^(n) i + {lots.i}").Code);
    }

    // ------------------------------------------------------------------ F215

    [Fact]
    public void F215_unknown_unit_attribute_suggests_the_closest_key()
    {
        var error = Single("{unit.maxKv} > 1", FormulaPart.Pass);
        Assert.Equal("F215", error.Code);
        Assert.Equal("Unknown unit attribute {unit.maxKv} — did you mean maxKvp?", error.Message);
        Assert.Equal("maxKvp", error.Suggestion);
    }

    [Fact]
    public void A_known_unit_attribute_has_its_own_kind()
    {
        Assert.True(Check("{unit.maxKvp} > 100 and {unit.hasTomo} and {unit.make} = \"GE\"", FormulaPart.Pass).Ok);
        Assert.True(Check("cases(3 \"if\" {unit.maxKvp} > 125, 2.5 \"otherwise\")", FormulaPart.Max).Ok);
    }

    // ------------------------------------------------------------------ F216 and FormulaPart.When

    [Fact]
    public void F216_a_condition_may_only_use_unit_attributes_and_constants()
    {
        var error = Single("{lots.average} > 1", FormulaPart.When);
        Assert.Equal("F216", error.Code);
        Assert.Equal("A condition may only use {unit.…} and {const.…}", error.Message);
        Assert.Equal("F216", Single("{test.hvl.result} > 1", FormulaPart.When).Code);
        Assert.Equal("F216", Single("{result} > 1", FormulaPart.When).Code);
    }

    [Fact]
    public void A_condition_over_unit_attributes_and_constants_is_valid_and_reads_no_input()
    {
        var check = Check("{unit.hasTomo} and {unit.maxKvp} >= {const.k} and {unit.make} != \"Siemens\"", FormulaPart.When);
        Assert.True(check.Ok, string.Join("; ", check.Errors));
        Assert.Empty(check.UsedInputs);
    }

    [Fact]
    public void A_condition_must_be_true_or_false()
    {
        Assert.Equal("F212", Single("{unit.maxKvp} + 1", FormulaPart.When).Code);
    }

    // ------------------------------------------------------------------ F217 and linfit

    [Fact]
    public void F217_linfit_without_a_subscript()
    {
        var error = Single("linfit({lots}, {output})");
        Assert.Equal("F217", error.Code);
        Assert.Equal("linfit(…) needs _1 (slope), _2 (intercept) or _3 (r²)", error.Message);
    }

    [Fact]
    public void F217_linfit_with_another_subscript()
    {
        Assert.Equal("F217", Single("linfit({lots}, {output})_4").Code);
        Assert.Equal("F217", Single("linfit({lots}, {output})_0").Code);
    }

    [Fact]
    public void Linfit_with_a_subscript_is_a_number()
    {
        Assert.True(Check("linfit({lots}, {output})_1 + linfit({lots}, {output})_3").Ok);
    }

    // ------------------------------------------------------------------ F103

    [Fact]
    public void F103_a_greek_letter_used_as_a_value()
    {
        var error = Single("2 pi");
        Assert.Equal("F103", error.Code);
        Assert.Contains("use {const.pi}", error.Message);
        Assert.Equal("{const.pi}", error.Suggestion);
    }

    [Fact]
    public void F103_a_greek_letter_with_a_subscript_is_not_a_value_either()
    {
        Assert.Equal("F103", Single("mu_0 + 1").Code);
    }

    [Fact]
    public void Built_in_constants_are_numbers()
    {
        Assert.True(Check("{const.pi} * 2 + {const.e}", consts: Array.Empty<string>()).Ok);
    }

    [Fact]
    public void A_suite_constant_with_a_built_in_id_is_a_problem()
    {
        var problems = FormulaValidator.ValidateTests(new[] { T("a", "{x}") },
            new[] { new SuiteConstant { Id = "pi", Value = 3 } });
        Assert.Contains(problems, p => p.Error.Message.Contains("'pi' is built in"));
    }

    // ------------------------------------------------------------------ kinds: F212

    [Fact]
    public void A_list_is_not_a_number()
    {
        Assert.Equal("F212", Single("{lots} + 1").Code);
        Assert.Equal("F212", Single("sqrt({lots})").Code);
        Assert.Equal("F212", Single("{lots}").Code);
        Assert.Equal("F212", Single("{lots} > 1", FormulaPart.Pass).Code);
    }

    [Fact]
    public void A_single_reading_input_is_a_number_and_a_multi_reading_one_a_list()
    {
        Assert.True(Check("{one} + {one.average}").Ok);
        Assert.True(Check("{two.average} + {lots.sd} + {lots.cov} + {lots.range} + {lots.worst} + {lots.first} + {lots.last}").Ok);
    }

    [Fact]
    public void Text_is_not_a_number_and_only_compares_with_equals()
    {
        Assert.Equal("F212", Single("\"GE\" + 1").Code);
        Assert.Equal("F212", Single("{unit.make} < 1", FormulaPart.Pass).Code);
        Assert.Equal("F212", Single("{unit.make} = 1", FormulaPart.Pass).Code);
        Assert.Equal("F212", Single("\"a\" = \"b\"", FormulaPart.Pass).Code);
        Assert.Equal("F212", Single("\"GE\"").Code);
        Assert.Equal("F212", Single("{unit.make} = {unit.make}", FormulaPart.Pass).Code);
    }

    [Fact]
    public void Cases_conditions_are_true_or_false_and_values_numbers()
    {
        Assert.Equal("F212", Single("cases(1 \"if\" {lots.average}, 2 \"otherwise\")").Code);
        Assert.Equal("F212", Single("cases({unit.make} \"if\" {unit.hasTomo}, 2 \"otherwise\")").Code);
        Assert.True(Check("cases(1 \"if\" {lots.average} > 2, 2 \"otherwise\")").Ok);
    }

    [Fact]
    public void Big_operator_bounds_and_body_are_numbers()
    {
        Assert.Equal("F212", Single("sum_(i=1)^(n) ({lots.i} > 1)").Code);
        Assert.Equal("F212", Single("sum_(i=1)^({lots}) {lots.i}").Code);
    }

    // ------------------------------------------------------------------ list forms

    [Theory]
    [InlineData("min({lots})")]
    [InlineData("max({lots})")]
    [InlineData("mean({lots})")]
    [InlineData("avg({lots})")]
    [InlineData("sd({lots})")]
    [InlineData("median({lots})")]
    [InlineData("worst({lots})")]
    [InlineData("count({lots})")]
    [InlineData("cov({lots})")]
    [InlineData("max({lots}, {two.1})")]
    [InlineData("percenterror({lots}, {lots.target})")]
    [InlineData("percenterror({lots}, {output})")]
    [InlineData("deviation({lots}, {lots.target})")]
    [InlineData("linearity({output}, {mas})")]
    [InlineData("interpolate({lots}, {output}, 3)")]
    [InlineData("halfvalue({lots}, {output})")]
    [InlineData("round({lots.average}, 2) + floor(1.5) + ceil(1.5)")]
    public void List_forms_are_accepted(string text)
    {
        var check = Check(text);
        Assert.True(check.Ok, text + ": " + string.Join("; ", check.Errors));
    }

    [Fact]
    public void Sd_of_one_number_is_still_F204_and_of_one_list_is_fine()
    {
        Assert.Equal("F204", Single("sd({one})").Code);
        Assert.Equal("F204", Single("sd(3)").Code);
        Assert.True(Check("sd({lots})").Ok);
        Assert.True(Check("sd({one}, {two.1})").Ok);
    }

    [Fact]
    public void A_list_function_still_rejects_a_comparison_argument()
    {
        Assert.Equal("F212", Single("max({lots} > 1)").Code);
        Assert.Equal("F212", Single("interpolate({lots}, {output}, {output})").Code);
    }

    // ------------------------------------------------------------------ the walker

    [Fact]
    public void The_walker_reads_inputs_inside_big_operators_cases_groups_and_subscripts()
    {
        var root = FormulaParser.Parse("sum_(i=1)^({a.count}) {a.i} + cases({b} \"if\" {c} > 1, {d} \"otherwise\") + [{e}] + linfit({f}, {g})_1 + {test.hvl.result}").Root!;
        Assert.Equal(new[] { "a", "b", "c", "d", "e", "f", "g" }, FormulaWalker.InputIds(root));
        Assert.Equal(new[] { "hvl" }, FormulaWalker.TestIds(root));
    }

    [Fact]
    public void A_test_read_inside_cases_is_a_test_reference_and_a_graph_edge()
    {
        var check = Check("cases({test.hvl.result} \"if\" {lots.average} > 1, 2 \"otherwise\")");
        Assert.True(check.Ok, string.Join("; ", check.Errors));
        Assert.Equal(new[] { "hvl" }, check.TestReferences);

        var graph = SuiteDependencyGraph.Build(new[]
        {
            T("hvl", "{x}"), T("b", "cases({test.hvl.result} \"if\" {x} > 1, 2 \"otherwise\")"),
            T("c", "sum_(i=1)^(2) {test.b.result}")
        });
        Assert.Equal(new[] { "hvl" }, graph.DependsOn("b"));
        Assert.Equal(new[] { "b" }, graph.DependsOn("c"));
    }
}
