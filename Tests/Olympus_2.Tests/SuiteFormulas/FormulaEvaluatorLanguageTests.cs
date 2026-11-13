using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>The suite engine's evaluator over the whole formula language (Stage B spec §2.2, §2.3, §3, §5).</summary>
public class FormulaEvaluatorLanguageTests
{
    private static InputSlot Many(string id, string label, params double?[] readings) => new(id, label, readings, null, "n");

    private static FormulaScope With(params InputSlot[] slots)
    {
        var scope = new FormulaScope();
        foreach (var slot in slots) scope.Inputs[slot.Id] = slot;
        return scope;
    }

    private static FormulaScope Readings(params double?[] readings) => With(Many("x", "Output", readings));

    private static FormulaScope Unit()
    {
        var scope = new FormulaScope();
        scope.Unit["make"] = new UnitAttributeValue("Make", FormulaValue.Of("GE"));
        scope.Unit["model"] = new UnitAttributeValue("Model", FormulaValue.Of("Optima"));
        scope.Unit["kvpMax"] = new UnitAttributeValue("Max tube potential", FormulaValue.Of(150.0));
        scope.Unit["hasTomo"] = new UnitAttributeValue("Has tomosynthesis", FormulaValue.Of(true));
        scope.Unit["empty"] = new UnitAttributeValue("Max tube potential", null);
        return scope;
    }

    private static FormulaError Error(string formula, FormulaScope? scope = null)
    {
        var result = Eval(formula, scope);
        Assert.False(result.Ok);
        Assert.Null(result.Value);
        return result.Error!;
    }

    private static void AssertSpan(FormulaError error, int start, int length) => Assert.Equal((start, length), (error.Start, error.Length));

    private static string Times(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

    // ------------------------------------------------------------------ lists

    [Fact]
    public void A_bare_multi_reading_input_is_a_list_of_its_readings()
    {
        var result = Eval("{x}", Readings(1, 2, 3));
        Assert.True(result.Ok);
        var value = result.Value!.Value;
        Assert.True(value.IsList);
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, value.List.ToArray());
        Assert.Null(result.Number);
    }

    [Fact]
    public void A_multi_reading_input_with_one_reading_entered_is_still_a_list()
    {
        Assert.True(Eval("{x}", Readings(4)).Value!.Value.IsList);
    }

    [Fact]
    public void A_single_reading_input_stays_a_number()
    {
        var scope = ScopeOf(("a", 7));
        Assert.Equal(7, Eval("{a}", scope).Number);
        Assert.Equal(8, Num("{a} + 1", scope));
    }

    [Fact]
    public void The_average_and_the_mean_of_a_multi_reading_input_are_the_mean()
    {
        var scope = Readings(1, 2, 6);
        Assert.Equal(3, Num("{x.average}", scope));
        Assert.Equal(3, Num("{x.mean}", scope));
    }

    [Theory]
    [InlineData("{x} + 1", 0, 3)]
    [InlineData("1 + {x}", 4, 3)]
    [InlineData("-{x}", 1, 3)]
    [InlineData("sqrt({x})", 5, 3)]
    [InlineData("abs({x})", 4, 3)]
    [InlineData("{x} < 1", 0, 3)]
    [InlineData("1 = {x}", 4, 3)]
    [InlineData("root(2, {x})", 8, 3)]
    [InlineData("sum_(i=1)^(2) {x}", 14, 3)]
    [InlineData("sum_(i=1)^({x}) 1", 11, 3)]
    public void A_list_where_a_number_is_needed_is_E300_at_the_list(string formula, int start, int length)
    {
        var error = Error(formula, Readings(1, 2));
        Assert.Equal("E300", error.Code);
        Assert.Contains("found a list of readings", error.Message);
        AssertSpan(error, start, length);
    }

    [Fact]
    public void A_list_where_true_or_false_is_needed_is_E300()
    {
        var error = Error("not {x}", Readings(1, 2));
        Assert.Equal("E300", error.Code);
        Assert.Equal("Expected a true/false value here, found a list of readings", error.Message);
    }

    [Theory]
    [InlineData("{x}")]
    [InlineData("{x.average}")]
    [InlineData("{x.mean}")]
    [InlineData("max({x})")]
    [InlineData("count({x})")]
    [InlineData("{x.sd}")]
    [InlineData("{x.cov}")]
    [InlineData("{x.min}")]
    [InlineData("{x.max}")]
    [InlineData("{x.range}")]
    [InlineData("{x.sum}")]
    [InlineData("{x.median}")]
    [InlineData("{x.worst}")]
    public void An_empty_reading_a_formula_needs_is_E301_and_names_the_reading(string formula)
    {
        var error = Error(formula, Readings(1, 2, null, 4));
        Assert.Equal("E301", error.Code);
        Assert.Equal("Reading 3 of \"Output\" is empty", error.Message);
    }

