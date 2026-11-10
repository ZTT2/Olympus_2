using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing.Suites;
using static Olympus_2.Tests.SuiteFormulas.FormulaTestHelpers;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>
/// Random input with fixed seeds (so CI is deterministic): the lexer, parser, validator and evaluator never throw
/// and never loop, and the dependency graph reports every cycle (spec §4.5, §4.8).
/// </summary>
public class FormulaFuzzTests
{
    private static readonly int[] Seeds = { 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 144, 233, 377, 610, 987, 1597, 2584, 4181, 6765, 10946 };

    private static readonly string[] Fragments =
    {
        "{a}", "{b.target}", "{a.average}", "{const.k}", "{test.t1.result}", "{test.t2.result}", "{result}", "{test.t1}", "{zz}", "{a.b.c}",
        "1", "2", "0", "3.5", "0.001", "100", "+", "-", "*", "/", "^", "(", ")", ",", " ", " ", "<", ">", "<=", ">=", "=", "!=", "≤", "≠",
        "times", "dot", "and", "or", "not", "lt", "gt.eq", "eq.not", "frac(", "sqrt(", "root(", "abs(", "exp(", "ln(", "log(", "min(", "max(",
        "mean(", "sd(", "worst(", "sum(", "cases(", "sqrt", "kv80", "x", "e", "1e-3", "{", "}", "{a", "a}", ".", "$", "\"", "é", "\n",
        "[ ]", "\"text\"", "sum_(i=1)^(n)", "product_(i=1)^(n)", "cases(", "\"if\"", "\"otherwise\"", "_1", "pi", "mu",
        "{unit.make}", "{x.i}", "{x.1}", "{x.cov}", "median(", "linfit(", "// comment"
    };

