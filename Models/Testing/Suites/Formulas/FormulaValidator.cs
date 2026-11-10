using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>Which text of a test a formula is (spec §4.4): the result formula or one of the limits.</summary>
public enum FormulaPart
{
    Formula,
    Min,
    Max,
    Pass,

    /// <summary>A test's condition (<c>when</c>, Stage B spec §5): a true/false formula over unit attributes and suite constants.</summary>
    When
}

/// <summary>What kind of value a unit attribute holds (Stage B spec §5).</summary>
public enum UnitAttributeKind
{
    Number,
    Boolean,
    Text
}

/// <summary>A unit attribute a formula may read: its field label and its kind (Stage B spec §5).</summary>
public sealed class UnitAttributeInfo
{
    public UnitAttributeInfo(string label, UnitAttributeKind kind)
    {
        Label = label;
        Kind = kind;
    }

    /// <summary>The field label, as shown to the user.</summary>
    public string Label { get; }

    public UnitAttributeKind Kind { get; }
}

/// <summary>What a formula is checked against: the owning test, its inputs, the suite constants and the suite's tests.</summary>
public sealed class ValidationContext
{
    public ValidationContext(FormulaPart part, string testId, IEnumerable<string> inputIds, IEnumerable<string> constantIds,
        IReadOnlyDictionary<string, bool> tests)
    {
        Part = part;
        TestId = testId;
        InputIds = inputIds.ToList();
        ConstantIds = constantIds.ToList();
        Tests = tests;
    }

    public FormulaPart Part { get; }
    public string TestId { get; }
    public IReadOnlyList<string> InputIds { get; }
    public IReadOnlyList<string> ConstantIds { get; }

    /// <summary>Every test of the resolved suite: id → whether it is a checklist.</summary>
    public IReadOnlyDictionary<string, bool> Tests { get; }

    /// <summary>Each input's readings rule by input id (Stage B spec §3): "1", "2" to "20", or "n". Use <see cref="ReadingsRule"/> to read it.</summary>
    public IReadOnlyDictionary<string, string> InputReadings { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The unit attributes of the suite's modality, by key (<c>{unit.key}</c>).</summary>
    public IReadOnlyDictionary<string, UnitAttributeInfo> UnitAttributes { get; init; } = new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal);

    public bool IsLimit => Part is not (FormulaPart.Formula or FormulaPart.When);

    /// <summary>The readings rule of an input; "1" (the default) when <see cref="InputReadings"/> doesn't list it.</summary>
    public string ReadingsRule(string inputId) => InputReadings.TryGetValue(inputId, out var rule) ? rule : "1";
}

/// <summary>The result of checking one formula: its problems and what it reads.</summary>
public sealed class FormulaCheck
{
    public FormulaCheck(IReadOnlyList<FormulaError> errors, IReadOnlyList<string> usedInputs, IReadOnlyList<string> testReferences)
    {
        Errors = errors;
        UsedInputs = usedInputs;
        TestReferences = testReferences;
    }

    public IReadOnlyList<FormulaError> Errors { get; }

    /// <summary>The input ids of the owning test that the formula reads.</summary>
    public IReadOnlyList<string> UsedInputs { get; }

    /// <summary>The test ids read through <c>{test.id.result}</c> that exist in the suite and are not the test itself.</summary>
    public IReadOnlyList<string> TestReferences { get; }

    public bool Ok => Errors.Count == 0;
}

/// <summary>A problem found in one formula of one test (or about the test: <see cref="Part"/> null).</summary>
public sealed class FormulaProblem
{
    public FormulaProblem(string testId, string? part, FormulaError error)
    {
        TestId = testId;
        Part = part;
        Error = error;
    }

    public string TestId { get; }

    /// <summary><c>formula</c>, <c>min</c>, <c>max</c>, <c>pass</c> or <c>decimals</c>.</summary>
    public string? Part { get; }

    public FormulaError Error { get; }
}

/// <summary>
/// Static checks of formulas (spec §4.5, F2xx): names, properties, types, argument counts and cross-test
/// references. Pure and total. <see cref="ValidateTests"/> checks a whole resolved suite including cycles.
/// </summary>
public static class FormulaValidator
{
    private static readonly string[] Properties = { "average", "mean", "target" };

    private enum Kind
    {
        Number,
        Boolean,
        Unknown
    }