    [Fact]
    public void Only_the_reading_it_reads_has_to_be_there()
    {
        var scope = Readings(1, null, 3);
        Assert.Equal(1, Num("{x.first}", scope));
        Assert.Equal(3, Num("{x.last}", scope));
        Assert.Equal(1, Num("{x.1}", scope));
        Assert.Equal(3, Num("{x.count}", scope));
        var error = Error("{x.2}", scope);
        Assert.Equal("E301", error.Code);
        Assert.Equal("Reading 2 of \"Output\" is empty", error.Message);
    }

    [Theory]
    [InlineData("{x}")]
    [InlineData("{x.average}")]
    [InlineData("{x.first}")]
    [InlineData("{x.last}")]
    public void An_input_with_no_readings_yet_is_E301(string formula)
    {
        Assert.Equal("E301", Error(formula, Readings()).Code);
    }

    [Fact]
    public void An_empty_single_reading_keeps_todays_message_for_every_property()
    {
        var scope = Scope(("a", null, null));
        foreach (var formula in new[] { "{a}", "{a.average}", "{a.max}", "{a.first}", "{a.1}" })
        {
            var error = Error(formula, scope);
            Assert.Equal("E301", error.Code);
            Assert.Equal("Reading \"Input a\" is empty", error.Message);
        }
    }

    [Fact]
    public void A_reading_that_is_not_finite_is_E305_when_read_from_a_list()
    {
        Assert.Equal("E305", Error("{x.max}", Readings(1, double.NaN)).Code);
        Assert.Equal("E305", Error("{x.2}", Readings(1, double.PositiveInfinity)).Code);
        Assert.Equal("E305", Error("max({x})", Readings(double.NaN, 1)).Code);
    }

    [Fact]
    public void List_functions_take_a_list_or_arguments_or_both()
    {
        var scope = With(Many("x", "Output", 1, 5, 3), Many("y", "Other", 7, 2));
        Assert.Equal(5, Num("max({x})", scope));
        Assert.Equal(1, Num("min({x})", scope));
        Assert.Equal(3, Num("mean({x})", scope));
        Assert.Equal(3, Num("avg({x})", scope));
        Assert.Equal(3, Num("median({x})", scope));
        Assert.Equal(3, Num("count({x})", scope));
        Assert.Equal(2, Num("sd({x})", scope), 12);
        Assert.Equal(5, Num("worst({x})", scope));

        Assert.Equal(10, Num("max({x}, 10)", scope));
        Assert.Equal(7, Num("max({x}, {y})", scope));
        Assert.Equal(5, Num("count({x}, {y})", scope));
        Assert.Equal(3.6, Num("avg({x}, {y})", scope), 12);
    }

    [Fact]
    public void Functions_added_by_stage_b_give_the_documented_values()
    {
        Assert.Equal(2, Num("floor(2.9)"));
        Assert.Equal(3, Num("ceil(2.1)"));
        Assert.Equal(2, Num("round(2.5, 0)"));     // a half goes to the even digit
        Assert.Equal(4, Num("round(3.5, 0)"));
        Assert.Equal(-2, Num("round(-2.5, 0)"));
        Assert.Equal(1.23, Num("round(1.234, 2)"), 12);
        Assert.Equal(4, Num("avg(2, 4, 6)"));
        Assert.Equal(5, Num("median(1, 9, 5)"));
        Assert.Equal(3, Num("count(1, 2, 3)"));
    }

    // ------------------------------------------------------------------ input properties

    [Theory]
    [InlineData("average", 5.0)]
    [InlineData("mean", 5.0)]
    [InlineData("sd", 2.138089935299395)]
    [InlineData("cov", 0.427617987059879)]
    [InlineData("min", 2.0)]
    [InlineData("max", 9.0)]
    [InlineData("range", 7.0)]
    [InlineData("sum", 40.0)]
    [InlineData("count", 8.0)]
    [InlineData("median", 4.5)]
    [InlineData("first", 2.0)]
    [InlineData("last", 9.0)]
    [InlineData("worst", 9.0)]
    [InlineData("1", 2.0)]
    [InlineData("3", 4.0)]
    [InlineData("8", 9.0)]
    public void Every_input_property_of_a_multi_reading_input(string property, double expected)
    {
        Assert.Equal(expected, Num("{x." + property + "}", Readings(2, 4, 4, 4, 5, 5, 7, 9)), 12);
    }

    [Theory]
    [InlineData("average", 7.0)]
    [InlineData("mean", 7.0)]
    [InlineData("min", 7.0)]
    [InlineData("max", 7.0)]
    [InlineData("range", 0.0)]
    [InlineData("sum", 7.0)]
    [InlineData("count", 1.0)]
    [InlineData("median", 7.0)]
    [InlineData("first", 7.0)]
    [InlineData("last", 7.0)]
    [InlineData("worst", 7.0)]
    [InlineData("1", 7.0)]
    public void A_single_reading_behaves_as_a_one_item_list(string property, double expected)
    {
        Assert.Equal(expected, Num("{a." + property + "}", ScopeOf(("a", 7))));
    }

