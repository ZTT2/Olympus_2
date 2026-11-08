using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Formulas;

namespace Olympus_2.Tests.Formulas;

public class FormulaParserTests
{
    private static FormulaNode ParseOk(string source)
    {
        var result = FormulaParser.Parse(source);
        Assert.True(result.Ok, $"{source} → {(result.Errors.Count > 0 ? result.Errors[0].Message : "no node")}");
        return result.Node!;
    }

    private static string RefId(FormulaNode node) => Assert.IsType<ReferenceNode>(node).Path.Id;

    // ---------------------------------------------------------------- trees

    [Fact]
    public void Precedence_and_fraction()
    {
        const string source = "{a} + {b} / {c} times 2";
        var plus = Assert.IsType<BinaryNode>(ParseOk(source));

        Assert.Equal("+", plus.Op);
        Assert.Equal((0, source.Length), (plus.Start, plus.Length));
        Assert.Equal("a", RefId(plus.Left));
        var times = Assert.IsType<BinaryNode>(plus.Right);
        Assert.Equal(("*", "times"), (times.Op, times.Spelling));
        var divide = Assert.IsType<BinaryNode>(times.Left);
        Assert.Equal("/", divide.Op);
        Assert.Equal("b", RefId(divide.Left));
        Assert.Equal("c", RefId(divide.Right));
        Assert.Equal(2.0, Assert.IsType<NumberNode>(times.Right).Value);
    }

    [Fact]
    public void Juxtaposition_multiplies()
    {
        var node = Assert.IsType<BinaryNode>(ParseOk("2 {x}"));

        Assert.Equal(("*", ""), (node.Op, node.Spelling));
        Assert.Equal(2.0, Assert.IsType<NumberNode>(node.Left).Value);
        Assert.Equal("x", RefId(node.Right));
    }

    [Fact]
    public void Unary_minus_binds_looser_than_power()
    {
        var node = Assert.IsType<UnaryNode>(ParseOk("-2^2"));

        Assert.Equal("-", node.Op);
        Assert.Equal("^", Assert.IsType<BinaryNode>(node.Operand).Op);
    }

    [Fact]
    public void Power_is_right_associative()
    {
        var outer = Assert.IsType<BinaryNode>(ParseOk("2^3^2"));

        Assert.Equal("^", outer.Op);
        Assert.Equal(2.0, Assert.IsType<NumberNode>(outer.Left).Value);
        var inner = Assert.IsType<BinaryNode>(outer.Right);
        Assert.Equal("^", inner.Op);
        Assert.Equal(3.0, Assert.IsType<NumberNode>(inner.Left).Value);
        Assert.Equal(2.0, Assert.IsType<NumberNode>(inner.Right).Value);
    }

    [Fact]
    public void Subscript_on_call()
    {
        var script = Assert.IsType<ScriptNode>(ParseOk("linfit({xs}, {ys})_2"));

        var call = Assert.IsType<CallNode>(script.Base);
        Assert.Equal("linfit", call.Name);
        Assert.Equal(2, call.Args.Count);
        Assert.Equal(2.0, Assert.IsType<NumberNode>(script.Sub).Value);
        Assert.Null(script.Sup);
    }

    [Fact]
    public void Sum_with_limits_and_body()
    {
        var sum = Assert.IsType<BigOperatorNode>(ParseOk("sum_(i=1)^({x.count}) ({x.i} - {x.average})^2"));

        Assert.Equal(("sum", "i"), (sum.Name, sum.IndexVariable));
        Assert.Equal(1.0, Assert.IsType<NumberNode>(sum.From).Value);
        var to = Assert.IsType<ReferenceNode>(sum.To);
        Assert.Equal(("x", "count"), (to.Path.Id, to.Path.Property));
        var power = Assert.IsType<BinaryNode>(sum.Body);
        Assert.Equal("^", power.Op);
        Assert.Equal("-", Assert.IsType<BinaryNode>(power.Left).Op);
        Assert.Equal(2.0, Assert.IsType<NumberNode>(power.Right).Value);
    }

    [Fact]
    public void Sum_body_is_one_multiplicative_term()
    {
        var plus = Assert.IsType<BinaryNode>(ParseOk("sum_(i=1)^n {x.i} / 2 + 1"));

        Assert.Equal("+", plus.Op);
        var sum = Assert.IsType<BigOperatorNode>(plus.Left);
        Assert.Equal("n", Assert.IsType<SymbolNode>(sum.To).Name);
        Assert.Equal("/", Assert.IsType<BinaryNode>(sum.Body).Op);
    }