    /// <summary>Parses and checks one formula text.</summary>
    public static FormulaCheck Validate(string? text, ValidationContext context)
    {
        var parsed = FormulaParser.Parse(text);
        if (parsed.Root is null) return new FormulaCheck(parsed.Errors, Array.Empty<string>(), Array.Empty<string>());
        return Validate(parsed.Root, context);
    }

    public static FormulaCheck Validate(Expr root, ValidationContext context)
    {
        var errors = new List<FormulaError>();
        var inputs = new List<string>();
        var tests = new List<string>();
        var kind = Check(root, context, errors, inputs, tests);
        if (context.Part == FormulaPart.Pass)
        {
            if (kind == Kind.Number)
                errors.Add(new FormulaError("F212", "pass must be a true/false formula, for example a comparison", root.Start, root.Length));
        }
        else if (kind == Kind.Boolean)
        {
            var what = context.Part == FormulaPart.Formula ? "The result" : "A limit";
            errors.Add(new FormulaError("F205", $"{what} must be a number, this is a comparison", root.Start, root.Length));
        }

        return new FormulaCheck(errors, inputs, tests);
    }

    private static Kind Check(Expr e, ValidationContext ctx, List<FormulaError> errors, List<string> inputs, List<string> tests)
    {
        switch (e)
        {
            case NumberExpr:
                return Kind.Number;
            case GroupExpr g:
                return Check(g.Inner, ctx, errors, inputs, tests);
            case StringExpr s:
                errors.Add(new FormulaError("F212", "Text can only be a cases label or be compared with a text unit attribute", s.Start, s.Length));
                return Kind.Unknown;
            case VariableExpr v:
                CheckVariable(v, ctx, errors, inputs, tests);
                return Kind.Number;
            case UnaryExpr u:
            {
                var operand = Check(u.Operand, ctx, errors, inputs, tests);
                if (u.Op == "not")
                {
                    Expect(operand, Kind.Boolean, u.Operand, "not needs a true/false value", errors);
                    return Kind.Boolean;
                }

                Expect(operand, Kind.Number, u.Operand, $"\"{u.Op}\" needs a number", errors);
                return Kind.Number;
            }
            case BinaryExpr b:
            {
                var left = Check(b.Left, ctx, errors, inputs, tests);
                var right = Check(b.Right, ctx, errors, inputs, tests);
                if (b.Op is "and" or "or")
                {
                    Expect(left, Kind.Boolean, b.Left, $"{b.Op} needs true/false values", errors);
                    Expect(right, Kind.Boolean, b.Right, $"{b.Op} needs true/false values", errors);
                    return Kind.Boolean;
                }

                var message = $"\"{b.Op}\" needs numbers";
                Expect(left, Kind.Number, b.Left, message, errors);
                Expect(right, Kind.Number, b.Right, message, errors);
                return b.Op is "+" or "-" or "*" or "/" or "^" ? Kind.Number : Kind.Boolean;
            }
            case CallExpr c:
            {
                var problem = FormulaFunctions.ArityProblem(c.Name, c.Args.Count);
                if (problem is not null) errors.Add(new FormulaError("F204", problem, c.Start, c.Length));
                else if (c.Name == "sd" && c.Args.Count == 1) errors.Add(new FormulaError("F204", "sd needs at least 2 values", c.Start, c.Length));
                foreach (var arg in c.Args)
                    Expect(Check(arg, ctx, errors, inputs, tests), Kind.Number, arg, $"{c.Name} needs numbers", errors);
                return Kind.Number;
            }
            default:
                return Kind.Unknown;
        }
    }

    private static void Expect(Kind actual, Kind wanted, Expr at, string message, List<FormulaError> errors)
    {
        if (actual != Kind.Unknown && actual != wanted)
            errors.Add(new FormulaError("F212", message, at.Start, at.Length));
    }

    private static void CheckVariable(VariableExpr v, ValidationContext ctx, List<FormulaError> errors, List<string> inputs, List<string> tests)
    {
        switch (v.Kind)
        {
            case VariableKind.Input:
                if (!ctx.InputIds.Contains(v.Name, StringComparer.Ordinal))
                {
                    var hint = FormulaError.Suggest(v.Name, ctx.InputIds);
                    errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {{{hint}}}?"),
                        v.Start, v.Length, hint));
                    return;
                }

