using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>The whole formula language at parse level (Stage B spec §2.2): tree shapes, Start/Length spans and error codes.</summary>
public class FormulaParserLanguageTests
{
    private static T Root<T>(string text) where T : Expr
    {
        var result = FormulaParser.Parse(text);
        Assert.True(result.Ok, result.Errors.FirstOrDefault()?.ToString());
        return Assert.IsType<T>(result.Root);
    }

    private static void AssertSpan(Expr e, int start, int length) => Assert.Equal((start, length), (e.Start, e.Length));

    // ------------------------------------------------------------------ lexer

    [Fact]
    public void Lexer_reads_brackets_underscore_and_text()
    {
        var lexed = FormulaLexer.Tokenize("[ ] _ \"a b\"");
        Assert.Empty(lexed.Errors);
        Assert.Equal(new[] { TokenKind.LBracket, TokenKind.RBracket, TokenKind.Underscore, TokenKind.String, TokenKind.End }, lexed.Tokens.Select(t => t.Kind));
        Assert.Equal("a b", lexed.Tokens[3].Text);
        Assert.Equal((6, 5), (lexed.Tokens[3].Start, lexed.Tokens[3].Length));
    }

    // ------------------------------------------------------------------ numbers

    [Theory]
    [InlineData("1e-3", 0.001)]
    [InlineData("1E3", 1000.0)]
    [InlineData("2.5e+2", 250.0)]
    [InlineData("1.5e0", 1.5)]
    public void Scientific_numbers_are_one_number(string text, double value)
    {
        var number = Root<NumberExpr>(text);
        Assert.Equal(value, number.Value, 12);
        AssertSpan(number, 0, text.Length);
    }

    [Fact]
    public void An_e_without_digits_is_not_an_exponent()
    {
        var error = ParseError("2e");
        Assert.Equal("F101", error.Code);
        Assert.Contains("variables need braces: {const.e}", error.Message);
        Assert.Equal(1, error.Start);
    }

