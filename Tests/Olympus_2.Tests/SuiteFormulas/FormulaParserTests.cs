using Olympus_2.Models.Testing.Suites.Formulas;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

public class FormulaParserTests
{
    // ------------------------------------------------------------------ lexer

    [Fact]
    public void Lexer_reads_numbers_variables_words_and_operators()
    {
        var lexed = FormulaLexer.Tokenize("12.5 + {kv80.target} times max(1, 2) <= 3");
        Assert.Empty(lexed.Errors);
        var kinds = lexed.Tokens.Select(t => t.Kind).ToList();
        Assert.Equal(new[]
        {
            TokenKind.Number, TokenKind.Plus, TokenKind.Variable, TokenKind.Word, TokenKind.Word, TokenKind.LParen, TokenKind.Number,
            TokenKind.Comma, TokenKind.Number, TokenKind.RParen, TokenKind.LessEq, TokenKind.Number, TokenKind.End
        }, kinds);
        Assert.Equal(12.5, lexed.Tokens[0].Number);
        Assert.Equal("kv80.target", lexed.Tokens[2].Text);
    }

    [Fact]
    public void Lexer_joins_the_dotted_comparison_words_and_keeps_other_dots_out_of_words()
    {
        var words = FormulaLexer.Tokenize("lt.eq gt.eq eq.not lt gt eq").Tokens.Where(t => t.Kind == TokenKind.Word).Select(t => t.Text).ToList();
        Assert.Equal(new[] { "lt.eq", "gt.eq", "eq.not", "lt", "gt", "eq" }, words);
    }

    [Fact]
    public void Lexer_always_ends_with_an_end_token_and_reports_unknown_characters()
    {
        var lexed = FormulaLexer.Tokenize("1 $ 2");
        Assert.Equal(TokenKind.End, lexed.Tokens[^1].Kind);
        var error = Assert.Single(lexed.Errors);
        Assert.Equal("F101", error.Code);
        Assert.Equal(2, error.Start);
    }

    [Fact]
    public void Lexer_treats_null_as_empty_text()
    {
        var lexed = FormulaLexer.Tokenize(null);
        Assert.Empty(lexed.Errors);
        Assert.Single(lexed.Tokens);
    }

    // ------------------------------------------------------------------ grammar

    [Fact]
    public void Multiplication_binds_tighter_than_addition_and_both_are_left_associative()
    {
        Assert.Equal("(1 + (2 * 3))", Parsed("1 + 2 times 3"));
        Assert.Equal("((1 - 2) - 3)", Parsed("1 - 2 - 3"));
        Assert.Equal("((8 / 2) / 2)", Parsed("8 / 2 / 2"));
        Assert.Equal("((2 * 3) * 4)", Parsed("2 * 3 dot 4"));
    }

    [Fact]
    public void Power_is_right_associative_and_unary_minus_binds_looser_than_power()
    {
        Assert.Equal("(2 ^ (3 ^ 2))", Parsed("2^3^2"));
        Assert.Equal("(- (2 ^ 2))", Parsed("-2^2"));
        Assert.Equal("(2 ^ (- 3))", Parsed("2^-3"));
        Assert.Equal("(+ 4)", Parsed("+4"));
    }

    [Fact]
    public void Juxtaposition_multiplies_and_groups_like_a_fraction_would()
    {
        Assert.Equal("(2 * {x})", Parsed("2 {x}"));
        Assert.Equal("({a} * ({b} + 1))", Parsed("{a} ({b} + 1)"));
        Assert.Equal("(({a} * {b}) / {c})", Parsed("{a} {b} / {c}"));
        Assert.Equal("(2 * sqrt[{x}])", Parsed("2 sqrt({x})"));
    }

    [Fact]
    public void Comparison_words_and_symbols_are_the_same_operators()
    {
        Assert.Equal("({a} <= 5)", Parsed("{a} lt.eq 5"));
        Assert.Equal("({a} <= 5)", Parsed("{a} ≤ 5"));
        Assert.Equal("({a} >= 5)", Parsed("{a} gt.eq 5"));
        Assert.Equal("({a} != 5)", Parsed("{a} eq.not 5"));
        Assert.Equal("({a} != 5)", Parsed("{a} ≠ 5"));
        Assert.Equal("({a} != 5)", Parsed("{a} != 5"));
        Assert.Equal("({a} = 5)", Parsed("{a} eq 5"));
        Assert.Equal("({a} < 5)", Parsed("{a} lt 5"));
        Assert.Equal("({a} > 5)", Parsed("{a} > 5"));
    }

    [Fact]
    public void Logic_binds_not_then_comparison_then_and_then_or()
    {
        Assert.Equal("((not ({a} < 1)) or (({b} > 2) and ({c} = 3)))", Parsed("not {a} < 1 or {b} > 2 and {c} = 3"));
        Assert.Equal("(not (not ({a} < 1)))", Parsed("not not {a} < 1"));
    }

