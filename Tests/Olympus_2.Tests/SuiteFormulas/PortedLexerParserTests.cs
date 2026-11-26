// Ported from Tests/Olympus_2.Tests/Formulas/FormulaLexerTests.cs and FormulaParserTests.cs (the old engine).
// Not ported: FormulaParserTests.Missing_parentheses_offers_a_replacement: F104 carries no replacement text and covers
//   only the name. Ported in part as Missing_parentheses_is_F104_at_the_name (code and start).
// Not ported: FormulaParserTests.Errors_have_position_and_message, case "{test.hvl}": the parser accepts a test id with no
//   property; the ".result" rule is a validator check (F210), not a parse error.
// Not ported: FormulaParserTests.Errors_have_position_and_message, cases "{unit.a.b}" and "{a.b.c}": the parser accepts
//   both as VariableKind.Unknown; the validator reports them (F201).
// Changed: the error messages are not asserted, only the codes (port map: wording is not ported). Case "sum({x})" is F103
//   (not supported in this version); the old "needs limits" wording is F101 only when the underscore is missing.
// Changed: FormulaLexerTests.Reference_span_covers_braces_and_trims_path: the span holds; the suite lexer does not trim,
//   so the token text keeps the spaces inside the braces.
// Changed: FormulaLexerTests.Numbers_words_symbols_strings_and_comments and Comment_runs_to_end_of_line: comments make no token.
// Changed: FormulaLexerTests.Unterminated_string_is_an_error_token_to_end_of_line: the suite lexer stops at the first
//   unclosed quote, so the tokens after it are not produced.
// Changed: FormulaLexerTests.Two_character_comparison_symbols: a lone "!" is an F101 error, not a symbol.
// Changed: FormulaLexerTests.Tokens_cover_every_character: whitespace and comments make no token and there is no Normalize,
//   so the sum-of-lengths check is replaced by an ordered, in-bounds check.
// Changed: FormulaLexerTests.Normalize_maps_unicode_operators: Normalize is gone; the same inputs are checked as token kinds.
// Changed: FormulaLexerTests.Tokenize_never_throws_on_random_input: the length-sum check is replaced by an in-bounds check.
// Changed: FormulaParserTests.Comparison_words: the spelling is kept only on multiplication; the operator is checked.
// Changed: FormulaParserTests.Reference_path_parts: the reference kinds are VariableKind values chosen by the parser.
// Changed: FormulaParserTests.Sum_body_is_one_multiplicative_term: a bare n in a big operator is ReadingCountExpr.
// Changed: FormulaParserTests.Nesting_beyond_64_is_an_error: the suite depth cap is 100 (FormulaParser.MaxDepth), so the
//   error cases nest 110 deep; the 60-deep case is unchanged. "(" x 1500 is used because the suite caps text at 2000
//   characters (FormulaLexer.MaxLength), so 5000 characters would be the "too long" error.
// Changed: FormulaParserTests.Long_flat_formula_parses: 100 repetitions (about 1.8 kB) to fit the 2000-character cap; a
//   600-repetition text is asserted as F101.

using System.Text;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.SuiteFormulas;

public class PortedLexerParserTests
{
    private static List<Token> NonEnd(string source) =>
        FormulaLexer.Tokenize(source).Tokens.Where(t => t.Kind != TokenKind.End).ToList();

    private static Expr ParseOk(string source)
    {
        var result = FormulaParser.Parse(source);
        Assert.True(result.Ok, $"{source} → {(result.Errors.Count > 0 ? result.Errors[0].Message : "no tree")}");
        return result.Root!;
    }

    private static string RefName(Expr node) => Assert.IsType<VariableExpr>(node).Name;

    // ---------------------------------------------------------------- lexer

    [Fact]
    public void Variable_token_carries_the_path_between_the_braces()
    {
        var variables = NonEnd("{kvp80.average} + {test.hvl.result} + {unit.make} + {const.pi}")
            .Where(t => t.Kind == TokenKind.Variable).ToList();

        Assert.Equal(4, variables.Count);
        Assert.Equal(
            new[] { "kvp80.average", "test.hvl.result", "unit.make", "const.pi" },
            variables.Select(t => t.Text).ToArray());
    }