    [Fact]
    public void A_scientific_number_too_large_for_a_double_is_F101()
    {
        var error = ParseError("1e999");
        Assert.Equal("F101", error.Code);
        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public void Two_scientific_numbers_side_by_side_are_still_an_error()
    {
        Assert.Equal("F101", ParseError("1e3 2").Code);
    }

    // ------------------------------------------------------------------ comments

    [Fact]
    public void A_comment_runs_to_the_end_of_the_line()
    {
        var sum = Root<BinaryExpr>("1 + // note {\n 2 // more \"");
        Assert.Equal("+", sum.Op);
        Assert.Equal(2, Assert.IsType<NumberExpr>(sum.Right).Value);
        AssertSpan(sum.Right, 15, 1);
    }

    [Fact]
    public void A_formula_of_only_a_comment_is_empty()
    {
        Assert.Contains("Unexpected end", ParseError("// nothing").Message);
    }

    [Fact]
    public void A_single_slash_still_divides()
    {
        Assert.Equal("/", Root<BinaryExpr>("1 / 2").Op);
    }

    // ------------------------------------------------------------------ brackets

    [Fact]
    public void Round_brackets_are_a_group_spanning_the_brackets()
    {
        var group = Root<GroupExpr>("(1 + 2)");
        Assert.Equal(BracketKind.Round, group.Bracket);
        AssertSpan(group, 0, 7);
        var inner = Assert.IsType<BinaryExpr>(group.Inner);
        AssertSpan(inner, 1, 5);
    }

    [Fact]
    public void Square_brackets_group_and_multiply_like_round_ones()
    {
        var product = Root<BinaryExpr>("[1 + 2] * 3");
        var group = Assert.IsType<GroupExpr>(product.Left);
        Assert.Equal(BracketKind.Square, group.Bracket);
        AssertSpan(group, 0, 7);
        AssertSpan(product, 0, 11);

        var juxtaposed = Root<BinaryExpr>("2 [3]");
        Assert.Equal(MultiplySpelling.Juxtaposition, juxtaposed.Spelling);
        Assert.IsType<GroupExpr>(juxtaposed.Right);
    }

    [Fact]
    public void Groups_nest()
    {
        var outer = Root<GroupExpr>("[(1)]");
        var inner = Assert.IsType<GroupExpr>(outer.Inner);
        Assert.Equal(BracketKind.Round, inner.Bracket);
        AssertSpan(inner, 1, 3);
    }

    [Fact]
    public void Bracket_errors_name_the_bracket()
    {
        var mismatched = ParseError("(1]");
        Assert.Equal("F101", mismatched.Code);
        Assert.Contains("Unexpected \"]\" at 3", mismatched.Message);
        Assert.Equal(2, mismatched.Start);

        var unclosed = ParseError("  [1");
        Assert.Equal("F101", unclosed.Code);
        Assert.Contains("Unclosed \"[\"", unclosed.Message);
        Assert.Equal(2, unclosed.Start);

        Assert.Equal("F101", ParseError("[]").Code);
    }

    // ------------------------------------------------------------------ text

    [Fact]
    public void Text_compared_with_a_unit_attribute_parses()
    {
        var comparison = Root<BinaryExpr>("{unit.make} = \"GE\"");
        Assert.Equal("=", comparison.Op);
        var text = Assert.IsType<StringExpr>(comparison.Right);
        Assert.Equal("GE", text.Value);
        AssertSpan(text, 14, 4);
    }

    [Fact]
    public void Curly_quotes_read_as_quotes()
    {
        Assert.Equal("GE", Root<StringExpr>("“GE”").Value);
    }

    [Fact]
    public void Text_in_arithmetic_parses_and_is_left_to_the_validator()
    {
        Assert.IsType<StringExpr>(Root<BinaryExpr>("\"a\" + 1").Left);
    }

    [Theory]
    [InlineData("\"a\" 2")]
    [InlineData("2 \"a\"")]
    [InlineData("{x} \"a\"")]
    public void Text_never_juxtaposes(string text)
    {
        var error = ParseError(text);
        Assert.Equal("F101", error.Code);
        Assert.Contains("Unexpected", error.Message);
    }

    [Fact]
    public void Unclosed_text_is_F101_at_the_quote()
    {
        var error = ParseError("1 + \"abc\n\"");
        Assert.Equal("F101", error.Code);
        Assert.Contains("closing quote", error.Message);
        Assert.Equal((4, 4), (error.Start, error.Length));
    }

    // ------------------------------------------------------------------ multiply spelling

    [Theory]
    [InlineData("2 * 3", MultiplySpelling.Star)]
    [InlineData("2 times 3", MultiplySpelling.Times)]
    [InlineData("2 × 3", MultiplySpelling.Times)]
    [InlineData("2 dot 3", MultiplySpelling.Dot)]
    [InlineData("2 · 3", MultiplySpelling.Dot)]
    [InlineData("2 {x}", MultiplySpelling.Juxtaposition)]
    [InlineData("{a} {b}", MultiplySpelling.Juxtaposition)]
    [InlineData("(2) 3", MultiplySpelling.Juxtaposition)]
    public void The_multiply_spelling_is_recorded(string text, MultiplySpelling spelling)
    {
        var product = Root<BinaryExpr>(text);
        Assert.Equal("*", product.Op);
        Assert.Equal(spelling, product.Spelling);
    }

    [Fact]
    public void Pasted_minus_signs_subtract_and_keep_their_positions()
    {
        var difference = Root<BinaryExpr>("5 − 3");
        Assert.Equal("-", difference.Op);
        AssertSpan(difference.Right, 4, 1);
        Assert.Equal("-", Root<BinaryExpr>("5 – 3").Op);
    }

    // ------------------------------------------------------------------ big operators

    [Fact]
    public void A_sum_has_an_index_limits_and_a_body()
    {
        var sum = Root<BigOperatorExpr>("sum_(i=1)^(n) {x.i}");
        Assert.Equal(BigOperatorKind.Sum, sum.Kind);
        Assert.Equal("i", sum.IndexName);
        AssertSpan(sum, 0, 19);

        var lower = Assert.IsType<NumberExpr>(sum.Lower);
        Assert.Equal(1, lower.Value);
        AssertSpan(lower, 7, 1);

        var upper = Assert.IsType<ReadingCountExpr>(sum.Upper);
        AssertSpan(upper, 11, 1);

        var body = Assert.IsType<VariableExpr>(sum.Body);
        Assert.Equal((VariableKind.Input, "x", (string?)"i"), (body.Kind, body.Name, body.Property));
        AssertSpan(body, 14, 5);
    }

    [Fact]
    public void A_product_binds_its_index_as_a_bare_word_in_the_body()
    {
        var product = Root<BigOperatorExpr>("product_(k=1)^(3) k^2");
        Assert.Equal(BigOperatorKind.Product, product.Kind);
        Assert.Equal(3, Assert.IsType<NumberExpr>(product.Upper).Value);
        AssertSpan(product, 0, 21);

        var power = Assert.IsType<BinaryExpr>(product.Body);
        Assert.Equal("^", power.Op);
        var index = Assert.IsType<BoundIndexExpr>(power.Left);
        Assert.Equal("k", index.Name);
        AssertSpan(index, 18, 1);
    }

    [Fact]
    public void The_body_is_one_multiplicative_term()
    {
        var sum = Root<BinaryExpr>("sum_(i=1)^(3) i + 1");
        Assert.Equal("+", sum.Op);
        var big = Assert.IsType<BigOperatorExpr>(sum.Left);
        Assert.IsType<BoundIndexExpr>(big.Body);

        var scaled = Root<BigOperatorExpr>("sum_(i=1)^(3) 2 i / 4");
        var division = Assert.IsType<BinaryExpr>(scaled.Body);
        Assert.Equal("/", division.Op);
        Assert.Equal(MultiplySpelling.Juxtaposition, Assert.IsType<BinaryExpr>(division.Left).Spelling);
    }

    [Fact]
    public void A_big_operator_juxtaposes_after_a_number()
    {
        var product = Root<BinaryExpr>("2 sum_(i=1)^(3) i");
        Assert.Equal(MultiplySpelling.Juxtaposition, product.Spelling);
        Assert.IsType<BigOperatorExpr>(product.Right);
    }

    [Fact]
    public void The_upper_limit_may_go_without_brackets_or_be_any_primary()
    {
        Assert.IsType<ReadingCountExpr>(Root<BigOperatorExpr>("sum_(i=1)^n i").Upper);
        Assert.Equal(5, Assert.IsType<NumberExpr>(Root<BigOperatorExpr>("sum_(i=1)^5 i").Upper).Value);

        var count = Assert.IsType<VariableExpr>(Root<BigOperatorExpr>("sum_(i=1)^({x.count}) i").Upper);
        Assert.Equal("count", count.Property);

        Assert.IsType<BinaryExpr>(Root<BigOperatorExpr>("sum_(i=1)^(n - 1) i").Upper);
    }

    [Fact]
    public void An_index_named_n_is_the_index_in_the_body_and_the_count_in_the_limits()
    {
        var sum = Root<BigOperatorExpr>("sum_(n=1)^(n) n");
        Assert.IsType<ReadingCountExpr>(sum.Upper);
        Assert.Equal("n", Assert.IsType<BoundIndexExpr>(sum.Body).Name);
    }

    [Fact]
    public void Nested_big_operators_see_the_outer_index_in_their_limits()
    {
        var outer = Root<BigOperatorExpr>("sum_(i=1)^(n) product_(j=1)^(i) j");
        var inner = Assert.IsType<BigOperatorExpr>(outer.Body);
        Assert.Equal("i", Assert.IsType<BoundIndexExpr>(inner.Upper).Name);
        Assert.Equal("j", Assert.IsType<BoundIndexExpr>(inner.Body).Name);
    }

    [Fact]
    public void The_index_is_not_bound_in_its_own_limits_or_after_the_body()
    {
        var inLimit = ParseError("sum_(i=1)^(i) i");
        Assert.Equal("F101", inLimit.Code);
        Assert.Equal(11, inLimit.Start);

        var after = ParseError("sum_(i=1)^(3) i + i");
        Assert.Equal("F101", after.Code);
        Assert.Contains("variables need braces: {i}", after.Message);
        Assert.Equal(18, after.Start);
    }

    [Theory]
    [InlineData("n")]
    [InlineData("n + 1")]
    public void Bare_n_outside_a_big_operator_asks_for_braces(string text)
    {
        var error = ParseError(text);
        Assert.Equal("F101", error.Code);
        Assert.Contains("variables need braces: {n}", error.Message);
    }

    [Theory]
    [InlineData("sum", "needs limits")]
    [InlineData("sum 1", "needs limits")]
    [InlineData("product_i", "needs limits")]
    [InlineData("sum_(1=1)^(2) 3", "Name the index")]
    [InlineData("sum_(i)^(2) 3", "Name the index")]
    [InlineData("sum_(max=1)^(2) 3", "Name the index")]
    [InlineData("sum_(and=1)^(2) 3", "Name the index")]
    [InlineData("sum_(i=1) 3", "needs an upper limit")]
    [InlineData("sum_(i=1)", "needs an upper limit")]
    [InlineData("sum_(i=1)^(3)", "Unexpected end")]
    [InlineData("sum_(i=1", "Unclosed \"(\"")]
    public void A_malformed_big_operator_is_F101(string text, string message)
    {
        var error = ParseError(text);
        Assert.Equal("F101", error.Code);
        Assert.Contains(message, error.Message);
    }

    // ------------------------------------------------------------------ cases

    [Fact]
    public void Cases_keeps_its_branches_in_order()
    {
        const string text = "cases(1 \"if\" {a} > 0, 2 \"otherwise\")";
        var cases = Root<CasesExpr>(text);
        AssertSpan(cases, 0, text.Length);
        Assert.Equal(2, cases.Branches.Count);

        var first = cases.Branches[0];
        Assert.False(first.IsOtherwise);
        Assert.Equal(1, Assert.IsType<NumberExpr>(first.Value).Value);
        Assert.Equal(">", Assert.IsType<BinaryExpr>(first.Condition).Op);

        var second = cases.Branches[1];
        Assert.True(second.IsOtherwise);
        Assert.Null(second.Condition);
        Assert.Equal(2, Assert.IsType<NumberExpr>(second.Value).Value);
    }

    [Fact]
    public void Cases_may_have_no_otherwise_and_any_expression_as_a_value()
    {
        var cases = Root<CasesExpr>("cases({a} + 1 \"if\" {b} > 0 and {c} > 0)");
        var branch = Assert.Single(cases.Branches);
        Assert.Equal("+", Assert.IsType<BinaryExpr>(branch.Value).Op);
        Assert.Equal("and", Assert.IsType<BinaryExpr>(branch.Condition).Op);
    }

    [Fact]
    public void Cases_labels_may_have_spaces_round_them()
    {
        Assert.False(Root<CasesExpr>("cases(1 \" if \" 2 > 1)").Branches[0].IsOtherwise);
    }

    [Fact]
    public void Cases_sees_the_index_of_an_enclosing_sum()
    {
        var sum = Root<BigOperatorExpr>("sum_(i=1)^(n) cases(i \"if\" i > 1, n \"otherwise\")");
        var cases = Assert.IsType<CasesExpr>(sum.Body);
        Assert.IsType<BoundIndexExpr>(cases.Branches[0].Value);
        Assert.IsType<ReadingCountExpr>(cases.Branches[1].Value);
    }

    [Fact]
    public void A_branch_without_a_label_is_F103_at_its_value()
    {
        var error = ParseError("cases(1 + 2, 3 \"otherwise\")");
        Assert.Equal("F103", error.Code);
        Assert.Equal((6, 5), (error.Start, error.Length));
    }

    [Fact]
    public void A_wrong_label_is_F103_at_the_label()
    {
        var error = ParseError("cases(1 \"when\" 2)");
        Assert.Equal("F103", error.Code);
        Assert.Contains("when", error.Message);
        Assert.Equal((8, 6), (error.Start, error.Length));
    }

    [Fact]
    public void Cases_with_no_branch_is_F103()
    {
        var error = ParseError("cases()");
        Assert.Equal("F103", error.Code);
        Assert.Equal((0, 7), (error.Start, error.Length));
    }

    [Fact]
    public void Cases_needs_brackets_and_a_close()
    {
        Assert.Equal("F104", ParseError("cases 1").Code);
        Assert.Contains("Unclosed \"(\" at 6", ParseError("cases(1 \"if\" 2").Message);
        Assert.Contains("Unclosed \"(\" at 6", ParseError("cases(1").Message);
    }

    // ------------------------------------------------------------------ subscripts

    [Fact]
    public void A_call_can_carry_a_subscript()
    {
        var subscript = Root<SubscriptExpr>("linfit({xs}, {ys})_1");
        AssertSpan(subscript, 0, 20);
        Assert.Equal("linfit", Assert.IsType<CallExpr>(subscript.Base).Name);
        var index = Assert.IsType<NumberExpr>(subscript.Subscript);
        Assert.Equal(1, index.Value);
        AssertSpan(index, 19, 1);
    }

    [Fact]
    public void A_subscript_binds_tighter_than_a_power()
    {
        var power = Root<BinaryExpr>("mu_0^2");
        Assert.Equal("^", power.Op);
        Assert.IsType<SubscriptExpr>(power.Left);
    }

    [Fact]
    public void A_bracketed_subscript_and_chained_subscripts_parse()
    {
        Assert.IsType<GroupExpr>(Root<SubscriptExpr>("{x}_(1)").Subscript);

        var outer = Root<SubscriptExpr>("{x}_1_2");
        Assert.Equal(2, Assert.IsType<NumberExpr>(outer.Subscript).Value);
        Assert.IsType<SubscriptExpr>(outer.Base);
    }

    [Fact]
    public void A_subscript_needs_something_after_the_underscore()
    {
        Assert.Contains("Unexpected end", ParseError("{x}_").Message);
        Assert.Equal("F101", ParseError("_1").Code);
    }

    [Fact]
    public void A_function_name_with_a_subscript_but_no_call_is_F104()
    {
        Assert.Equal("F104", ParseError("linfit_1").Code);
    }

    [Fact]
    public void Text_can_carry_a_subscript()
    {
        Assert.Equal("kVp", Assert.IsType<StringExpr>(Root<SubscriptExpr>("\"kVp\"_80").Base).Value);
    }

    // ------------------------------------------------------------------ Greek letters

    [Theory]
    [InlineData("pi")]
    [InlineData("alpha")]
    [InlineData("mu")]
    [InlineData("omega")]
    public void A_Greek_letter_is_a_symbol(string text)
    {
        var symbol = Root<SymbolExpr>(text);
        Assert.Equal(text, symbol.Name);
        AssertSpan(symbol, 0, text.Length);
    }

    [Fact]
    public void A_Greek_letter_with_a_subscript_or_in_an_operation_stays_a_symbol_for_the_validator()
    {
        Assert.Equal("mu", Assert.IsType<SymbolExpr>(Root<SubscriptExpr>("mu_0").Base).Name);
        Assert.IsType<SymbolExpr>(Root<BinaryExpr>("2 pi").Right);
        Assert.IsType<SymbolExpr>(Root<BinaryExpr>("mu / rho").Left);
    }

    [Fact]
    public void A_Greek_letter_called_like_a_function_is_F103_with_the_hint()
    {
        var error = ParseError("1 + pi(2)");
        Assert.Equal("F103", error.Code);
        Assert.Contains("use {const.pi}", error.Message);
        Assert.Equal("{const.pi}", error.Suggestion);
        Assert.Equal((4, 2), (error.Start, error.Length));
    }

    [Fact]
    public void A_big_operator_index_can_shadow_a_Greek_letter()
    {
        Assert.Equal("mu", Assert.IsType<BoundIndexExpr>(Root<BigOperatorExpr>("sum_(mu=1)^(3) mu").Body).Name);
    }

    // ------------------------------------------------------------------ variables

    [Fact]
    public void Unit_attributes_are_their_own_kind()
    {
        var unit = Root<VariableExpr>("{unit.maxKvp}");
        Assert.Equal((VariableKind.Unit, "maxKvp", (string?)null, "unit.maxKvp"), (unit.Kind, unit.Name, unit.Property, unit.Raw));
        AssertSpan(unit, 0, 13);

        Assert.Equal(VariableKind.Input, Root<VariableExpr>("{unit}").Kind);
        Assert.Equal(VariableKind.Unknown, Root<VariableExpr>("{unit.a.b}").Kind);
    }

    [Theory]
    [InlineData("{x.1}", "1")]
    [InlineData("{x.12}", "12")]
    [InlineData("{x.sd}", "sd")]
    [InlineData("{x.i}", "i")]
    public void Input_properties_include_reading_numbers(string text, string property)
    {
        var variable = Root<VariableExpr>(text);
        Assert.Equal((VariableKind.Input, "x", (string?)property), (variable.Kind, variable.Name, variable.Property));
    }

    [Theory]
    [InlineData("{const.1}")]
    [InlineData("{unit.1}")]
    [InlineData("{test.1}")]
    [InlineData("{test.1.result}")]
    [InlineData("{x.1a}")]
    [InlineData("{x.1.2}")]
    [InlineData("{1.x}")]
    public void A_number_is_only_a_property_of_an_input(string text)
    {
        Assert.Equal("F101", ParseError(text).Code);
    }

    // ------------------------------------------------------------------ the unsupported

    [Fact]
    public void An_unknown_function_is_still_F103()
    {
        var error = ParseError("foo(1)");
        Assert.Equal("F103", error.Code);
        Assert.Contains("\"foo\" is not supported", error.Message);
    }

    [Fact]
    public void A_sum_written_as_a_call_is_F103_and_shows_the_form_to_write()
    {
        var error = ParseError("sum(1, 2)");
        Assert.Equal("F103", error.Code);
        Assert.Contains("sum_(i=1)^(n)", error.Message);
    }

    // ------------------------------------------------------------------ the depth cap

    public static TheoryData<string> DeepFormulas()
    {
        static string Times(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

        return new TheoryData<string>
        {
            Times("[", 1500),
            Times("[", 500) + "1" + Times("]", 500),
            Times("(", 300) + Times("[", 300) + "1",
            Times("cases(", 300),
            Times("cases(1 \"if\" ", 150) + "1",
            Times("sum_(i=1)^(3) ", 142) + "1",
            Times("sum_(i=", 280),
            Times("sum_(i=1)^(", 180),
            Times("{x}_(", 300),
            Times("2^[", 600),
            Times("max(", 450),
            Times("not ", 450) + "1 < 2",
            Times("- ", 900) + "1"
        };
    }

    [Theory]
    [MemberData(nameof(DeepFormulas))]
    public void Deep_nesting_is_F101_and_never_overflows(string text)
    {
        var error = ParseError(text);
        Assert.Equal("F101", error.Code);
        Assert.Contains("nested too deeply", error.Message);
    }

    [Fact]
    public void Nesting_within_the_cap_parses()
    {
        Assert.True(FormulaParser.Parse(new string('[', 50) + "1" + new string(']', 50)).Ok);
        Assert.True(FormulaParser.Parse(string.Concat(Enumerable.Repeat("sum_(i=1)^(3) ", 50)) + "i").Ok);
    }

    [Fact]
    public void A_long_chain_of_subscripts_is_a_loop_not_recursion()
    {
        Assert.True(FormulaParser.Parse("{x}" + string.Concat(Enumerable.Repeat("_1", 990))).Ok);
    }
}