    [Fact]
    public void The_worst_reading_keeps_its_sign()
    {
        Assert.Equal(-5, Num("{x.worst}", Readings(1, -5, 4)));
    }

    [Fact]
    public void The_target_of_a_multi_reading_input_is_one_number()
    {
        var scope = With(new InputSlot("x", "Output", new double?[] { 1, 2 }, 80, "2"));
        Assert.Equal(80, Num("{x.target}", scope));
        Assert.Equal("No target for \"Output\"", Error("{x.target}", Readings(1, 2)).Message);
    }

    [Theory]
    [InlineData("{a.sd}", 6)]
    [InlineData("{a.cov}", 7)]
    public void Sd_and_cov_of_one_reading_are_E304(string formula, int length)
    {
        var error = Error(formula, ScopeOf(("a", 7)));
        Assert.Equal("E304", error.Code);
        AssertSpan(error, 0, length);
    }

    [Fact]
    public void An_unknown_property_and_an_index_outside_a_big_operator_are_E300()
    {
        var scope = Readings(1, 2);
        Assert.Equal("Unknown property .avg", Error("{x.avg}", scope).Message);
        var error = Error("{x.i}", scope);
        Assert.Equal("E300", error.Code);
        Assert.Equal("{x.i} is only allowed inside sum or product", error.Message);
    }

    // ------------------------------------------------------------------ E308

    [Fact]
    public void E308_a_reading_number_beyond_the_readings()
    {
        var error = Error("1 + {x.3}", Readings(1, 2));
        Assert.Equal("E308", error.Code);
        Assert.Equal("\"Output\" has 2 readings; reading 3 is needed", error.Message);
        AssertSpan(error, 4, 5);
    }

    [Fact]
    public void E308_for_a_single_reading_and_reading_zero_and_a_number_too_big_for_an_int()
    {
        Assert.Equal("\"Input a\" has 1 reading; reading 2 is needed", Error("{a.2}", ScopeOf(("a", 7))).Message);
        Assert.Equal("\"Output\" has 2 readings; reading 0 is needed", Error("{x.0}", Readings(1, 2)).Message);
        Assert.Equal("E308", Error("{x.99999999999999}", Readings(1, 2)).Code);
    }

    [Fact]
    public void E308_a_bound_index_out_of_range()
    {
        var error = Error("sum_(i=1)^(3) {x.i}", Readings(1, 2));
        Assert.Equal("E308", error.Code);
        Assert.Equal("\"Output\" has 2 readings; reading 3 is needed", error.Message);
        AssertSpan(error, 14, 5);

        Assert.Equal("E308", Error("sum_(i=0)^(1) {x.i}", Readings(1, 2)).Code);
    }

    [Fact]
    public void E301_a_bound_index_on_an_empty_reading()
    {
        Assert.Equal("Reading 2 of \"Output\" is empty", Error("sum_(i=1)^(n) {x.i}", Readings(1, null, 3)).Message);
    }

    // ------------------------------------------------------------------ big operators

    [Fact]
    public void Sum_and_product_run_their_index()
    {
        Assert.Equal(10, Num("sum_(i=1)^(4) i"));
        Assert.Equal(24, Num("product_(i=1)^(4) i"));
        Assert.Equal(14, Num("sum_(k=1)^3 k^2"));
        Assert.Equal(7, Num("sum_(i=1)^(3) i + 1"));
    }

    [Fact]
    public void An_empty_range_gives_the_identity()
    {
        Assert.Equal(0, Num("sum_(i=2)^(1) i"));
        Assert.Equal(1, Num("product_(i=2)^(1) i"));
    }

    [Fact]
    public void Nested_big_operators_see_the_outer_index()
    {
        Assert.Equal(9, Num("sum_(i=1)^(3) product_(j=1)^(i) j"));
    }

    [Fact]
    public void An_inner_index_shadows_the_outer_one_only_inside_it()
    {
        Assert.Equal(12, Num("sum_(i=1)^(2) sum_(i=1)^(3) i"));
        Assert.Equal(13, Num("sum_(i=1)^(2) (sum_(i=5)^(5) i + i)"));
    }

    [Fact]
    public void An_input_read_at_the_index()
    {
        Assert.Equal(60, Num("sum_(i=1)^(3) {x.i}", Readings(10, 20, 30)));
        Assert.Equal(6000, Num("product_(i=1)^(n) {x.i}", Readings(10, 20, 30)));
        Assert.Equal(7, Num("sum_(i=1)^(1) {a.i}", ScopeOf(("a", 7))));
    }

    [Fact]
    public void Bare_n_is_the_count_of_the_first_multi_reading_input_in_scope_order()
    {
        var scope = With(new InputSlot("a", "Single", 5, null), Many("b", "Second", 1, 2), Many("c", "Third", 1, 2, 3));
        Assert.Equal(2, Num("sum_(i=1)^(n) 1", scope));

        var other = With(Many("c", "Third", 1, 2, 3), Many("b", "Second", 1, 2));
        Assert.Equal(3, Num("sum_(i=1)^(n) 1", other));
        Assert.Equal(6, Num("sum_(i=1)^(n) n / n times i", other));

        // With equal counts the body may read any of them at the index.
        var equal = With(Many("a", "A", 1, 2, 3), Many("b", "B", 10, 20, 30));
        Assert.Equal(60, Num("sum_(i=1)^(n) {b.i}", equal));
    }