    [Fact]
    public void Cases_with_otherwise()
    {
        var cases = Assert.IsType<CasesNode>(ParseOk("cases(3 \"if\" {unit.kvpMax} > 125, 2.5 \"otherwise\")"));

        Assert.Equal(2, cases.Branches.Count);
        Assert.Equal(3.0, Assert.IsType<NumberNode>(cases.Branches[0].Value).Value);
        var condition = Assert.IsType<BinaryNode>(cases.Branches[0].Condition);
        Assert.Equal(">", condition.Op);
        var unit = Assert.IsType<ReferenceNode>(condition.Left);
        Assert.Equal((ReferenceKind.Unit, "kvpMax"), (unit.Path.Kind, unit.Path.Id));
        Assert.Equal(2.5, Assert.IsType<NumberNode>(cases.Branches[1].Value).Value);
        Assert.Null(cases.Branches[1].Condition);
    }

    [Theory]
    [InlineData("{a} lt.eq {b}", "<=", "lt.eq")]
    [InlineData("{a} lt {b}", "<", "lt")]
    [InlineData("{a} gt {b}", ">", "gt")]
    [InlineData("{a} gt.eq {b}", ">=", "gt.eq")]
    [InlineData("{a} eq {b}", "=", "eq")]
    [InlineData("{a} eq.not {b}", "!=", "eq.not")]
    [InlineData("{a} <= {b}", "<=", "<=")]
    [InlineData("{a} != {b}", "!=", "!=")]
    [InlineData("{a} ≤ {b}", "<=", "<=")]
    public void Comparison_words(string source, string op, string spelling)
    {
        var node = Assert.IsType<BinaryNode>(ParseOk(source));

        Assert.Equal((op, spelling), (node.Op, node.Spelling));
    }

    [Fact]
    public void Logic_precedence()
    {
        var or = Assert.IsType<BinaryNode>(ParseOk("not {a} > 1 and {b} or {c}"));

        Assert.Equal("or", or.Op);
        var and = Assert.IsType<BinaryNode>(or.Left);
        Assert.Equal("and", and.Op);
        var not = Assert.IsType<UnaryNode>(and.Left);
        Assert.Equal("not", not.Op);
        Assert.Equal(">", Assert.IsType<BinaryNode>(not.Operand).Op);
    }

    [Fact]
    public void Reference_path_parts()
    {
        var input = Assert.IsType<ReferenceNode>(ParseOk("{kvp80.1}")).Path;
        Assert.Equal((ReferenceKind.Input, "kvp80", "1"), (input.Kind, input.Id, input.Property));

        var test = Assert.IsType<ReferenceNode>(ParseOk("{test.hvl.result}")).Path;
        Assert.Equal((ReferenceKind.Test, "hvl", "result"), (test.Kind, test.Id, test.Property));

        var bare = Assert.IsType<ReferenceNode>(ParseOk("{kvp80}")).Path;
        Assert.Equal((ReferenceKind.Input, "kvp80", (string?)null), (bare.Kind, bare.Id, bare.Property));

        var constant = Assert.IsType<ReferenceNode>(ParseOk("{const.pi}")).Path;
        Assert.Equal((ReferenceKind.Const, "pi"), (constant.Kind, constant.Id));
        Assert.Equal((0, 10), (constant.Start, constant.Length));
    }

    [Fact]
    public void Group_node_spans_its_brackets()
    {
        var divide = Assert.IsType<BinaryNode>(ParseOk("({a} + 1) / 2"));
        var group = Assert.IsType<BinaryNode>(divide.Left);

        Assert.Equal((0, 9), (group.Start, group.Length));
    }

    // ---------------------------------------------------------------- errors