    [Fact]
    public void Variable_span_covers_braces()
    {
        var token = Assert.Single(NonEnd("{ a.b }"));
        Assert.Equal(TokenKind.Variable, token.Kind);
        Assert.Equal(" a.b ", token.Text);
        Assert.Equal(0, token.Start);
        Assert.Equal(7, token.Length);
    }

    [Fact]
    public void Numbers_words_symbols_and_a_string_make_seven_tokens_and_a_trailing_comment_adds_none()
    {
        var lexed = FormulaLexer.Tokenize("1.5e-3 times sqrt(2) \"if\" // note");
        Assert.Empty(lexed.Errors);
        var t = NonEnd("1.5e-3 times sqrt(2) \"if\" // note");

        Assert.Equal(7, t.Count);
        Assert.Equal((TokenKind.Number, "1.5e-3"), (t[0].Kind, t[0].Text));
        Assert.Equal((TokenKind.Word, "times"), (t[1].Kind, t[1].Text));
        Assert.Equal((TokenKind.Word, "sqrt"), (t[2].Kind, t[2].Text));
        Assert.Equal((TokenKind.LParen, "("), (t[3].Kind, t[3].Text));
        Assert.Equal((TokenKind.Number, "2"), (t[4].Kind, t[4].Text));
        Assert.Equal((TokenKind.RParen, ")"), (t[5].Kind, t[5].Text));
        Assert.Equal((TokenKind.String, "if"), (t[6].Kind, t[6].Text));
        // The comment adds no token: the same text without it lexes to the same seven.
        Assert.DoesNotContain(t, x => x.Text.Contains("note"));
        Assert.Equal(7, NonEnd("1.5e-3 times sqrt(2) \"if\"").Count);
    }

    [Fact]
    public void Dotted_words_stay_one_token()
    {
        var token = Assert.Single(NonEnd("lt.eq"));
        Assert.Equal(TokenKind.Word, token.Kind);
        Assert.Equal("lt.eq", token.Text);
    }

    [Fact]
    public void Trailing_dot_is_not_part_of_a_word()
    {
        var lexed = FormulaLexer.Tokenize("ab.");
        Assert.Equal(2, lexed.Tokens.Count);
        Assert.Equal("ab", lexed.Tokens[0].Text);
        var error = Assert.Single(lexed.Errors);
        Assert.Equal("F101", error.Code);
        Assert.Equal(2, error.Start);
    }

    [Fact]
    public void Two_character_comparison_symbols()
    {
        const string source = "a <= b >= c != d < e > f = g ! h";
        var lexed = FormulaLexer.Tokenize(source);

        var symbols = NonEnd(source).Where(x => x.Kind != TokenKind.Word).Select(x => x.Text).ToArray();
        Assert.Equal(new[] { "<=", ">=", "!=", "<", ">", "=" }, symbols);

        // A lone "!" is not a symbol: it is one F101 error at its position.
        var error = Assert.Single(lexed.Errors);
        Assert.Equal("F101", error.Code);
        Assert.Equal(source.IndexOf("! h", StringComparison.Ordinal), error.Start);
    }

    [Fact]
    public void Unexpected_character_is_a_one_character_error()
    {
        var lexed = FormulaLexer.Tokenize("#");
        Assert.Equal(TokenKind.End, Assert.Single(lexed.Tokens).Kind);
        var error = Assert.Single(lexed.Errors);
        Assert.Equal("F101", error.Code);
        Assert.Equal(0, error.Start);
        Assert.Equal(1, error.Length);
    }

    [Fact]
    public void Unterminated_string_is_an_error_to_end_of_line()
    {
        var lexed = FormulaLexer.Tokenize("\"abc\n1");

        // The lexer stops at the first unclosed quote, so only the end token follows.
        Assert.Equal(TokenKind.End, Assert.Single(lexed.Tokens).Kind);
        var error = Assert.Single(lexed.Errors);
        Assert.Equal("F101", error.Code);
        Assert.Equal(0, error.Start);
        Assert.Equal(4, error.Length);
    }