    [Fact]
    public void Bare_n_with_a_body_reading_an_input_of_another_count_is_E312()
    {
        var scope = With(Many("a", "Input A", 1, 2, 3), Many("b", "Input B", 1, 2, 3, 4, 5));
        var error = Error("sum_(i=1)^(n) {b.i}", scope);
        Assert.Equal("E312", error.Code);
        Assert.Contains("Input A", error.Message);
        Assert.Contains("Input B", error.Message);
        Assert.Contains("(3 and 5)", error.Message);
        Assert.Equal("E312", ErrorCode("product_(i=1)^(n) {b.i}", scope));
        Assert.Equal(6, Num("sum_(i=1)^(n) {a.i}", scope));
    }

    [Fact]
    public void An_index_named_n_is_the_index_in_the_body_and_the_count_in_the_limits()
    {
        Assert.Equal(6, Num("sum_(n=1)^(3) n"));
        Assert.Equal(6, Num("sum_(n=1)^(n) n", Readings(1, 2, 3)));
    }

    [Fact]
    public void Bare_n_with_no_multi_reading_input_is_a_problem()
    {
        var error = Error("sum_(i=1)^(n) i", ScopeOf(("a", 7)));
        Assert.Equal("E308", error.Code);
        AssertSpan(error, 11, 1);
    }

    [Fact]
    public void The_written_out_coefficient_of_variation_matches_the_property()
    {
        var scope = With(Many("exposure", "Exposure", 2, 4, 4, 4, 5, 5, 7, 9));
        const string formula = "sqrt(sum_(i=1)^({exposure.count}) ({exposure.i} - {exposure.average})^2 / ({exposure.count} - 1)) / {exposure.average} times 100";
        Assert.Equal(Num("{exposure.cov} times 100", scope), Num(formula, scope), 9);
    }

    [Fact]
    public void A_limit_that_is_not_whole_is_a_problem_at_the_limit()
    {
        var end = Error("sum_(i=1)^(2.5) i");
        Assert.Equal("E305", end.Code);
        Assert.Equal("The end of the sum must be a whole number", end.Message);
        AssertSpan(end, 11, 3);

        var start = Error("product_(i=0.5)^(3) i");
        Assert.Equal("E305", start.Code);
        Assert.Equal("The start of the product must be a whole number", start.Message);
        AssertSpan(start, 11, 3);

        Assert.Equal("E305", Error("sum_(i=1)^({a}) i", ScopeOf(("a", 2.5))).Code);
        Assert.Equal(6, Num("sum_(i=1)^(3.0000000001) i"));
    }