                if (!inputs.Contains(v.Name)) inputs.Add(v.Name);
                if (v.Property is not null && !Properties.Contains(v.Property, StringComparer.Ordinal))
                {
                    var hint = FormulaError.Suggest(v.Property, Properties);
                    errors.Add(new FormulaError("F202", $"Unknown property .{v.Property}" + (hint is null ? string.Empty : $" — did you mean .{hint}?"),
                        v.Start, v.Length, hint));
                }

                return;
            case VariableKind.Const:
                if (!ctx.ConstantIds.Contains(v.Name, StringComparer.Ordinal))
                {
                    var hint = FormulaError.Suggest(v.Name, ctx.ConstantIds);
                    errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {{const.{hint}}}?"),
                        v.Start, v.Length, hint));
                }

                return;
            case VariableKind.Result:
                if (!ctx.IsLimit) errors.Add(new FormulaError("F203", "{result} is only allowed in limits", v.Start, v.Length));
                return;
            case VariableKind.Test:
                CheckTestReference(v, ctx, errors, tests);
                return;
            default:
                errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}", v.Start, v.Length));
                return;
        }
    }

    private static void CheckTestReference(VariableExpr v, ValidationContext ctx, List<FormulaError> errors, List<string> tests)
    {
        if (v.Property != "result")
            errors.Add(new FormulaError("F210", "Only .result is supported for another test in this version", v.Start, v.Length));

        if (string.Equals(v.Name, ctx.TestId, StringComparison.Ordinal))
        {
            errors.Add(new FormulaError("F208", "A test can't use its own result; use {result} in its limits", v.Start, v.Length));
            return;
        }

        if (!ctx.Tests.TryGetValue(v.Name, out var checklist))
        {
            var hint = FormulaError.Suggest(v.Name, ctx.Tests.Keys);
            errors.Add(new FormulaError("F206", $"Unknown test {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {hint}?"), v.Start, v.Length, hint));
            return;
        }

        if (checklist)
        {
            errors.Add(new FormulaError("F207", $"\"{v.Name}\" is a checklist and has no numeric result", v.Start, v.Length));
            return;
        }

        if (!tests.Contains(v.Name)) tests.Add(v.Name);
    }

    /// <summary>
    /// Checks every numeric test of a resolved suite: decimals (F211), each formula and limit, and circular
    /// references between tests (F209, listed in suite order). Checklist tests have no formulas.
    /// </summary>
    public static IReadOnlyList<FormulaProblem> ValidateTests(IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuiteConstant> constants)
    {
        var problems = new List<FormulaProblem>();
        var byId = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in tests) byId[t.Id] = t.IsChecklist;
        var constantIds = constants.Select(c => c.Id).ToList();

        foreach (var test in tests.Where(t => !t.IsChecklist))
        {
            if (test.Decimals < 0 || test.Decimals > 6)
                problems.Add(new FormulaProblem(test.Id, "decimals", new FormulaError("F211", "decimals must be a whole number from 0 to 6", 0, 0)));

            var inputIds = test.Inputs.Select(i => i.Id).ToList();
            Add(test, "formula", FormulaPart.Formula, test.Formula);
            Add(test, "min", FormulaPart.Min, test.Limits?.Min);
            Add(test, "max", FormulaPart.Max, test.Limits?.Max);
            Add(test, "pass", FormulaPart.Pass, test.Limits?.Pass);
            if (test.Limits is { } limits && !string.IsNullOrWhiteSpace(limits.Pass) && (!string.IsNullOrWhiteSpace(limits.Min) || !string.IsNullOrWhiteSpace(limits.Max)))
                problems.Add(new FormulaProblem(test.Id, "pass", new FormulaError("F212", "pass can't be combined with min or max", 0, 0)));

            void Add(SuiteTest owner, string name, FormulaPart part, string? text)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (part == FormulaPart.Formula)
                        problems.Add(new FormulaProblem(owner.Id, name, new FormulaError("F101", "The test has no formula", 0, 0)));
                    return;
                }

                var check = Validate(text, new ValidationContext(part, owner.Id, inputIds, constantIds, byId));
                foreach (var error in check.Errors) problems.Add(new FormulaProblem(owner.Id, name, error));
            }
        }

        foreach (var cycle in SuiteDependencyGraph.Build(tests).Cycles.Where(c => c.Count > 2))
            problems.Add(new FormulaProblem(cycle[0], "formula", new FormulaError("F209", "Circular reference: " + string.Join(" → ", cycle), 0, 0)));

        return problems;
    }
}