    [Fact]
    public void Comment_runs_to_end_of_line()
    {
        var lexed = FormulaLexer.Tokenize("1 // c\n2");
        Assert.Empty(lexed.Errors);
        var numbers = NonEnd("1 // c\n2").Where(x => x.Kind == TokenKind.Number).Select(x => x.Text).ToArray();
        Assert.Equal(new[] { "1", "2" }, numbers);
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("a  \t b")]
    [InlineData("{x.1} + 2 * (3 - lt.eq) // hi")]
    [InlineData("\"str\" <= 4.5E+2\n  b")]
    [InlineData("{oops \"open # $")]
    [InlineData("a × b ≤ “c” − d")]
    public void Tokens_are_in_order_and_inside_the_text(string source)
    {
        var tokens = FormulaLexer.Tokenize(source).Tokens;

        var position = 0;
        foreach (var t in tokens)
        {
            Assert.True(t.Start >= position, source);
            Assert.True(t.Start + t.Length <= source.Length, source);
            position = t.Start + t.Length;
        }
    }

    [Fact]
    public void Unterminated_brace_is_an_error()
    {
        var lexed = FormulaLexer.Tokenize("{kvp80");
        Assert.Equal(TokenKind.End, Assert.Single(lexed.Tokens).Kind);
        var error = Assert.Single(lexed.Errors);
        Assert.Equal("F102", error.Code);
        Assert.Equal(0, error.Start);
        Assert.Equal(1, error.Length);
    }

    [Theory]
    [InlineData("a × b", "Word Word Word")]
    [InlineData("a ≤ b", "Word LessEq Word")]
    [InlineData("a − b", "Word Minus Word")]
    [InlineData("“if”", "String")]
    [InlineData("a b", "Word Word")]
    [InlineData("2×3", "Number Word Number")]
    [InlineData("a ≥ b ≠ c – d", "Word GreaterEq Word NotEqual Word Minus Word")]
    public void Unicode_operators_lex_to_their_ascii_token_kinds(string input, string expected)
    {
        var kinds = NonEnd(input).Select(t => t.Kind.ToString());
        Assert.Equal(expected, string.Join(" ", kinds));
    }

    [Fact]
    public void Text_literals_normalise_pasted_spaces_and_apostrophes()
    {
        var source = "\"GE Healthcare St. Mary’s\"";
        var token = Assert.Single(NonEnd(source));
        Assert.Equal("GE Healthcare St. Mary's", token.Text);
        Assert.Equal(0, token.Start);
        Assert.Equal(source.Length, token.Length);
    }

    [Fact]
    public void Times_sign_lexes_as_the_word_times()
    {
        var token = NonEnd("a × b")[1];
        Assert.Equal("times", token.Text);
    }

    [Fact]
    public void Tokenize_never_throws_on_random_input()
    {
        const string alphabet = "{}().^_+-*/<>=!\"ab1 \n";
        var rng = new Random(12345);
        for (var n = 0; n < 500; n++)
        {
            var chars = new char[rng.Next(0, 40)];
            for (var k = 0; k < chars.Length; k++) chars[k] = alphabet[rng.Next(alphabet.Length)];
            var source = new string(chars);

            var lexed = FormulaLexer.Tokenize(source);

            Assert.NotEmpty(lexed.Tokens);
            foreach (var t in lexed.Tokens) Assert.InRange(t.Start + t.Length, 0, source.Length);
            foreach (var e in lexed.Errors) Assert.InRange(e.Start + e.Length, 0, source.Length);
        }
    }

    // ---------------------------------------------------------------- trees

    [Fact]
    public void Precedence_and_fraction()
    {
        const string source = "{a} + {b} / {c} times 2";
        var plus = Assert.IsType<BinaryExpr>(ParseOk(source));

        Assert.Equal("+", plus.Op);
        Assert.Equal((0, source.Length), (plus.Start, plus.Length));
        Assert.Equal("a", RefName(plus.Left));
        var times = Assert.IsType<BinaryExpr>(plus.Right);
        Assert.Equal(("*", MultiplySpelling.Times), (times.Op, times.Spelling));
        var divide = Assert.IsType<BinaryExpr>(times.Left);
        Assert.Equal("/", divide.Op);
        Assert.Equal("b", RefName(divide.Left));
        Assert.Equal("c", RefName(divide.Right));
        Assert.Equal(2.0, Assert.IsType<NumberExpr>(times.Right).Value);
    }