    private static string RandomFormula(Random rng)
    {
        var parts = rng.Next(1, 14);
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < parts; i++) text.Append(Fragments[rng.Next(Fragments.Length)]);
        return text.ToString();
    }

    private static FormulaScope RichScope(UnitAttributeKind make = UnitAttributeKind.Text)
    {
        var scope = Scope(("a", 4, 5), ("b", 9, 8));
        scope.Inputs["x"] = new InputSlot("x", "X", new double?[] { 3, 5, 8 }, 6, "n");
        scope.Unit["make"] = new UnitAttributeValue("Make", make switch
        {
            UnitAttributeKind.Number => FormulaValue.Of(150.0),
            UnitAttributeKind.Boolean => FormulaValue.Of(true),
            _ => FormulaValue.Of("GE"),
        });
        scope.Constants["k"] = 2;
        scope.Result = 1;
        scope.Tests["t1"] = new TestOutcome("T1", OutcomeState.Value, 7);
        scope.Tests["t2"] = new TestOutcome("T2", OutcomeState.Incomplete, null);
        return scope;
    }

    [Fact(Timeout = 120000)]
    public void Random_text_never_throws_in_the_lexer_the_parser_the_validator_or_the_evaluator()
    {
        var parsedOk = 0;
        var total = 0;

        // The context and scope hold a multi-reading input x and a unit attribute make, run once per kind of attribute,
        // so a validated formula is also checked over lists, text and unit paths.
        foreach (var kind in new[] { UnitAttributeKind.Text, UnitAttributeKind.Number, UnitAttributeKind.Boolean })
        {
            var context = new ValidationContext(FormulaPart.Max, "t", new[] { "a", "b", "x" }, new[] { "k" },
                new Dictionary<string, bool> { ["t"] = false, ["t1"] = false, ["t2"] = false })
            {
                InputReadings = new Dictionary<string, string> { ["a"] = "1", ["b"] = "1", ["x"] = "n" },
                UnitAttributes = new Dictionary<string, UnitAttributeInfo> { ["make"] = new("Make", kind) }
            };
            var scope = RichScope(kind);

            foreach (var seed in Seeds)
            {
                var rng = new Random(seed);
                for (var i = 0; i < 400; i++)
                {
                    var text = RandomFormula(rng);
                    total++;
                    var lexed = FormulaLexer.Tokenize(text);
                    Assert.Equal(TokenKind.End, lexed.Tokens[^1].Kind);

                    var parsed = FormulaParser.Parse(text);
                    Assert.True(parsed.Ok ? parsed.Root is not null && parsed.Errors.Count == 0 : parsed.Root is null && parsed.Errors.Count > 0, text);
                    if (!parsed.Ok) continue;
                    parsedOk++;

                    var check = FormulaValidator.Validate(parsed.Root!, context);
                    Assert.NotNull(check.Errors);

                    var evaluated = FormulaEvaluator.Evaluate(parsed.Root!, scope);
                    Assert.True(evaluated.Ok ^ evaluated.Error is not null, text);
                    if (evaluated.Number is { } number) Assert.True(double.IsFinite(number), text);
                    if (check.Ok) Assert.True(evaluated.Ok || evaluated.Error!.Code != "E300", text);   // a validated formula is never malformed at run time
                }
            }
        }

        Assert.True(parsedOk > 100, $"{parsedOk} of {total} random formulas parsed; the generator should reach the evaluator often enough");
    }

    [Fact(Timeout = 120000)]
    public void Random_characters_never_throw()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            for (var i = 0; i < 200; i++)
            {
                var chars = new char[rng.Next(0, 60)];
                for (var c = 0; c < chars.Length; c++) chars[c] = (char)rng.Next(0, 0x2200);
                var text = new string(chars);
                var parsed = FormulaParser.Parse(text);
                Assert.True(parsed.Ok || parsed.Errors.Count > 0);
                Assert.NotNull(FormulaEvaluator.Evaluate(text, RichScope()));
            }
        }
    }

    [Fact(Timeout = 60000)]
    public void Pathological_nesting_and_length_do_not_overflow_the_stack()
    {
        foreach (var text in new[]
                 {
                     new string('(', 5000), new string('(', 1999) + "1", new string('-', 1999) + "1", new string('(', 1000) + "1" + new string(')', 1000),
                     string.Concat(Enumerable.Repeat("max(", 600)) + "1" + new string(')', 600), string.Concat(Enumerable.Repeat("not ", 400)) + "1 < 2",
                     string.Join("+", Enumerable.Repeat("1", 999)), string.Join("^", Enumerable.Repeat("1", 999)), new string('{', 1500), new string('9', 1999)
                 })
        {
            var parsed = FormulaParser.Parse(text);
            Assert.True(parsed.Ok || parsed.Errors.Count > 0);
            if (parsed.Ok) Assert.NotNull(FormulaEvaluator.Evaluate(parsed.Root!, new FormulaScope()));
        }

        Assert.Equal(999, Num(string.Join("+", Enumerable.Repeat("1", 999))));
    }

    // ------------------------------------------------------------------ reference graphs

    /// <summary>A random suite of numeric tests t0…t(n-1); edges as (from, to) pairs written into random formula or limit slots.</summary>
    private static (List<SuiteTest> Tests, bool[,] Edge) RandomSuite(Random rng)
    {
        var n = rng.Next(1, 13);
        var edge = new bool[n, n];
        var density = rng.NextDouble() * 0.35;
        for (var src = 0; src < n; src++)
        for (var dst = 0; dst < n; dst++)
            edge[src, dst] = rng.NextDouble() < density && (src != dst || rng.NextDouble() < 0.3);

        var tests = new List<SuiteTest>();
        for (var src = 0; src < n; src++)
        {
            var test = T("t" + src, "{x}");
            var limits = new SuiteLimits();
            for (var dst = 0; dst < n; dst++)
            {
                if (!edge[src, dst]) continue;
                var reference = $"{{test.t{dst}.result}}";
                switch (rng.Next(4))
                {
                    case 0: test.Formula += " + " + reference; break;
                    case 1: limits.Min = (limits.Min ?? "0") + " + " + reference; break;
                    case 2: limits.Max = (limits.Max ?? "0") + " + " + reference; break;
                    default: limits.Pass = (limits.Pass ?? "{result} < 1000") + " and " + reference + " > 0"; break;
                }
            }

            // min/max together with pass is a validation problem (F212), not a graph problem: keep every reference.
            if (limits.Min is not null || limits.Max is not null || limits.Pass is not null) test.Limits = limits;

            tests.Add(test);
        }

        // Shuffle the suite order so "suite position" is not the same as the id.
        for (var i = tests.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (tests[i], tests[j]) = (tests[j], tests[i]);
        }

        return (tests, edge);
    }

    private static bool[,] Closure(bool[,] edge, int n)
    {
        var reach = (bool[,])edge.Clone();
        for (var k = 0; k < n; k++)
        for (var i = 0; i < n; i++)
        for (var j = 0; j < n; j++)
            if (reach[i, k] && reach[k, j]) reach[i, j] = true;
        return reach;
    }

    private static int IdOf(string id) => int.Parse(id[1..]);

    [Fact(Timeout = 120000)]
    public void Random_reference_graphs_report_every_cycle_and_order_everything_else()
    {
        var cyclicGraphs = 0;
        var acyclicGraphs = 0;

        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            for (var g = 0; g < 60; g++)
            {
                var (tests, edge) = RandomSuite(rng);
                var n = tests.Count;
                var reach = Closure(edge, n);
                var graph = SuiteDependencyGraph.Build(tests);
                var label = $"seed {seed} graph {g}";

                // Cyclic tests are exactly those that reach themselves.
                var expectedCyclic = Enumerable.Range(0, n).Where(i => reach[i, i]).Select(i => "t" + i).OrderBy(i => i).ToList();
                Assert.True(expectedCyclic.SequenceEqual(graph.CyclicTests.OrderBy(i => i)), label);
                if (expectedCyclic.Count > 0) cyclicGraphs++; else acyclicGraphs++;

                // Every reported cycle is a closed path along real edges, starting at its first test in the suite.
                var inReports = new HashSet<string>();
                foreach (var cycle in graph.Cycles)
                {
                    Assert.True(cycle.Count >= 2 && cycle[0] == cycle[^1], label);
                    for (var i = 0; i + 1 < cycle.Count; i++)
                    {
                        Assert.True(edge[IdOf(cycle[i]), IdOf(cycle[i + 1])], $"{label}: {string.Join(" → ", cycle)}");
                        inReports.Add(cycle[i]);
                    }

                    var positions = cycle.Take(cycle.Count - 1).Select(id => tests.FindIndex(t => t.Id == id)).ToList();
                    Assert.Equal(positions.Min(), positions[0]);
                }

                // Every cyclic test is in a report, and so is every cycle's component.
                Assert.True(expectedCyclic.OrderBy(i => i).SequenceEqual(inReports.OrderBy(i => i)), label);

                // Ordered = not cyclic and not reaching a cyclic test; dependencies come first.
                var expectedUnordered = Enumerable.Range(0, n).Where(i => reach[i, i] || Enumerable.Range(0, n).Any(j => reach[i, j] && reach[j, j])).Select(i => "t" + i).ToList();
                Assert.True(expectedUnordered.OrderBy(i => i).SequenceEqual(graph.Unordered.OrderBy(i => i)), label);
                Assert.Equal(n, graph.Order.Count + graph.Unordered.Count);
                Assert.Equal(graph.Order.Count, graph.Order.Distinct().Count());
                var position = graph.Order.Select((id, i) => (id, i)).ToDictionary(p => p.id, p => p.i);
                foreach (var id in graph.Order)
                foreach (var dependency in graph.DependsOn(id))
                    Assert.True(position[dependency] < position[id], label);

                // The validator reports a cycle through every cyclic test it can name (self-references are F208).
                var problems = FormulaValidator.ValidateTests(tests, NoConstants);
                var multiNode = graph.Cycles.Count(c => c.Count > 2);
                Assert.Equal(multiNode, problems.Count(p => p.Error.Code == "F209"));
                Assert.Equal(Enumerable.Range(0, n).Count(i => edge[i, i]), problems.Count(p => p.Error.Code == "F208"));
            }
        }

        Assert.True(cyclicGraphs > 100 && acyclicGraphs > 100, $"{cyclicGraphs} cyclic and {acyclicGraphs} acyclic graphs; the generator should produce both");
    }

    [Fact(Timeout = 120000)]
    public void Random_reference_graphs_evaluate_without_throwing_and_every_test_gets_a_result()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed + 1000);
            for (var g = 0; g < 40; g++)
            {
                var (tests, _) = RandomSuite(rng);
                var values = tests.ToDictionary(t => t.Id, t => V("x=" + rng.Next(1, 20)));
                var notPerformed = new HashSet<string>(tests.Where(_ => rng.NextDouble() < 0.1).Select(t => t.Id));
                var results = SuiteTestEvaluator.EvaluateSuite(tests, NoConstants, values, notPerformed);

                Assert.Equal(tests.Select(t => t.Id), results.Select(r => r.TestId));
                var graph = SuiteDependencyGraph.Build(tests);
                foreach (var result in results)
                {
                    if (graph.Unordered.Contains(result.TestId) && !notPerformed.Contains(result.TestId)) Assert.Equal("Incomplete", result.Evaluation.Status);
                    Assert.True(result.Evaluation.Status is "Pass" or "Fail" or "Incomplete" or "Not performed");
                    // Only a test the physicist marked has MarkedNotPerformed; a propagated one (E307) is Not performed with it false.
                    Assert.Equal(notPerformed.Contains(result.TestId), result.MarkedNotPerformed);
                }
            }
        }
    }

    [Fact(Timeout = 120000)]
    public void Random_suites_with_random_broken_formulas_validate_without_throwing()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed + 2000);
            for (var g = 0; g < 30; g++)
            {
                var n = rng.Next(1, 8);
                var tests = new List<SuiteTest>();
                for (var i = 0; i < n; i++)
                {
                    var test = T("t" + i, RandomFormula(rng), "x,y", rng.Next(-2, 9), RandomFormula(rng), RandomFormula(rng), rng.Next(3) == 0 ? RandomFormula(rng) : null);
                    if (rng.Next(6) == 0) test.Kind = SuiteTest.Checklist;
                    tests.Add(test);
                }

                var problems = FormulaValidator.ValidateTests(tests, new[] { new SuiteConstant { Id = "k", Value = 1 } });
                Assert.NotNull(problems);
                var results = SuiteTestEvaluator.EvaluateSuite(tests, NoConstants, new Dictionary<string, IReadOnlyDictionary<string, string?>>());
                Assert.Equal(n, results.Count);
            }
        }
    }
}