    [Theory]
    [InlineData("sum_(i=1)^(1e9) i", "too many terms")]
    [InlineData("product_(i=1)^(1e9) i", "too many terms")]
    [InlineData("sum_(i=1)^(100001) 1", "too many terms")]
    [InlineData("sum_(i=1)^(1e300) i", "too large")]
    [InlineData("sum_(i=-1e300)^(1) i", "too large")]
    public void An_absurd_range_is_a_problem_and_not_a_hang(string formula, string message)
    {
        var error = Error(formula);
        Assert.Equal("E305", error.Code);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void The_cap_on_terms_is_shared_by_one_evaluation()
    {
        Assert.Equal(100000, Num("sum_(i=1)^(100000) 1"));

        var side = Error("sum_(i=1)^(60000) 1 + sum_(i=1)^(60000) 1");
        Assert.Contains("too many terms", side.Message);
        AssertSpan(side, 22, 19);

        Assert.Contains("too many terms", Error("sum_(i=1)^(1000) sum_(j=1)^(1000) 1").Message);
        Assert.Contains("too many terms", Error(Times("sum_(i=1)^(3) ", 50) + "1").Message);
    }

    [Fact]
    public void A_sum_that_overflows_is_E305_at_the_operator()
    {
        var error = Error("1 + product_(i=1)^(400) 1e300");
        Assert.Equal("E305", error.Code);
        Assert.Equal("Result is not a finite number", error.Message);
        AssertSpan(error, 4, 25);
    }

    [Fact]
    public void The_body_of_a_big_operator_must_be_a_number()
    {
        Assert.Equal("E300", Error("sum_(i=1)^(2) (i < 1)").Code);
    }

    // ------------------------------------------------------------------ cases

    [Fact]
    public void Cases_gives_the_first_true_branch()
    {
        Assert.Equal(1, Num("cases(1 \"if\" 1 < 2, 2 \"if\" 1 < 2, 3 \"otherwise\")"));
        Assert.Equal(2, Num("cases(1 \"if\" 2 < 1, 2 \"if\" 1 < 2, 3 \"otherwise\")"));
        Assert.Equal(3, Num("cases(1 \"if\" 2 < 1, 2 \"if\" 2 < 1, 3 \"otherwise\")"));
    }

    [Fact]
    public void Cases_evaluates_only_the_branches_it_needs()
    {
        Assert.Equal(1, Num("cases(1 \"if\" 1 < 2, 1 / 0 \"otherwise\")"));
        Assert.Equal(2, Num("cases(1 / 0 \"if\" 2 < 1, 2 \"if\" 1 < 2, 3 \"if\" 1 / 0 > 0)"));
        Assert.Equal(4, Num("cases(4 \"otherwise\", 1 / 0 \"if\" 1 / 0 > 0)"));
    }

    [Fact]
    public void E313_no_branch_applies_and_there_is_no_otherwise()
    {
        const string cases = "cases(1 \"if\" 2 < 1)";
        var error = Error("2 + " + cases);
        Assert.Equal("E313", error.Code);
        Assert.Equal("No case applies", error.Message);
        AssertSpan(error, 4, cases.Length);
    }

    [Fact]
    public void A_case_condition_must_be_true_or_false()
    {
        var error = Error("cases(1 \"if\" 2, 3 \"otherwise\")");
        Assert.Equal("E300", error.Code);
        Assert.Equal("Expected a true/false value here, found a number", error.Message);
    }

    [Fact]
    public void Cases_inside_a_sum_sees_the_index()
    {
        Assert.Equal(5, Num("sum_(i=1)^(3) cases(i \"if\" i > 1, 0 \"otherwise\")"));
    }

    [Fact]
    public void The_guide_example_chooses_by_model()
    {
        var scope = Unit();
        scope.Inputs["dose"] = Many("dose", "Dose", 1, 5);
        Assert.Equal(5, Num("cases({dose.max} \"if\" {unit.make} = \"GE\", {dose.average} \"otherwise\")", scope));
        Assert.Equal(3, Num("cases({dose.max} \"if\" {unit.make} = \"Siemens\", {dose.average} \"otherwise\")", scope));
    }

    // ------------------------------------------------------------------ text comparison

    [Theory]
    [InlineData("{unit.make} = \"GE\"", true)]
    [InlineData("{unit.make} = \"ge\"", true)]
    [InlineData("\"gE\" = {unit.make}", true)]
    [InlineData("{unit.make} != \"Ge\"", false)]
    [InlineData("{unit.make} = \"Siemens\"", false)]
    [InlineData("{unit.make} != \"Siemens\"", true)]
    [InlineData("({unit.make}) = [\"GE\"]", true)]
    public void Text_is_compared_without_regard_to_case(string formula, bool expected)
    {
        Assert.Equal(expected, Bool(formula, Unit()));
    }

    [Theory]
    [InlineData("{unit.make} < \"GE\"")]
    [InlineData("{unit.make} >= \"GE\"")]
    [InlineData("\"GE\" > {unit.make}")]
    [InlineData("{unit.make} + 1")]
    [InlineData("1 + \"GE\"")]
    [InlineData("\"a\" = \"a\"")]
    [InlineData("{unit.make} = {unit.model}")]
    [InlineData("{unit.kvpMax} = \"GE\"")]
    [InlineData("{unit.make} = 1")]
    [InlineData("{unit.hasTomo} = \"yes\"")]
    [InlineData("abs({unit.make})")]
    [InlineData("not {unit.make}")]
    public void Any_other_use_of_text_is_E300(string formula)
    {
        Assert.Equal("E300", Error(formula, Unit()).Code);
    }

    [Fact]
    public void A_text_literal_on_its_own_is_a_text_value()
    {
        var result = Eval("\"abc\"");
        var value = result.Value!.Value;
        Assert.True(value.IsText);
        Assert.Equal("abc", value.Text);
        Assert.Null(result.Number);
    }

    // ------------------------------------------------------------------ unit attributes

    [Fact]
    public void Unit_attributes_are_numbers_booleans_or_text()
    {
        var scope = Unit();
        Assert.Equal(300, Num("{unit.kvpMax} times 2", scope));
        Assert.True(Bool("{unit.hasTomo}", scope));
        Assert.False(Bool("not {unit.hasTomo}", scope));
        Assert.Equal("GE", Eval("{unit.make}", scope).Value!.Value.Text);
        Assert.True(Bool("{unit.kvpMax} >= 125 and {unit.make} != \"Siemens\"", scope));
        Assert.Equal(3, Num("cases(3 \"if\" {unit.kvpMax} > 125, 2.5 \"otherwise\")", scope));
    }

    [Fact]
    public void E310_a_unit_attribute_with_no_value()
    {
        var error = Error("1 + {unit.empty}", Unit());
        Assert.Equal("E310", error.Code);
        Assert.Equal("This unit has no value for \"Max tube potential\"", error.Message);
        AssertSpan(error, 4, 12);
    }

    [Fact]
    public void E310_a_unit_attribute_this_unit_does_not_have_at_all()
    {
        var error = Error("{unit.maxKvp}", Unit());
        Assert.Equal("E310", error.Code);
        Assert.Equal("This unit has no value for \"maxKvp\"", error.Message);
    }

    [Fact]
    public void A_true_or_false_attribute_is_not_a_number()
    {
        Assert.Equal("E300", Error("{unit.hasTomo} + 1", Unit()).Code);
    }

    // ------------------------------------------------------------------ constants and symbols

    [Fact]
    public void Built_in_constants_win_over_the_scope()
    {
        Assert.Equal(Math.PI, Num("{const.pi}"));
        Assert.Equal(Math.E, Num("{const.e}"));

        var scope = new FormulaScope();
        scope.Constants["pi"] = 3;
        scope.Constants["e"] = 2;
        scope.Constants["k"] = 5;
        Assert.Equal(Math.PI, Num("{const.pi}", scope));
        Assert.Equal(Math.E, Num("{const.e}", scope));
        Assert.Equal(5, Num("{const.k}", scope));
    }

    [Theory]
    [InlineData("pi", 0, 2)]
    [InlineData("2 mu", 2, 2)]
    public void A_symbol_reached_at_evaluation_is_E300_with_the_hint(string formula, int start, int length)
    {
        var error = Error(formula);
        Assert.Equal("E300", error.Code);
        Assert.Contains("use {const.", error.Message);
        if (formula == "pi") Assert.Equal("{const.pi}", error.Suggestion);
        else Assert.Null(error.Suggestion);   // only pi and e are built in, so mu gets no click fix
        AssertSpan(error, start, length);
    }

    // ------------------------------------------------------------------ E311

    [Fact]
    public void E311_a_test_left_out_of_this_units_resolved_suite()
    {
        var scope = new FormulaScope();
        scope.Tests["hvl"] = new TestOutcome("HVL", OutcomeState.LeftOut, null);
        var error = Error("2 + {test.hvl.result}", scope);
        Assert.Equal("E311", error.Code);
        Assert.Equal("Not performed: needs \"HVL\", which doesn't apply to this unit", error.Message);
        Assert.True(error.IsNotPerformed);
        Assert.Equal("HVL", error.NotPerformedSource);
        AssertSpan(error, 4, 17);
    }

    // ------------------------------------------------------------------ physics helpers

    [Fact]
    public void Percent_error_and_deviation_take_a_number_or_a_list()
    {
        var scope = With(Many("x", "Output", 100, 95, 102), Many("y", "Measured", 11, 19), Many("t", "Set", 10, 20));
        Assert.Equal(-5, Num("percenterror({x}, 100)", scope), 12);
        Assert.Equal(10, Num("percenterror({y}, {t})", scope), 12);
        Assert.Equal(-5, Num("deviation({x}, 100)", scope), 12);
        Assert.Equal(1, Num("deviation({y}, {t})", scope), 12);
    }

    [Fact]
    public void A_single_reading_input_works_with_the_helpers()
    {
        var scope = Scope(("kvp80", 84, 80));
        Assert.Equal(5, Num("percenterror({kvp80}, {kvp80.target})", scope), 12);
    }

    [Fact]
    public void Linearity_and_cov_and_worst_give_the_documented_values()
    {
        var scope = With(Many("output", "Output", 1, 2.2), Many("mas", "mAs", 1, 2), Many("x", "X", 1, 2, 3));
        Assert.Equal(0.1 / 2.1, Num("linearity({output}, {mas})", scope), 12);
        Assert.Equal(0.5, Num("linearity({mas}, 2)", With(Many("mas", "mAs", 1, 3))), 12);
        Assert.Equal(0.5, Num("cov({x})", scope), 12);
        Assert.Equal(3, Num("worst({x})", scope));
    }

    [Fact]
    public void Interpolate_and_halfvalue_give_the_documented_values()
    {
        var scope = With(Many("xs", "X", 0, 1, 2, 3), Many("ys", "Y", 0, 10, 20, 30));
        Assert.Equal(15, Num("interpolate({xs}, {ys}, 1.5)", scope), 12);

        var layers = With(Many("thickness", "Thickness", 0, 1, 2), Many("reading", "Reading", 8, 4, 2));
        Assert.Equal(1, Num("halfvalue({thickness}, {reading})", layers), 12);
    }

    [Fact]
    public void Linfit_is_read_with_a_subscript()
    {
        var scope = With(Many("xs", "X", 1, 2, 3), Many("ys", "Y", 3, 5, 7));
        Assert.Equal(2, Num("linfit({xs}, {ys})_1", scope), 12);
        Assert.Equal(1, Num("linfit({xs}, {ys})_2", scope), 12);
        Assert.Equal(1, Num("linfit({xs}, {ys})_3", scope), 12);
        Assert.Equal(2, Num("(linfit({xs}, {ys}))_1", scope), 12);
        Assert.Equal(3, Eval("linfit({xs}, {ys})", scope).Value!.Value.List.Count);
    }

    [Fact]
    public void Polynomial_fits_recover_an_exact_quadratic_and_match_linfit_at_degree_1()
    {
        // y = 0.0001 x² + 0.002 x + 0.05 over the kVp sweep: the fit must find it exactly.
        double[] kv = { 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140 };
        var y = kv.Select(x => 0.0001 * x * x + 0.002 * x + 0.05).ToArray();
        var scope = With(Many("kv", "kVp", kv.Select(v => (double?)v).ToArray()), Many("out", "Output", y.Select(v => (double?)v).ToArray()));
        Assert.Equal(0.0001 * 85 * 85 + 0.002 * 85 + 0.05, Num("polyval({kv}, {out}, 2, 85)", scope), 9);
        Assert.Equal(1, Num("polyrsq({kv}, {out}, 2)", scope), 9);
        Assert.Equal(0.05, Num("polycoef({kv}, {out}, 2, 0)", scope), 9);
        Assert.Equal(0.002, Num("polycoef({kv}, {out}, 2, 1)", scope), 9);
        Assert.Equal(0.0001, Num("polycoef({kv}, {out}, 2, 2)", scope), 9);
        Assert.Equal(0, Num("polycoef({kv}, {out}, 4, 4)", scope), 9);    // a higher degree adds nothing

        var line = With(Many("xs", "X", 1, 2, 3, 4), Many("ys", "Y", 3, 5.5, 7, 9.5));
        Assert.Equal(Num("linfit({xs}, {ys})_1", line), Num("polycoef({xs}, {ys}, 1, 1)", line), 9);
        Assert.Equal(Num("linfit({xs}, {ys})_3", line), Num("polyrsq({xs}, {ys}, 1)", line), 9);
    }

    [Fact]
    public void Polynomial_fits_refuse_a_bad_degree_too_few_points_and_a_bad_power()
    {
        var scope = With(Many("xs", "X", 1, 2, 3), Many("ys", "Y", 3, 5, 7));
        Assert.Contains("whole number from 1 to 4", Error("polyrsq({xs}, {ys}, 5)", scope).Message);
        Assert.Contains("whole number from 1 to 4", Error("polyrsq({xs}, {ys}, 1.5)", scope).Message);
        Assert.Contains("at least 4 different x values", Error("polyval({xs}, {ys}, 3, 2)", scope).Message);
        Assert.Equal("E300", Error("polycoef({xs}, {ys}, 2, 3)", scope).Code);
        Assert.Equal("E312", Error("polyrsq({xs}, {ys}, 1)", With(Many("xs", "X", 1, 2, 3), Many("ys", "Y", 1, 2))).Code);
    }

    [Fact]
    public void A_wrong_subscript_is_E300()
    {
        var scope = With(Many("xs", "X", 1, 2, 3), Many("ys", "Y", 3, 5, 7));
        var error = Error("linfit({xs}, {ys})_4", scope);
        Assert.Equal("E300", error.Code);
        Assert.Contains("needs _1 (slope)", error.Message);
        Assert.Equal("E300", Error("linfit({xs}, {ys})_1.5", scope).Code);
        Assert.Equal("E300", Error("{a}_1", ScopeOf(("a", 7))).Code);
        Assert.Equal("E300", Error("mu_0").Code);
    }

    // ------------------------------------------------------------------ FormulaMath failures

    [Fact]
    public void E309_interpolate_outside_the_measured_range()
    {
        var scope = With(Many("xs", "X", 0, 1, 2, 3), Many("ys", "Y", 0, 10, 20, 30));
        const string call = "interpolate({xs}, {ys}, 3.2)";
        var error = Error("1 + " + call, scope);
        Assert.Equal("E309", error.Code);
        Assert.Equal("The value 3.2 is outside the measured range 0 to 3", error.Message);
        AssertSpan(error, 4, call.Length);
    }

    [Fact]
    public void E309_halfvalue_that_never_reaches_half()
    {
        var scope = With(Many("thickness", "Thickness", 0, 1, 2), Many("reading", "Reading", 10, 9, 8));
        var error = Error("halfvalue({thickness}, {reading})", scope);
        Assert.Equal("E309", error.Code);
        Assert.Equal("The value 5 is outside the measured range 8 to 10", error.Message);
        AssertSpan(error, 0, 33);
    }

    [Theory]
    [InlineData("linearity({output}, {mas})")]
    [InlineData("percenterror({output}, {mas})")]
    [InlineData("deviation({output}, {mas})")]
    [InlineData("linfit({output}, {mas})")]
    [InlineData("halfvalue({output}, {mas})")]
    public void E312_names_the_two_inputs(string formula)
    {
        var scope = With(Many("output", "Output", 1, 2, 3), Many("mas", "mAs", 1, 2, 3, 4));
        var error = Error("1 + " + formula, scope);
        Assert.Equal("E312", error.Code);
        Assert.Equal("\"Output\" and \"mAs\" need the same number of readings (3 and 4)", error.Message);
        AssertSpan(error, 4, formula.Length);
    }

    [Fact]
    public void E312_names_the_inputs_of_interpolate_too()
    {
        var scope = With(Many("output", "Output", 1, 2, 3), Many("mas", "mAs", 1, 2));
        Assert.Equal("\"Output\" and \"mAs\" need the same number of readings (3 and 2)", Error("interpolate({output}, {mas}, 1)", scope).Message);
    }

    [Fact]
    public void E312_without_two_inputs_to_name_keeps_the_general_message()
    {
        var scope = With(Many("a", "A", 1, 2), Many("xs", "X", 1, 2, 3), Many("ys", "Y", 3, 5, 7));
        var error = Error("linearity({a}, linfit({xs}, {ys}))", scope);
        Assert.Equal("E312", error.Code);
        Assert.Equal("The two lists need the same number of readings (2 and 3)", error.Message);
    }

    [Theory]
    [InlineData("1 + sd({a})", 4, 7, "sd needs at least 2 values")]
    [InlineData("1 + cov({a})", 4, 8, "sd needs at least 2 values")]
    [InlineData("1 + linfit({a}, {b})_1", 4, 16, "linfit needs at least 2 values")]
    [InlineData("1 + interpolate({a}, {b}, 1)", 4, 24, "interpolate needs at least 2 values")]
    [InlineData("1 + halfvalue({a}, {b})", 4, 19, "halfvalue needs at least 2 values")]
    [InlineData("1 + linearity({a}, 2)", 4, 17, "linearity needs at least 2 values")]
    public void E304_too_few_values_at_the_call(string formula, int start, int length, string message)
    {
        var error = Error(formula, ScopeOf(("a", 1), ("b", 2)));
        Assert.Equal("E304", error.Code);
        Assert.Equal(message, error.Message);
        AssertSpan(error, start, length);
    }

    [Theory]
    [InlineData("percenterror({x}, 0)", "percenterror needs a non-zero target")]
    [InlineData("linearity({x}, 0)", "linearity needs a target above zero")]
    [InlineData("cov({x})", null)]
    [InlineData("{x.cov}", null)]
    [InlineData("linfit({y}, {x})_1", "linfit needs x values that are not all the same")]
    public void A_zero_divisor_in_a_helper_is_E302(string formula, string? message)
    {
        var scope = With(Many("x", "X", -1, 1), Many("y", "Y", 2, 2));
        var error = Error(formula, scope);
        Assert.Equal("E302", error.Code);
        if (message is not null) Assert.Equal(message, error.Message);
    }

    [Fact]
    public void Linearity_whose_ratios_sum_to_zero_is_E302()
    {
        Assert.Equal("E302", Error("linearity({x}, 1)", Readings(-1, 1)).Code);
    }

    [Theory]
    [InlineData("round(1, 0.5)", "round needs a whole number of decimals from 0 to 15")]
    [InlineData("round(1, 16)", "round needs a whole number of decimals from 0 to 15")]
    [InlineData("halfvalue({x}, {x})", "halfvalue needs a positive first reading")]
    public void A_value_the_helper_refuses_is_E305_with_its_message(string formula, string message)
    {
        var error = Error(formula, Readings(0, 1));
        Assert.Equal("E305", error.Code);
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public void A_list_function_that_overflows_keeps_the_E305_message()
    {
        var error = Error("mean(1e308, 1e308)");
        Assert.Equal("E305", error.Code);
        Assert.Equal("Result is not a finite number", error.Message);
    }

    // ------------------------------------------------------------------ worst

    [Theory]
    [InlineData("worst(1, -5, 3)")]
    [InlineData("(worst(1, -5, 3))")]
    [InlineData("[(worst(1, -5, 3))]")]
    public void WorstIndex_survives_brackets_round_the_root(string formula)
    {
        var result = Eval(formula);
        Assert.Equal(-5, result.Number);
        Assert.Equal(1, result.WorstIndex);
    }

    [Theory]
    [InlineData("1 + worst(1, -5, 3)")]
    [InlineData("-worst(1, -5, 3)")]
    [InlineData("max(worst(1, -5, 3), 0)")]
    public void WorstIndex_is_only_for_a_worst_at_the_root(string formula)
    {
        Assert.Null(Eval(formula).WorstIndex);
    }

    [Fact]
    public void WorstIndex_is_the_argument_when_arguments_are_lists()
    {
        var scope = With(Many("a", "A", 1, 2), Many("b", "B", 3, -7));
        var result = Eval("worst({a}, {b})", scope);
        Assert.Equal(-7, result.Number);
        Assert.Equal(1, result.WorstIndex);
        Assert.Equal(0, Eval("worst({b})", scope).WorstIndex);
    }

    // ------------------------------------------------------------------ total

    [Fact]
    public void An_error_inside_a_sum_never_comes_with_a_value()
    {
        var result = Eval("sum_(i=1)^(2) 1 / (i - 1)");
        Assert.Equal("E302", result.Error!.Code);
        Assert.Null(result.Value);
    }
}