    [Fact]
    public void Juxtaposition_multiplies()
    {
        var node = Assert.IsType<BinaryExpr>(ParseOk("2 {x}"));

        Assert.Equal(("*", MultiplySpelling.Juxtaposition), (node.Op, node.Spelling));
        Assert.Equal(2.0, Assert.IsType<NumberExpr>(node.Left).Value);
        Assert.Equal("x", RefName(node.Right));
    }

    [Fact]
    public void Unary_minus_binds_looser_than_power()
    {
        var node = Assert.IsType<UnaryExpr>(ParseOk("-2^2"));

        Assert.Equal("-", node.Op);
        Assert.Equal("^", Assert.IsType<BinaryExpr>(node.Operand).Op);
    }

    [Fact]
    public void Power_is_right_associative()
    {
        var outer = Assert.IsType<BinaryExpr>(ParseOk("2^3^2"));

        Assert.Equal("^", outer.Op);
        Assert.Equal(2.0, Assert.IsType<NumberExpr>(outer.Left).Value);
        var inner = Assert.IsType<BinaryExpr>(outer.Right);
        Assert.Equal("^", inner.Op);
        Assert.Equal(3.0, Assert.IsType<NumberExpr>(inner.Left).Value);
        Assert.Equal(2.0, Assert.IsType<NumberExpr>(inner.Right).Value);
    }

    [Fact]
    public void Subscript_on_call()
    {
        var script = Assert.IsType<SubscriptExpr>(ParseOk("linfit({xs}, {ys})_2"));

        var call = Assert.IsType<CallExpr>(script.Base);
        Assert.Equal("linfit", call.Name);
        Assert.Equal(2, call.Args.Count);
        Assert.Equal(2.0, Assert.IsType<NumberExpr>(script.Subscript).Value);
    }

    [Fact]
    public void Sum_with_limits_and_body()
    {
        var sum = Assert.IsType<BigOperatorExpr>(ParseOk("sum_(i=1)^({x.count}) ({x.i} - {x.average})^2"));

        Assert.Equal((BigOperatorKind.Sum, "i"), (sum.Kind, sum.IndexName));
        Assert.Equal(1.0, Assert.IsType<NumberExpr>(sum.Lower).Value);
        var to = Assert.IsType<VariableExpr>(sum.Upper);
        Assert.Equal(("x", "count"), (to.Name, to.Property));
        var power = Assert.IsType<BinaryExpr>(sum.Body);
        Assert.Equal("^", power.Op);
        Assert.Equal("-", Assert.IsType<BinaryExpr>(Assert.IsType<GroupExpr>(power.Left).Inner).Op);
        Assert.Equal(2.0, Assert.IsType<NumberExpr>(power.Right).Value);
    }

    [Fact]
    public void Sum_body_is_one_multiplicative_term()
    {
        var plus = Assert.IsType<BinaryExpr>(ParseOk("sum_(i=1)^n {x.i} / 2 + 1"));

        Assert.Equal("+", plus.Op);
        var sum = Assert.IsType<BigOperatorExpr>(plus.Left);
        Assert.IsType<ReadingCountExpr>(sum.Upper);
        Assert.Equal("/", Assert.IsType<BinaryExpr>(sum.Body).Op);
    }

    [Fact]
    public void Cases_with_otherwise()
    {
        var cases = Assert.IsType<CasesExpr>(ParseOk("cases(3 \"if\" {unit.kvpMax} > 125, 2.5 \"otherwise\")"));

        Assert.Equal(2, cases.Branches.Count);
        Assert.Equal(3.0, Assert.IsType<NumberExpr>(cases.Branches[0].Value).Value);
        var condition = Assert.IsType<BinaryExpr>(cases.Branches[0].Condition);
        Assert.Equal(">", condition.Op);
        var unit = Assert.IsType<VariableExpr>(condition.Left);
        Assert.Equal((VariableKind.Unit, "kvpMax"), (unit.Kind, unit.Name));
        Assert.Equal(2.5, Assert.IsType<NumberExpr>(cases.Branches[1].Value).Value);
        Assert.Null(cases.Branches[1].Condition);
        Assert.True(cases.Branches[1].IsOtherwise);
    }