    [Theory]
    [InlineData("sqrt 2", "needs parentheses")]
    [InlineData("{a} +", "Expected a value")]
    [InlineData("(1", "Missing closing parenthesis")]
    [InlineData("[1", "Missing closing bracket")]
    [InlineData("#let x = 1", "not supported")]
    [InlineData("{a} < {b} < {c}", "Comparisons can't be chained")]
    [InlineData("{}", "needs a name")]
    [InlineData("{test.hvl}", "\".result\"")]
    [InlineData("{unit.a.b}", "one attribute")]
    [InlineData("{a.b.c}", "at most two parts")]
    [InlineData("{a..b}", "empty part")]
    [InlineData("{a", "Missing closing brace")]
    [InlineData("\"abc", "Missing closing quote")]
    [InlineData("cases(1, 2)", "needs \"if\"")]
    [InlineData("cases(1 \"when\" 2)", "\"otherwise\"")]
    [InlineData("sum({x})", "needs limits")]
    [InlineData("{a} )", "Unexpected")]
    [InlineData("{a} times", "Expected a value")]
    [InlineData("", "empty")]
    public void Errors_have_position_and_message(string src, string fragment)
    {
        var result = FormulaParser.Parse(src);

        Assert.False(result.Ok);
        Assert.Null(result.Node);
        var error = Assert.Single(result.Errors);
        Assert.Contains(fragment, error.Message);
        Assert.InRange(error.Start, 0, src.Length);
        Assert.InRange(error.Length, 0, src.Length - error.Start);
    }

    [Fact]
    public void Missing_parentheses_offers_a_replacement()
    {
        var error = Assert.Single(FormulaParser.Parse("sqrt 2").Errors);

        Assert.Equal("\"sqrt\" needs parentheses: sqrt(2)", error.Message);
        Assert.Equal((0, 6), (error.Start, error.Length));
        Assert.Equal("sqrt(2)", error.Replacement);
    }

    [Fact]
    public void Nesting_beyond_64_is_an_error()
    {
        foreach (var source in new[]
                 {
                     new string('(', 70) + "1" + new string(')', 70),
                     new string('-', 70) + "1",
                     string.Concat(Enumerable.Repeat("not ", 70)) + "{a}",
                     string.Concat(Enumerable.Repeat("2^", 70)) + "2",
                     string.Concat(Enumerable.Repeat("sqrt(", 70)) + "1" + new string(')', 70),
                     string.Concat(Enumerable.Repeat("sum_(i=1)^n ", 70)) + "{x.i}",
                     new string('(', 5000),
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
        ParseOk(string.Concat(Enumerable.Repeat("{a} + 2 {b} times ", 600)) + "1"); // about 11 kB
    }

    [Fact]
    public void Parse_never_throws_on_random_token_soup()
    {
        string[] fragments =
        [
            "{a}", "{x.i}", "{x.count}", "{test.t.result}", "{unit.kvpMax}", "{", "}", "(", ")", "[", "]",
            "1", "2.5", "1e-3", "1e999", "+", "-", "*", "/", "^", "_", ",", "=", "<", "<=", "!=", "!", ">",
            "times", "dot", "and", "or", "not", "lt.eq", "eq", "sqrt", "linfit", "sum", "product", "cases",
            "\"if\"", "\"otherwise\"", "\"", "pi", "n", "i", "#", "// c\n", " ", "×", "≤", "−", " ", "“", "x",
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

        var examples = GuideExamples();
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
        var length = FormulaLexer.Normalize(source).Length;
        Assert.Null(result.Node);
        var error = Assert.Single(result.Errors);
        Assert.False(string.IsNullOrWhiteSpace(error.Message), source);
        Assert.InRange(error.Start, 0, length);
        Assert.InRange(error.Length, 0, length - error.Start);
    }

    // ---------------------------------------------------------------- the guide

    [Fact]
    public void Every_guide_example_parses()
    {
        var examples = GuideExamples();

        Assert.True(examples.Count >= 15, $"Only {examples.Count} examples found in docs/formula-language.md");
        foreach (var example in examples) ParseOk(example);
    }

    // Leading labels in the guide's code blocks; "min: … max: …" share one line.
    private static readonly Regex LabelSplit =
        new(@"(?:^|\s+)(?:formula|min|max):\s*", RegexOptions.CultureInvariant);

    // Formula lines from the fenced blocks of docs/formula-language.md (replaced by FormulaGuide in Task 6).
    private static List<string> GuideExamples()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Olympus_2.sln"))) dir = dir.Parent;
        var root = dir ?? throw new DirectoryNotFoundException("Olympus_2.sln not found above the test output folder");

        var examples = new List<string>();
        var inFence = false;
        foreach (var line in File.ReadAllLines(Path.Combine(root.FullName, "docs", "formula-language.md")))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }
            if (!inFence || !(line.Contains('{') || line.Contains('('))) continue;
            foreach (var part in LabelSplit.Split(line))
            {
                var example = part.Trim();
                if (example.Length > 0) examples.Add(example);
            }
        }
        return examples;
    }
}