    [Fact]
    public void Variables_are_parsed_by_shape()
    {
        var result = (VariableExpr)FormulaParser.Parse("{result}").Root!;
        Assert.Equal(VariableKind.Result, result.Kind);

        var input = (VariableExpr)FormulaParser.Parse("{kv80}").Root!;
        Assert.Equal((VariableKind.Input, "kv80", (string?)null), (input.Kind, input.Name, input.Property));

        var target = (VariableExpr)FormulaParser.Parse("{kv80.target}").Root!;
        Assert.Equal((VariableKind.Input, "kv80", (string?)"target"), (target.Kind, target.Name, target.Property));

        var constant = (VariableExpr)FormulaParser.Parse("{const.k}").Root!;
        Assert.Equal((VariableKind.Const, "k"), (constant.Kind, constant.Name));

        var cross = (VariableExpr)FormulaParser.Parse("{test.hvl.result}").Root!;
        Assert.Equal((VariableKind.Test, "hvl", (string?)"result"), (cross.Kind, cross.Name, cross.Property));

        Assert.Equal(VariableKind.Unknown, ((VariableExpr)FormulaParser.Parse("{a.b.c}").Root!).Kind);
    }

    [Fact]
    public void Functions_take_any_number_of_arguments_at_parse_time()
    {
        Assert.Equal("max[{a}, 2, (1 + 1)]", Parsed("max({a}, 2, 1 + 1)"));
        Assert.Equal("max[]", Parsed("max()"));
        Assert.Equal("frac[1, 3]", Parsed("frac(1, 3)"));
    }

    [Fact]
    public void Spaces_are_optional_around_operators_and_ignored_between_tokens()
    {
        Assert.Equal(Parsed("1+2*3"), Parsed("  1 +   2  *  3 "));
    }

    [Fact]
    public void Positions_cover_the_whole_node()
    {
        var root = FormulaParser.Parse("max(1, {a})").Root!;
        Assert.Equal(0, root.Start);
        Assert.Equal(11, root.Length);
    }

    // ------------------------------------------------------------------ parse errors

    [Fact]
    public void F101_unexpected_token_names_the_token_and_its_position()
    {
        var error = ParseError("1 + )");
        Assert.Equal("F101", error.Code);
        Assert.Contains("Unexpected \")\" at 5", error.Message);
        Assert.Equal(4, error.Start);
    }

    [Fact]
    public void F101_unclosed_bracket_empty_formula_and_trailing_text()
    {
        Assert.Contains("Unclosed \"(\"", ParseError("(1 + 2").Message);
        Assert.Contains("Unclosed \"(\"", ParseError("max(1, 2").Message);
        Assert.Contains("Unexpected end", ParseError("").Message);
        Assert.Contains("Unexpected end", ParseError("1 +").Message);
        Assert.Contains("Unexpected \")\" at 3", ParseError("1 )").Message);
    }

    [Fact]
    public void F102_unclosed_brace()
    {
        Assert.Equal("F102", ParseError("{kv80 + 1").Code);
        Assert.Equal("F102", ParseError("{a{b}}").Code);
    }

    [Fact]
    public void F103_unsupported_function_names_it()
    {
        var error = ParseError("sum(1, 2)");
        Assert.Equal("F103", error.Code);
        Assert.Contains("\"sum\" is not supported in this version", error.Message);
        Assert.Equal("F103", ParseError("cases(1)").Code);
    }

    [Fact]
    public void F104_function_name_needs_brackets()
    {
        var error = ParseError("sqrt 2");
        Assert.Equal("F104", error.Code);
        Assert.Contains("sqrt", error.Message);
    }

    [Fact]
    public void Bare_words_are_errors_that_ask_for_braces()
    {
        var error = ParseError("kv80 + 1");
        Assert.Equal("F101", error.Code);
        Assert.Contains("variables need braces: {kv80}", error.Message);
    }

    [Fact]
    public void Two_bare_numbers_are_an_error_but_a_number_next_to_a_variable_is_not()
    {
        Assert.Equal("F101", ParseError("2 3").Code);
        Assert.Equal(6, Num("(2) 3"));
        Assert.Equal("(2 * {x})", Parsed("2 {x}"));
        Assert.Equal("({x} * 3)", Parsed("{x} 3"));
    }

    [Fact]
    public void Chained_comparisons_are_an_error()
    {
        var error = ParseError("1 < 2 < 3");
        Assert.Equal("F101", error.Code);
        Assert.Contains("and", error.Message);
        Assert.Equal("F101", ParseError("{a} = {b} = {c}").Code);
    }

    [Fact]
    public void Scientific_numbers_and_trailing_dots_are_errors()
    {
        Assert.Equal("F101", ParseError("1e-3").Code);
        Assert.Equal("F101", ParseError("2.").Code);
        Assert.Equal("F101", ParseError(".5").Code);
        Assert.Equal("(1 * (10 ^ (- 3)))", Parsed("1 times 10^(-3)"));
    }

    [Fact]
    public void Malformed_variables_are_errors()
    {
        Assert.Equal("F101", ParseError("{}").Code);
        Assert.Equal("F101", ParseError("{ a }").Code);
        Assert.Equal("F101", ParseError("{1a}").Code);
        Assert.Equal("F101", ParseError("{a..b}").Code);
    }

    [Fact]
    public void Very_long_or_deeply_nested_formulas_fail_cleanly()
    {
        Assert.Equal("F101", ParseError(new string('1', FormulaLexer.MaxLength + 1)).Code);
        Assert.Equal("F101", ParseError(new string('(', 150) + "1" + new string(')', 150)).Code);
        Assert.Equal("F101", ParseError(new string('-', 500) + "1").Code);
        Assert.True(FormulaParser.Parse(new string('(', 50) + "1" + new string(')', 50)).Ok);
    }

    [Fact]
    public void Parsing_the_same_text_twice_gives_the_same_tree()
    {
        const string text = "(max({a}, {b}) - min({a}, {b})) / (max({a}, {b}) + min({a}, {b}))";
        Assert.Equal(Parsed(text), Parsed(text));
    }
}
