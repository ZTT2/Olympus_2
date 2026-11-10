using System.Globalization;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.SuiteFormulas;

/// <summary>Builders and shortcuts shared by the formula engine tests.</summary>
internal static class FormulaTestHelpers
{
    public static readonly IReadOnlyList<SuiteConstant> NoConstants = Array.Empty<SuiteConstant>();

    /// <summary>A scope with inputs given as (id, reading, target).</summary>
    public static FormulaScope Scope(params (string Id, double? Reading, double? Target)[] inputs)
    {
        var scope = new FormulaScope();
        foreach (var (id, reading, target) in inputs) scope.Inputs[id] = new InputSlot(id, "Input " + id, reading, target);
        return scope;
    }

    public static FormulaScope ScopeOf(params (string Id, double Reading)[] inputs) =>
        Scope(inputs.Select(i => (i.Id, (double?)i.Reading, (double?)null)).ToArray());

    public static EvalResult Eval(string formula, FormulaScope? scope = null) => FormulaEvaluator.Evaluate(formula, scope ?? new FormulaScope());

    public static double Num(string formula, FormulaScope? scope = null)
    {
        var result = Eval(formula, scope);
        Assert.True(result.Ok, result.Error?.ToString() ?? "no value");
        var value = result.Value!.Value;
        Assert.False(value.IsBoolean);
        return value.Number;
    }

    public static bool Bool(string formula, FormulaScope? scope = null)
    {
        var result = Eval(formula, scope);
        Assert.True(result.Ok, result.Error?.ToString() ?? "no value");
        var value = result.Value!.Value;
        Assert.True(value.IsBoolean);
        return value.Boolean;
    }

    public static string ErrorCode(string formula, FormulaScope? scope = null)
    {
        var result = Eval(formula, scope);
        Assert.NotNull(result.Error);
        return result.Error!.Code;
    }

    /// <summary>A numeric test; <paramref name="inputs"/> is a comma-separated list of ids.</summary>
    public static SuiteTest T(string id, string? formula, string inputs = "x", int decimals = 2, string? min = null, string? max = null,
        string? pass = null, string? name = null)
    {
        var test = new SuiteTest
        {
            Id = id, Name = name ?? "Test " + id, Formula = formula, Decimals = decimals,
            Inputs = inputs.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(i => new SuiteInput { Id = i, Label = "Reading " + i }).ToList()
        };
        if (min is not null || max is not null || pass is not null) test.Limits = new SuiteLimits { Min = min, Max = max, Pass = pass };
        return test;
    }

    public static SuiteTest Checklist(string id, params string[] items) => new()
    {
        Id = id, Name = "Checklist " + id, Kind = SuiteTest.Checklist,
        Inputs = items.Select(i => new SuiteInput { Id = i, Label = i }).ToList()
    };

    /// <summary>Entered values from "id=value" pairs.</summary>
    public static IReadOnlyDictionary<string, string?> V(params string[] pairs)
    {
        var values = new Dictionary<string, string?>();
        foreach (var pair in pairs)
        {
            var at = pair.IndexOf('=');
            values[pair[..at]] = pair[(at + 1)..];
        }

        return values;
    }

    public static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    public static SuiteTestResult Run(SuiteTest test, params string[] pairs) =>
        SuiteTestEvaluator.Evaluate(test, V(pairs), NoConstants);

    /// <summary>Evaluates a whole suite; <paramref name="values"/> maps test id → "id=value" pairs.</summary>
    public static IReadOnlyDictionary<string, SuiteTestResult> RunSuite(IReadOnlyList<SuiteTest> tests, Dictionary<string, string[]> values,
        params string[] notPerformed)
    {
        var byTest = values.ToDictionary(kv => kv.Key, kv => V(kv.Value));
        var results = SuiteTestEvaluator.EvaluateSuite(tests, NoConstants, byTest, new HashSet<string>(notPerformed));
        return results.ToDictionary(r => r.TestId);
    }

    /// <summary>The syntax tree as text with every operation in brackets, to check precedence.</summary>
    public static string Show(Expr e) => e switch
    {
        NumberExpr n => n.Value.ToString(CultureInfo.InvariantCulture),
        VariableExpr v => "{" + v.Raw + "}",
        GroupExpr g => Show(g.Inner),
        UnaryExpr u => $"({u.Op} {Show(u.Operand)})",
        BinaryExpr b => $"({Show(b.Left)} {b.Op} {Show(b.Right)})",
        CallExpr c => $"{c.Name}[{string.Join(", ", c.Args.Select(Show))}]",
        _ => "?"
    };

    public static string Parsed(string text)
    {
        var result = FormulaParser.Parse(text);
        Assert.True(result.Ok, result.Errors.FirstOrDefault()?.ToString());
        return Show(result.Root!);
    }

    public static FormulaError ParseError(string text)
    {
        var result = FormulaParser.Parse(text);
        Assert.False(result.Ok);
        Assert.Null(result.Root);
        return Assert.Single(result.Errors);
    }
}
