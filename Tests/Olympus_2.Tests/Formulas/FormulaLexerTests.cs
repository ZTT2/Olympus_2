using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

public class FormulaLexerTests
{
    private static List<FormulaToken> NonBlank(string source) =>
        FormulaLexer.Tokenize(source).Where(t => t.Kind != TokenKind.Whitespace).ToList();

    [Fact]
    public void Reference_token_carries_kind_and_path()
    {
        var refs = NonBlank("{kvp80.average} + {test.hvl.result} + {unit.make} + {const.pi}")
            .Where(t => t.Kind == TokenKind.Reference).ToList();

        Assert.Equal(4, refs.Count);
        Assert.Equal(
            new[] { ReferenceKind.Input, ReferenceKind.Test, ReferenceKind.Unit, ReferenceKind.Const },
            refs.Select(t => t.Reference!.Value).ToArray());
        Assert.Equal(
            new[] { "kvp80.average", "test.hvl.result", "unit.make", "const.pi" },
            refs.Select(t => t.Text).ToArray());
    }

    [Fact]
    public void Reference_span_covers_braces_and_trims_path()
    {
        var token = Assert.Single(FormulaLexer.Tokenize("{ a.b }"));
        Assert.Equal("a.b", token.Text);
        Assert.Equal(0, token.Start);
        Assert.Equal(7, token.Length);
    }

    [Fact]
    public void Numbers_words_symbols_strings_and_comments()
    {
        var t = NonBlank("1.5e-3 times sqrt(2) \"if\" // note");

        Assert.Equal(8, t.Count);
        Assert.Equal((TokenKind.Number, "1.5e-3"), (t[0].Kind, t[0].Text));
        Assert.Equal((TokenKind.Word, "times"), (t[1].Kind, t[1].Text));
        Assert.Equal((TokenKind.Word, "sqrt"), (t[2].Kind, t[2].Text));
        Assert.Equal((TokenKind.Symbol, "("), (t[3].Kind, t[3].Text));
        Assert.Equal((TokenKind.Number, "2"), (t[4].Kind, t[4].Text));
        Assert.Equal((TokenKind.Symbol, ")"), (t[5].Kind, t[5].Text));
        Assert.Equal((TokenKind.String, "if"), (t[6].Kind, t[6].Text));
        Assert.Equal(TokenKind.Comment, t[7].Kind);
    }

    [Fact]
    public void Dotted_words_stay_one_token()
    {
        var token = Assert.Single(FormulaLexer.Tokenize("lt.eq"));
        Assert.Equal(TokenKind.Word, token.Kind);
        Assert.Equal("lt.eq", token.Text);
    }

    [Fact]
    public void Trailing_dot_is_not_part_of_a_word()
    {
        var t = FormulaLexer.Tokenize("ab.");
        Assert.Equal(2, t.Count);
        Assert.Equal("ab", t[0].Text);
        Assert.Equal(TokenKind.Error, t[1].Kind);
    }

    [Fact]
    public void Two_character_comparison_symbols()
    {
        var t = NonBlank("a <= b >= c != d < e > f = g ! h");
        var symbols = t.Where(x => x.Kind == TokenKind.Symbol).Select(x => x.Text).ToArray();
        Assert.Equal(new[] { "<=", ">=", "!=", "<", ">", "=", "!" }, symbols);
    }

    [Fact]
    public void Unexpected_character_is_a_one_character_error()
    {
        var token = Assert.Single(FormulaLexer.Tokenize("#"));
        Assert.Equal(TokenKind.Error, token.Kind);
        Assert.Equal(1, token.Length);
        Assert.Equal("Unexpected character '#'", token.Message);
    }

    [Fact]
    public void Unterminated_string_is_an_error_token_to_end_of_line()
    {
        var t = FormulaLexer.Tokenize("\"abc\n1");
        Assert.Equal(TokenKind.Error, t[0].Kind);
        Assert.Equal("Missing closing quote", t[0].Message);
        Assert.Equal(4, t[0].Length);
        Assert.Equal(TokenKind.Whitespace, t[1].Kind);
        Assert.Equal(TokenKind.Number, t[2].Kind);
    }

    [Fact]
    public void Comment_runs_to_end_of_line()
    {
        var t = FormulaLexer.Tokenize("1 // c\n2");
        var comment = t.Single(x => x.Kind == TokenKind.Comment);
        Assert.Equal("// c", comment.Text);
        Assert.Equal(2, t.Count(x => x.Kind == TokenKind.Number));
    }

    [Theory]
    [InlineData("a b")]
    [InlineData("a  \t b")]
    [InlineData("{x.1} + 2 * (3 - lt.eq) // hi")]
    [InlineData("\"str\" <= 4.5E+2\n  b")]
    [InlineData("{oops \"open # $")]
    [InlineData("a × b ≤ “c” − d")]
    public void Tokens_cover_every_character(string source)
    {
        var normalized = FormulaLexer.Normalize(source);
        var tokens = FormulaLexer.Tokenize(source);

        Assert.Equal(normalized.Length, tokens.Sum(t => t.Length));
        var pos = 0;
        foreach (var t in tokens)
        {
            Assert.Equal(pos, t.Start);
            pos += t.Length;
        }
    }

    [Fact]
    public void Unterminated_brace_is_an_error_token()
    {
        var token = Assert.Single(FormulaLexer.Tokenize("{kvp80"));
        Assert.Equal(TokenKind.Error, token.Kind);
        Assert.Equal("Missing closing brace", token.Message);
    }

    [Theory]
    [InlineData("a × b", "a times b")]
    [InlineData("a ≤ b", "a <= b")]
    [InlineData("a − b", "a - b")]
    [InlineData("“if”", "\"if\"")]
    [InlineData("a b", "a b")]
    [InlineData("2×3", "2 times 3")]
    [InlineData("a ≥ b ≠ c – d", "a >= b != c - d")]
    public void Normalize_maps_unicode_operators(string input, string expected)
    {
        Assert.Equal(expected, FormulaLexer.Normalize(input));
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

            var tokens = FormulaLexer.Tokenize(source);

            Assert.Equal(source.Length, tokens.Sum(t => t.Length));
        }
    }
}