    [Theory]
    [InlineData("{a} lt.eq {b}", "<=")]
    [InlineData("{a} lt {b}", "<")]
    [InlineData("{a} gt {b}", ">")]
    [InlineData("{a} gt.eq {b}", ">=")]
    [InlineData("{a} eq {b}", "=")]
    [InlineData("{a} eq.not {b}", "!=")]
    [InlineData("{a} <= {b}", "<=")]
    [InlineData("{a} != {b}", "!=")]
    [InlineData("{a} ≤ {b}", "<=")]
    public void Comparison_words(string source, string op)
    {
        var node = Assert.IsType<BinaryExpr>(ParseOk(source));

        Assert.Equal(op, node.Op);
    }

    [Fact]
    public void Logic_precedence()
    {
        var or = Assert.IsType<BinaryExpr>(ParseOk("not {a} > 1 and {b} or {c}"));

        Assert.Equal("or", or.Op);
        var and = Assert.IsType<BinaryExpr>(or.Left);
        Assert.Equal("and", and.Op);
        var not = Assert.IsType<UnaryExpr>(and.Left);
        Assert.Equal("not", not.Op);
        Assert.Equal(">", Assert.IsType<BinaryExpr>(not.Operand).Op);
    }

    [Fact]
    public void Reference_path_parts()
    {
        var input = Assert.IsType<VariableExpr>(ParseOk("{kvp80.1}"));
        Assert.Equal((VariableKind.Input, "kvp80", "1"), (input.Kind, input.Name, input.Property));

        var test = Assert.IsType<VariableExpr>(ParseOk("{test.hvl.result}"));
        Assert.Equal((VariableKind.Test, "hvl", "result"), (test.Kind, test.Name, test.Property));

        var bare = Assert.IsType<VariableExpr>(ParseOk("{kvp80}"));
        Assert.Equal((VariableKind.Input, "kvp80", (string?)null), (bare.Kind, bare.Name, bare.Property));

        var constant = Assert.IsType<VariableExpr>(ParseOk("{const.pi}"));
        Assert.Equal((VariableKind.Const, "pi", (string?)null), (constant.Kind, constant.Name, constant.Property));
        Assert.Equal((0, 10), (constant.Start, constant.Length));
    }

    [Fact]
    public void Group_node_spans_its_brackets()
    {
        var divide = Assert.IsType<BinaryExpr>(ParseOk("({a} + 1) / 2"));
        var group = Assert.IsType<GroupExpr>(divide.Left);

        Assert.Equal((0, 9), (group.Start, group.Length));
        Assert.Equal("+", Assert.IsType<BinaryExpr>(group.Inner).Op);
    }

    // ---------------------------------------------------------------- errors

    [Theory]
    [InlineData("sqrt 2", "F104")]
    [InlineData("{a} +", "F101")]
    [InlineData("(1", "F101")]
    [InlineData("[1", "F101")]
    [InlineData("#let x = 1", "F101")]
    [InlineData("{a} < {b} < {c}", "F101")]
    [InlineData("{}", "F101")]
    [InlineData("{a..b}", "F101")]
    [InlineData("{a", "F102")]
    [InlineData("\"abc", "F101")]
    [InlineData("cases(1, 2)", "F103")]
    [InlineData("cases(1 \"when\" 2)", "F103")]
    [InlineData("sum({x})", "F103")]
    [InlineData("{a} )", "F101")]
    [InlineData("{a} times", "F101")]
    [InlineData("", "F101")]
    public void Errors_have_a_position_and_a_code(string src, string code)
    {
        var result = FormulaParser.Parse(src);

        Assert.False(result.Ok);
        Assert.Null(result.Root);
        var error = Assert.Single(result.Errors);
        Assert.Equal(code, error.Code);
        Assert.InRange(error.Start, 0, src.Length);
        Assert.InRange(error.Length, 0, src.Length - error.Start);
    }

    [Fact]
    public void Missing_parentheses_is_F104_at_the_name()
    {
        var error = Assert.Single(FormulaParser.Parse("sqrt 2").Errors);

        Assert.Equal("F104", error.Code);
        Assert.Equal(0, error.Start);
    }

    [Fact]
    public void Nesting_beyond_100_is_an_error()
    {
        foreach (var source in new[]
                 {
                     new string('(', 110) + "1" + new string(')', 110),
                     new string('-', 110) + "1",
                     string.Concat(Enumerable.Repeat("not ", 110)) + "{a}",
                     string.Concat(Enumerable.Repeat("2^", 110)) + "2",
                     string.Concat(Enumerable.Repeat("sqrt(", 110)) + "1" + new string(')', 110),
                     string.Concat(Enumerable.Repeat("sum_(i=1)^n ", 110)) + "{x.i}",
                     new string('(', 1500),
                 })
        {
            var error = Assert.Single(FormulaParser.Parse(source).Errors);
            Assert.Contains("nested too deeply", error.Message);
            Assert.InRange(error.Start, 0, source.Length);
        }

        ParseOk(new string('(', 60) + "1" + new string(')', 60));
    }

    [Fact]
    public void Long_flat_formula_parses()
    {
        ParseOk(string.Concat(Enumerable.Repeat("{a} + 2 {b} times ", 100)) + "1"); // about 1.8 kB

        // Over the 2000-character limit of the suite lexer.
        var tooLong = string.Concat(Enumerable.Repeat("{a} + 2 {b} times ", 600)) + "1";
        Assert.Equal("F101", Assert.Single(FormulaParser.Parse(tooLong).Errors).Code);
    }

    [Fact]
    public void Parse_never_throws_on_random_token_soup()
    {
        string[] fragments =
        [
            "{a}", "{x.i}", "{x.count}", "{test.t.result}", "{unit.kvpMax}", "{", "}", "(", ")", "[", "]",
            "1", "2.5", "1e-3", "1e999", "+", "-", "*", "/", "^", "_", ",", "=", "<", "<=", "!=", "!", ">",
            "times", "dot", "and", "or", "not", "lt.eq", "eq", "sqrt", "linfit", "sum", "product", "cases",
            "\"if\"", "\"otherwise\"", "\"", "pi", "n", "i", "#", "// c\n", " ", "×", "≤", "−", " ", "“", "x",
        ];
        var random = new Random(12345);
        for (var n = 0; n < 1000; n++)
        {
            var sb = new StringBuilder();
            var count = random.Next(1, 30);
            for (var k = 0; k < count; k++)
            {
                sb.Append(fragments[random.Next(fragments.Length)]);
                if (random.Next(3) == 0) sb.Append(' ');
            }
            AssertWellFormed(sb.ToString());
        }

        var examples = FormulaGuide.Examples;
        var mutate = new Random(2026);
        for (var n = 0; n < 200; n++)
        {
            var s = examples[mutate.Next(examples.Count)];
            var edits = mutate.Next(1, 4);
            for (var e = 0; e < edits && s.Length > 0; e++)
            {
                var at = mutate.Next(s.Length);
                switch (mutate.Next(3))
                {
                    case 0: // delete a short run
                        s = s.Remove(at, Math.Min(mutate.Next(1, 4), s.Length - at));
                        break;
                    case 1: // insert a fragment
                        s = s.Insert(at, fragments[mutate.Next(fragments.Length)]);
                        break;
                    default: // duplicate a run
                        s = s.Insert(at, s.Substring(at, Math.Min(mutate.Next(1, 8), s.Length - at)));
                        break;
                }
            }
            AssertWellFormed(s);
        }
    }

    private static void AssertWellFormed(string source)
    {
        ParseResult result;
        try
        {
            result = FormulaParser.Parse(source);
        }
        catch (Exception ex)
        {
            Assert.Fail($"Parse threw {ex.GetType().Name} on: {source}");
            return;
        }

        if (result.Ok) return;
        Assert.Null(result.Root);
        // The lexer keeps going past unexpected characters, so a failed parse may report several errors.
        Assert.NotEmpty(result.Errors);
        foreach (var error in result.Errors)
        {
            Assert.False(string.IsNullOrWhiteSpace(error.Message), source);
            Assert.InRange(error.Start, 0, source.Length);
            Assert.InRange(error.Length, 0, source.Length - error.Start);
        }
    }
}
