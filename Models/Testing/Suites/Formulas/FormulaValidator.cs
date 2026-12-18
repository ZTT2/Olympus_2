using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
    When,

    /// <summary>A block's <c>when</c> in a test report template (Stage D spec §3.3): a true/false formula over <c>{session.…}</c> variables.</summary>
    BlockWhen,
    Applies,
    PageColumn,
    PageCell
}

/// <summary>What kind of value a unit attribute holds (Stage B spec §5).</summary>
public enum UnitAttributeKind
{
    Number,
    Boolean,
    Text,

    /// <summary>A list of numbers (a reference-model number list such as kV settings).</summary>
    List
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

    public IReadOnlyDictionary<string, PageContext> Pages { get; init; } = new Dictionary<string, PageContext>(StringComparer.Ordinal);
    public PageTableContext? Table { get; init; }

    /// <summary>The owning test's for-each kind (<see cref="SuiteTest.ForEach"/>), or null for an ordinary test.</summary>
    public string? ForEach { get; init; }

    /// <summary>The component fields a for-each test of <see cref="ForEach"/>'s kind may read (<c>{probe.key}</c>…), by key.</summary>
    public IReadOnlyDictionary<string, UnitAttributeInfo> ComponentAttributes { get; init; } = new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal);

    /// <summary>The hybrid fields (<c>{hybrid.key}</c>) of the suite's modality; null when the modality has no hybrid link (F230).</summary>
    public IReadOnlyDictionary<string, UnitAttributeInfo>? HybridAttributes { get; init; }

    public bool IsLimit => Part is not (FormulaPart.Formula or FormulaPart.When or FormulaPart.BlockWhen or FormulaPart.Applies or FormulaPart.PageColumn or FormulaPart.PageCell);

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
public static partial class FormulaValidator
{
    private static readonly string[] Properties =
    {
        "average", "mean", "target", "sd", "cov", "min", "max", "range", "sum", "count", "median", "first", "last", "worst"
    };

    /// <summary>The built-in constants of the language (spec §2.2): <c>{const.pi}</c> and <c>{const.e}</c>.</summary>
    private static readonly string[] BuiltInConstants = { "pi", "e" };

    /// <summary>Functions whose arguments may be numbers or lists of readings.</summary>
    private static readonly HashSet<string> ListFunctions = new(StringComparer.Ordinal)
    {
        "min", "max", "mean", "avg", "sd", "median", "worst", "count", "cov",
        "percenterror", "deviation", "linearity", "interpolate", "halfvalue", "linfit", "polyval", "polyrsq", "polycoef"
    };

    private enum Kind
    {
        Number,
        Boolean,
        List,
        Text,
        Unknown
    }

    /// <summary>What one check walks with: the context, the findings so far and the big-operator indexes in scope.</summary>
    private sealed class State
    {
        public State(ValidationContext context)
        {
            Context = context;
        }

        public ValidationContext Context { get; }
        public List<FormulaError> Errors { get; } = new();
        public List<string> Inputs { get; } = new();
        public List<string> Tests { get; } = new();
        public List<string> Indexes { get; } = new();
        public HashSet<VariableExpr> InvalidPageUses { get; } = new();
    }

    /// <summary>Parses and checks one formula text.</summary>
    public static FormulaCheck Validate(string? text, ValidationContext context)
    {
        var parsed = FormulaParser.Parse(text,false,context.Part == FormulaPart.PageColumn);
        if (parsed.Root is null)
        {
            var bareCount = FormulaLexer.Tokenize(text).Tokens.FirstOrDefault(t => t.Kind == TokenKind.Word && t.Text == "n");
            if (context.Part is FormulaPart.PageColumn or FormulaPart.PageCell && bareCount is { Text: "n" })
                return new FormulaCheck(new[] { FormulaError.PageReadingCountNotAllowed(bareCount.Start,bareCount.Length) },Array.Empty<string>(),Array.Empty<string>());
            return new FormulaCheck(parsed.Errors,Array.Empty<string>(),Array.Empty<string>());
        }
        return Validate(parsed.Root, context);
    }

    /// <summary>The session variables a report block's <c>when</c> may read, with their kinds (Stage D spec §3.3).</summary>
    private static readonly Dictionary<string, Kind> SessionVariables = new(StringComparer.Ordinal)
    {
        ["overall"] = Kind.Text,
        ["testType"] = Kind.Text,
        ["status"] = Kind.Text,
        ["failCount"] = Kind.Number,
        ["passCount"] = Kind.Number,
        ["recordedCount"] = Kind.Number,
        ["imageCount"] = Kind.Number,
        ["instrumentCount"] = Kind.Number,
        ["isRetest"] = Kind.Boolean,
        ["isSigned"] = Kind.Boolean,
        ["hasNotes"] = Kind.Boolean
    };

    /// <summary>Parses and checks a report block's <c>when</c> (<see cref="FormulaPart.BlockWhen"/>): a true/false formula over session variables.</summary>
    public static FormulaCheck ValidateBlockWhen(string? text)
    {
        var parsed = FormulaParser.Parse(text, sessionVariables: true);
        if (parsed.Root is null) return new FormulaCheck(parsed.Errors, Array.Empty<string>(), Array.Empty<string>());
        var context = new ValidationContext(FormulaPart.BlockWhen, string.Empty, Array.Empty<string>(), Array.Empty<string>(), new Dictionary<string, bool>());
        return Validate(parsed.Root, context);
    }

    public static FormulaCheck Validate(Expr root, ValidationContext context)
    {
        var state = new State(context);
        var errors = state.Errors;
        CheckPageUses(root,state);
        Kind kind;
        try
        {
            kind = Check(root, state);
        }
        catch (InsufficientExecutionStackException)
        {
            errors.Add(new FormulaError("F101", "The formula is too complex to check", root.Start, root.Length));
            return new FormulaCheck(errors, state.Inputs, state.Tests);
        }

        if (errors.Any(e => e.Code is "F223" or "F224" or "F225" or "F226" or "F227")) return new FormulaCheck(errors,state.Inputs,state.Tests);

        if (context.Part is FormulaPart.Pass or FormulaPart.When or FormulaPart.BlockWhen or FormulaPart.Applies)
        {
            if (kind is Kind.Number or Kind.List or Kind.Text)
            {
                errors.Add(new FormulaError("F212", context.Part == FormulaPart.Pass
                    ? "pass must be a true/false formula, for example a comparison"
                    : "A condition must be a true/false formula, for example a comparison", root.Start, root.Length));
            }
        }
        else if (kind == Kind.Boolean && (context.Part is not (FormulaPart.PageColumn or FormulaPart.PageCell) || Unwrap(root) is not BinaryExpr { Op: "=" or "!=" }))
        {
            var what = context.Part == FormulaPart.Formula ? "The result" : "A limit";
            errors.Add(new FormulaError("F205", $"{what} must be a number, this is a comparison", root.Start, root.Length));
        }
        else if (kind is Kind.List || kind == Kind.Text && !(context.Part is FormulaPart.PageColumn or FormulaPart.PageCell && PageEvaluator.IsTextCases(root)))
        {
            var what = context.Part == FormulaPart.Formula ? "The result" : "A limit";
            errors.Add(new FormulaError("F212", $"{what} must be a number, this is {(kind == Kind.List ? "a list of readings" : "text")}", root.Start, root.Length));
        }

        return new FormulaCheck(errors, state.Inputs, state.Tests);
    }

    private static Expr Unwrap(Expr e)
    {
        while (e is GroupExpr g) e = g.Inner;
        return e;
    }

    /// <summary>A left-leaning chain (<c>1+1+1…</c>) is walked in a loop, so its length can't overflow the stack.</summary>
    private static Kind CheckBinaryChain(BinaryExpr chain, State s)
    {
        var spine = new Stack<BinaryExpr>();
        Expr leftmost = chain;
        while (leftmost is BinaryExpr node)
        {
            spine.Push(node);
            leftmost = node.Left;
        }

        var left = Check(leftmost, s);
        while (spine.Count > 0)
        {
            var b = spine.Pop();
            left = CheckBinary(b, left, Check(b.Right, s), s.Errors);
        }

        return left;
    }

    private static Kind CheckBinary(BinaryExpr b, Kind left, Kind right, List<FormulaError> errors)
    {
        if (b.Op is "and" or "or")
        {
            Expect(left, Kind.Boolean, b.Left, $"{b.Op} needs true/false values", errors);
            Expect(right, Kind.Boolean, b.Right, $"{b.Op} needs true/false values", errors);
            return Kind.Boolean;
        }

        if (b.Op is "=" or "!=" && (left == Kind.Text || right == Kind.Text))
        {
            var message = $"Text can only be compared (\"{b.Op}\") with a text unit attribute";
            var before = errors.Count;
            Expect(left, Kind.Text, b.Left, message, errors);
            Expect(right, Kind.Text, b.Right, message, errors);
            if (errors.Count == before && (Unwrap(b.Left) is StringExpr) == (Unwrap(b.Right) is StringExpr))
                errors.Add(new FormulaError("F212", message, b.Start, b.Length));
            return errors.Count == before ? Kind.Boolean : Kind.Unknown;
        }

        var needs = $"\"{b.Op}\" needs numbers";
        var countBefore = errors.Count;
        Expect(left, Kind.Number, b.Left, needs, errors);
        Expect(right, Kind.Number, b.Right, needs, errors);
        if (errors.Count > countBefore) return Kind.Unknown;
        return b.Op is "+" or "-" or "*" or "/" or "^" ? Kind.Number : Kind.Boolean;
    }

    private static Kind Check(Expr e, State s)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var errors = s.Errors;
        switch (e)
        {
            case NumberExpr:
            case BoundIndexExpr:
                return Kind.Number;
            case ReadingCountExpr count:
                return CheckReadingCount(count, s);
            case GroupExpr g:
                return Check(g.Inner, s);
            case StringExpr:
                return Kind.Text;
            case SymbolExpr sym:
            {
                var known = sym.Name is "pi" || s.Context.ConstantIds.Contains(sym.Name, StringComparer.Ordinal);
                errors.Add(known
                    ? new FormulaError("F103", $"\"{sym.Name}\" has no value here — use {{const.{sym.Name}}}", sym.Start, sym.Length, $"{{const.{sym.Name}}}")
                    : new FormulaError("F103", $"\"{sym.Name}\" has no value here — it is only a symbol for typesetting", sym.Start, sym.Length));
            }
                return Kind.Unknown;
            case VariableExpr v:
                return CheckVariable(v, s);
            case UnaryExpr u:
            {
                var operand = Check(u.Operand, s);
                if (u.Op == "not")
                {
                    Expect(operand, Kind.Boolean, u.Operand, "not needs a true/false value", errors);
                    return Kind.Boolean;
                }

                Expect(operand, Kind.Number, u.Operand, $"\"{u.Op}\" needs a number", errors);
                return Kind.Number;
            }
            case BinaryExpr b:
                return CheckBinaryChain(b, s);
            case CallExpr c:
                return CheckCall(c, s, subscripted: false);
            case BigOperatorExpr op:
            {
                Expect(Check(op.Lower, s), Kind.Number, op.Lower, $"The start of {BigName(op)} must be a number", errors);
                Expect(Check(op.Upper, s), Kind.Number, op.Upper, $"The end of {BigName(op)} must be a number", errors);
                s.Indexes.Add(op.IndexName);
                var body = Check(op.Body, s);
                s.Indexes.RemoveAt(s.Indexes.Count - 1);
                Expect(body, Kind.Number, op.Body, $"The body of {BigName(op)} must be a number", errors);
                return Kind.Number;
            }
            case CasesExpr cases:
            {
                // A calculated page column or cell may give text: every case value a text literal ("Pass", "Fail").
                var text = s.Context.Part is FormulaPart.PageColumn or FormulaPart.PageCell && PageEvaluator.IsTextCases(cases);
                foreach (var branch in cases.Branches)
                {
                    if (text) Check(branch.Value, s);
                    else Expect(Check(branch.Value, s), Kind.Number, branch.Value, "A case value must be a number", errors);
                    if (branch.Condition is { } condition)
                        Expect(Check(condition, s), Kind.Boolean, condition, "A case condition must be true/false", errors);
                }

                return text ? Kind.Text : Kind.Number;
            }
            case SubscriptExpr sub:
            {
                var inner = Unwrap(sub.Base);
                if (inner is CallExpr { Name: "linfit" } call)
                {
                    CheckCall(call, s, subscripted: true);
                    if (Unwrap(sub.Subscript) is not NumberExpr { Value: 1 or 2 or 3 })
                        errors.Add(FormulaError.LinfitNeedsSubscript(sub.Start, sub.Length));
                    return Kind.Number;
                }

                var before = errors.Count;
                Check(sub.Base, s);
                if (errors.Count == before)
                    errors.Add(new FormulaError("F103", "A subscript is only supported on linfit(…)", sub.Start, sub.Length));
                return Kind.Unknown;
            }
            default:
                return Kind.Unknown;
        }
    }

    /// <summary>Bare <c>n</c>: a number, but only where the test has an input with several readings (F213) and never in a condition (F216).</summary>
    private static Kind CheckReadingCount(ReadingCountExpr n, State s)
    {
        var ctx = s.Context;
        if (ctx.Part is FormulaPart.PageColumn or FormulaPart.PageCell) s.Errors.Add(FormulaError.PageReadingCountNotAllowed(n.Start,n.Length));
        else if (ctx.Part == FormulaPart.Applies) s.Errors.Add(FormulaError.AppliesVariableNotAllowed(n.Start,n.Length));
        else if (ctx.Part is FormulaPart.When or FormulaPart.BlockWhen)
            s.Errors.Add(FormulaError.ConditionVariableNotAllowed(n.Start, n.Length));
        else if (!ctx.InputIds.Any(id => ctx.ReadingsRule(id) != "1"))
            s.Errors.Add(new FormulaError("F213", "\"n\" needs an input with several readings, and this test has none", n.Start, n.Length));
        return Kind.Number;
    }

    private static string BigName(BigOperatorExpr op) => op.Kind == BigOperatorKind.Sum ? "sum" : "product";

    private static Kind CheckCall(CallExpr c, State s, bool subscripted)
    {
        var errors = s.Errors;
        var problem = FormulaFunctions.ArityProblem(c.Name, c.Args.Count);
        var kinds = new List<Kind>();
        foreach (var arg in c.Args) kinds.Add(Check(arg, s));
        if (problem is not null) errors.Add(new FormulaError("F204", problem, c.Start, c.Length));
        else if (c.Name == "sd" && c.Args.Count == 1 && kinds[0] != Kind.List && kinds[0] != Kind.Unknown)
            errors.Add(new FormulaError("F204", "sd needs at least 2 values", c.Start, c.Length));

        if (c.Name == "linfit" && !subscripted)
            errors.Add(FormulaError.LinfitNeedsSubscript(c.Start, c.Length));

        for (var i = 0; i < c.Args.Count; i++)
        {
            var arg = c.Args[i];
            var kind = kinds[i];
            if (ListFunctions.Contains(c.Name))
            {
                // The last value of interpolate, and the degree, x and power of the polynomial fits, are plain numbers;
                // every other argument is a number or a list of readings.
                var numberOnly = (c.Name == "interpolate" && i == 2) || (c.Name is "polyval" or "polyrsq" or "polycoef" && i >= 2);
                if (kind == Kind.List && !numberOnly) continue;
                Expect(kind, Kind.Number, arg, $"{c.Name} needs numbers or a list of readings", errors);
            }
            else
            {
                Expect(kind, Kind.Number, arg, $"{c.Name} needs numbers", errors);
            }
        }

        return c.Name == "linfit" ? (subscripted ? Kind.List : Kind.Unknown) : Kind.Number;
    }

    private static void Expect(Kind actual, Kind wanted, Expr at, string message, List<FormulaError> errors)
    {
        if (actual != Kind.Unknown && actual != wanted)
            errors.Add(new FormulaError("F212", message, at.Start, at.Length));
    }

    private static Kind CheckVariable(VariableExpr v, State s)
    {
        var ctx = s.Context;
        // An input named like a prefix ({probe.average}) keeps its meaning.
        if (v.Kind is VariableKind.Component or VariableKind.Hybrid && ctx.InputIds.Contains(v.Property ?? ForEachKinds.HybridPrefix, StringComparer.Ordinal))
            v = new VariableExpr(VariableKind.Input, v.Property ?? ForEachKinds.HybridPrefix, v.Name, v.Raw, v.Start, v.Length);
        var errors = s.Errors;
        if (s.InvalidPageUses.Contains(v)) return Kind.Unknown;
        if (v.Kind == VariableKind.Row || v.Kind == VariableKind.Input && v.Name == "row" && v.Property is not null && !ctx.InputIds.Contains("row",StringComparer.Ordinal))
        {
            if (ctx.Part != FormulaPart.PageColumn) { errors.Add(FormulaError.RowOutsideColumn(v.Raw,v.Start,v.Length)); return Kind.Unknown; }
            if (RowStatistics.Contains(v.Property ?? "") || v.Property == "n") return Kind.Number;
            errors.Add(FormulaError.UnknownPageItem(v.Raw,RowStatistics,v.Start,v.Length)); return Kind.Unknown;
        }
        if (ctx.Part is FormulaPart.PageColumn or FormulaPart.PageCell && v.Kind is not (VariableKind.Const or VariableKind.Unit or VariableKind.Data)
            && !(v.Kind == VariableKind.Input && v.Property is null && ctx.Table?.Columns.ContainsKey(v.Name) == true))
        { errors.Add(FormulaError.PageFamilyNotAllowed(v.Start,v.Length)); return Kind.Unknown; }
        if (ctx.Part == FormulaPart.Applies && v.Kind is not (VariableKind.Const or VariableKind.Unit or VariableKind.Data))
        { errors.Add(FormulaError.AppliesVariableNotAllowed(v.Start,v.Length)); return Kind.Unknown; }
        if (v.Kind == VariableKind.Data)
        {
            if (ctx.Part is FormulaPart.When or FormulaPart.BlockWhen) { errors.Add(FormulaError.ConditionVariableNotAllowed(v.Start,v.Length)); return Kind.Unknown; }
            return CheckPageVariable(v,s);
        }
        if (ctx.Part == FormulaPart.PageColumn && v.Kind == VariableKind.Input && ctx.Table?.Columns.TryGetValue(v.Name,out var local) == true)
            return PageItemKind(local,false);
        if (ctx.Part == FormulaPart.When && v.Kind is VariableKind.Input or VariableKind.Result or VariableKind.Test or VariableKind.Fleet or VariableKind.Component)
        {
            errors.Add(FormulaError.ConditionVariableNotAllowed(v.Start, v.Length));
            return Kind.Unknown;
        }

        if (v.Kind == VariableKind.Session)
        {
            if (ctx.Part != FormulaPart.BlockWhen)
            {
                errors.Add(new FormulaError("F201", $"{{{v.Raw}}} is only allowed in a report block's condition", v.Start, v.Length));
                return Kind.Unknown;
            }

            if (SessionVariables.TryGetValue(v.Name, out var sessionKind)) return sessionKind;
            errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}", v.Start, v.Length));
            return Kind.Unknown;
        }

        if (ctx.Part == FormulaPart.BlockWhen)
        {
            // A report block's when may read the unit's attributes (any key: the template does not know the unit) and
            // whether a test was performed; {test.id.result} and the other families stay out.
            if (v.Kind == VariableKind.Unit) return Kind.Unknown;
            if (v.Kind == VariableKind.Test && v.Property == "performed") return Kind.Boolean;
        }

        if (ctx.Part == FormulaPart.BlockWhen
            && (v.Kind is VariableKind.Input or VariableKind.Result or VariableKind.Test or VariableKind.Unit or VariableKind.Fleet
                    or VariableKind.Component or VariableKind.Hybrid
                || (v.Kind == VariableKind.Const && !BuiltInConstants.Contains(v.Name, StringComparer.Ordinal))))
        {
            errors.Add(FormulaError.ConditionVariableNotAllowed(v.Start, v.Length));
            return Kind.Unknown;
        }

        switch (v.Kind)
        {
            case VariableKind.Input:
                return CheckInput(v, s);
            case VariableKind.Const:
                if (BuiltInConstants.Contains(v.Name, StringComparer.Ordinal)) return Kind.Number;
                if (!ctx.ConstantIds.Contains(v.Name, StringComparer.Ordinal))
                {
                    var hint = FormulaError.Suggest(v.Name, ctx.ConstantIds);
                    errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {{const.{hint}}}?"),
                        v.Start, v.Length, hint));
                }

                return Kind.Number;
            case VariableKind.Result:
                if (!ctx.IsLimit) errors.Add(new FormulaError("F203", "{result} is only allowed in limits", v.Start, v.Length));
                return Kind.Number;
            case VariableKind.Test:
                CheckTestReference(v, ctx, errors, s.Tests);
                return Kind.Number;
            case VariableKind.Fleet:
                CheckFleetReference(v, ctx, errors);
                return Kind.Number;
            case VariableKind.Unit:
                if (!ctx.UnitAttributes.TryGetValue(v.Name, out var attribute))
                {
                    errors.Add(FormulaError.UnknownUnitAttribute(v.Name, ctx.UnitAttributes.Keys, v.Start, v.Length));
                    return Kind.Unknown;
                }

                return KindOf(attribute);
            case VariableKind.Component or VariableKind.Hybrid:
                return CheckComponentOrHybrid(v, ctx, errors);
            default:
                errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}", v.Start, v.Length));
                return Kind.Unknown;
        }
    }

    private static Kind CheckInput(VariableExpr v, State s)
    {
        var ctx = s.Context;
        var errors = s.Errors;
        if (!ctx.InputIds.Contains(v.Name, StringComparer.Ordinal))
        {
            var hint = FormulaError.Suggest(v.Name, ctx.InputIds);
            errors.Add(new FormulaError("F201", $"Unknown variable {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {{{hint}}}?"),
                v.Start, v.Length, hint));
            return Kind.Unknown;
        }

        if (!s.Inputs.Contains(v.Name)) s.Inputs.Add(v.Name);
        var rule = ctx.ReadingsRule(v.Name);
        if (v.Property is null) return rule == "1" ? Kind.Number : Kind.List;
        var property = v.Property;
        if (Properties.Contains(property, StringComparer.Ordinal)) return Kind.Number;

        if (property.Length > 0 && property.All(char.IsAsciiDigit))
        {
            if (rule == "n")
            {
                if (!int.TryParse(property, out var readingNumber) || readingNumber < 1)
                    errors.Add(new FormulaError("F213", $"{{{v.Raw}}}: readings are counted from 1", v.Start, v.Length));
            }
            else
            {
                var count = rule == "1" ? 1 : int.TryParse(rule, out var parsed) ? parsed : 1;
                if (!int.TryParse(property, out var number) || number < 1 || number > count)
                    errors.Add(FormulaError.ReadingNumberOutOfRange(v.Raw, v.Name, count, v.Start, v.Length));
            }

            return Kind.Number;
        }

        if (s.Indexes.Contains(property, StringComparer.Ordinal)) return Kind.Number;
        if (property.Length == 1 && char.IsAsciiLetterLower(property[0]))
        {
            if (s.Indexes.Count == 0) errors.Add(FormulaError.IndexOutsideBigOperator(v.Raw, v.Start, v.Length));
            else errors.Add(new FormulaError("F214", $"{{{v.Raw}}}: no enclosing sum or product binds \"{property}\"", v.Start, v.Length));
            return Kind.Number;
        }

        var suggestion = FormulaError.Suggest(property, Properties);
        errors.Add(new FormulaError("F202", $"Unknown property .{property}" + (suggestion is null ? string.Empty : $" — did you mean .{suggestion}?"),
            v.Start, v.Length, suggestion));
        return Kind.Number;
    }

    /// <summary>The check context of one formula: the test's inputs with their reading rules, and the unit attributes.</summary>
    private static ValidationContext ContextFor(FormulaPart part, SuiteTest owner, IReadOnlyList<string> inputIds, IReadOnlyList<string> constantIds,
        IReadOnlyDictionary<string, bool> byId, IReadOnlyDictionary<string, UnitAttributeInfo> attributes, IReadOnlyDictionary<string, PageContext>? pages = null,
        ForEachKeys? forEach = null)
    {
        var readings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var input in owner.Inputs) readings[input.Id] = input.ReadingRule;
        return new ValidationContext(part, owner.Id, inputIds, constantIds, byId)
        {
            InputReadings = readings, UnitAttributes = attributes, Pages = pages ?? new Dictionary<string, PageContext>(),
            ForEach = owner.ForEach, ComponentAttributes = forEach?.For(owner.ForEach) ?? ForEachKeys.None, HybridAttributes = forEach?.Hybrid
        };
    }

    /// <summary>
    /// Checks every numeric test of a resolved suite: decimals (F211), each formula and limit, and circular
    /// references between tests (F209, listed in suite order). Checklist tests have no formulas.
    /// </summary>
    public static IReadOnlyList<FormulaProblem> ValidateTests(IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, UnitAttributeInfo>? unitAttributes = null, IReadOnlyList<SuitePage>? pages = null, ForEachKeys? forEach = null,
        IReadOnlySet<string>? only = null)
    {
        // only (TST-05): check just these tests (an edited test and its readers); every test still names the tests they read.
        bool Checked(SuiteTest t) => only is null || only.Contains(t.Id);
        var problems = new List<FormulaProblem>();
        var pageContext = PageContext.From(pages ?? Array.Empty<SuitePage>());
        var byId = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in tests) byId[t.Id] = t.IsChecklist;
        var constantIds = constants.Select(c => c.Id).ToList();
        var attributes = unitAttributes ?? new Dictionary<string, UnitAttributeInfo>(StringComparer.Ordinal);

        // A test's condition (spec §5): only {unit.…} and {const.…} (F216). Checked for every kind of test.
        foreach (var test in tests.Where(t => Checked(t) && !string.IsNullOrWhiteSpace(t.When)))
        {
            var check = Validate(test.When, ContextFor(FormulaPart.When, test, test.Inputs.Select(i => i.Id).ToList(), constantIds, byId, attributes, pageContext, forEach));
            foreach (var error in check.Errors) problems.Add(new FormulaProblem(test.Id, "when", error));
        }

        foreach (var test in tests.Where(t => Checked(t) && !string.IsNullOrWhiteSpace(t.Applies)))
        {
            var check = Validate(test.Applies,ContextFor(FormulaPart.Applies,test,test.Inputs.Select(i => i.Id).ToList(),constantIds,byId,attributes,pageContext,forEach));
            foreach (var error in check.Errors) problems.Add(new FormulaProblem(test.Id,"applies",error));
        }

        foreach (var test in tests.Where(t => Checked(t) && !t.IsChecklist))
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
            if (!test.IsInformational)
                for (var i = 0; i < (test.AuthorityLimits?.Count ?? 0); i++)
                {
                    var authority = test.AuthorityLimits![i];
                    var name = $"authorityLimits[{i.ToString(System.Globalization.CultureInfo.InvariantCulture)}]";
                    Add(test, name + ".min", FormulaPart.Min, authority.Limits.Min);
                    Add(test, name + ".max", FormulaPart.Max, authority.Limits.Max);
                    Add(test, name + ".pass", FormulaPart.Pass, authority.Limits.Pass);
                }

            void Add(SuiteTest owner, string name, FormulaPart part, string? text)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (part == FormulaPart.Formula)
                        problems.Add(new FormulaProblem(owner.Id, name, new FormulaError("F101", "The test has no formula", 0, 0)));
                    return;
                }

                var check = Validate(text, ContextFor(part, owner, inputIds, constantIds, byId, attributes, pageContext, forEach));
                foreach (var error in check.Errors) problems.Add(new FormulaProblem(owner.Id, name, error));
            }
        }

        foreach (var id in constantIds.Where(c => only is null && c is "pi" or "e").Distinct())
            problems.Add(new FormulaProblem(string.Empty, null, new FormulaError("F201", $"The constant id '{id}' is built in ({{const.{id}}}); a suite constant can't use it", 0, 0)));

        foreach (var cycle in SuiteDependencyGraph.Build(tests).Cycles.Where(c => c.Count > 2 && (only is null || c.Any(only.Contains))))
            problems.Add(new FormulaProblem(cycle[0], "formula", new FormulaError("F209", "Circular reference: " + string.Join(" → ", cycle), 0, 0)));

        return problems;
    }

    private static readonly string[] RowStatistics = { "mean","average","sd","cov","min","max","count","sum","median","range" };
    private static Kind PageItemKind(PageItemContext item, bool list) => item.Kind == PageColumn.Choice ? Kind.Text : item.IsYesNo ? Kind.Boolean : list ? Kind.List : Kind.Number;
    private static PageItemContext? PageItem(VariableExpr v, ValidationContext context)
    {
        if (v.Kind == VariableKind.Input && context.Part == FormulaPart.PageColumn && v.Property is null) return context.Table?.Columns.GetValueOrDefault(v.Name);
        if (v.Kind != VariableKind.Data) return null;
        var r = DataReference.From(v); if (!context.Pages.TryGetValue(r.Page,out var p)) return null;
        return r.Table is null ? p.Cells.GetValueOrDefault(r.Item) : p.Tables.GetValueOrDefault(r.Table)?.Columns.GetValueOrDefault(r.Item);
    }
    private static void CheckPageUses(Expr root, State state)
    {
        void Visit(Expr node, BinaryExpr? comparison = null)
        {
            if (node is VariableExpr v && PageItem(v,state.Context) is { } item)
            {
                FormulaError? error = null;
                if (item.IsYesNo) error = FormulaError.PageBooleanNotAllowed(item.Label,v.Start,v.Length);
                else if (item.Kind == PageColumn.Text || item.IsText) error = FormulaError.PageTextNotAllowed(item.Label,false,v.Start,v.Length);
                else if (item.Kind == PageColumn.Choice)
                {
                    var refData = v.Kind == VariableKind.Data ? DataReference.From(v) : null;
                    var indexed = refData is null || refData.Property is not null && !refData.Property.Contains('.');
                    if (!indexed || comparison is null || comparison.Op is not ("=" or "!=")) error = FormulaError.PageTextNotAllowed(item.Label,true,v.Start,v.Length);
                    else
                    {
                        var other = ReferenceEquals(Unwrap(comparison.Left),v) ? Unwrap(comparison.Right) : Unwrap(comparison.Left);
                        if (other is not StringExpr literal) error = FormulaError.ChoiceItemNotAllowed(item.Label,null,v.Start,v.Length,other is NumberExpr n ? n.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "another variable");
                        else if (!item.Items.Any(i => PageClipboard.Normalize(i) == PageClipboard.Normalize(literal.Value))) error = FormulaError.ChoiceItemNotAllowed(item.Label,literal.Value,v.Start,v.Length);
                    }
                }
                if (error is not null) { state.Errors.Add(error); state.InvalidPageUses.Add(v); }
                return;
            }
            switch (node)
            {
                case GroupExpr g: Visit(g.Inner,comparison); break;
                case BinaryExpr b: Visit(b.Left,b); Visit(b.Right,b); break;
                case UnaryExpr u: Visit(u.Operand); break;
                case CallExpr c: foreach (var a in c.Args) Visit(a); break;
                case BigOperatorExpr b: Visit(b.Lower); Visit(b.Upper); Visit(b.Body); break;
                case CasesExpr c: foreach (var branch in c.Branches) { Visit(branch.Value); if (branch.Condition is { } condition) Visit(condition); } break;
                case SubscriptExpr sub: Visit(sub.Base); Visit(sub.Subscript); break;
            }
        }
        Visit(root);
    }
    private static Kind CheckPageVariable(VariableExpr v, State state)
    {
        var ctx = state.Context; var r = DataReference.From(v);
        Kind Unknown(IEnumerable<string> known) { state.Errors.Add(FormulaError.UnknownPageItem(v.Raw,known,v.Start,v.Length)); return Kind.Unknown; }
        if (!ctx.Pages.TryGetValue(r.Page,out var page)) return Unknown(ctx.Pages.Keys);
        if (page.Test is { } owner && !string.Equals(owner,ctx.TestId,StringComparison.OrdinalIgnoreCase)) { state.Errors.Add(FormulaError.OwnedPage(page.Id,owner,ctx.TestId,v.Start,v.Length)); return Kind.Unknown; }
        PageItemContext? item; PageTableContext? table = null;
        if (r.Table is null)
        {
            if (!page.Cells.TryGetValue(r.Item,out item)) return Unknown(page.Cells.Keys.Concat(page.Tables.Keys));
        }
        else
        {
            if (!page.Tables.TryGetValue(r.Table,out table)) return Unknown(page.Tables.Keys);
            if (r.IsRows) { if (ctx.Part == FormulaPart.Applies) state.Errors.Add(FormulaError.AppliesVariableNotAllowed(v.Start,v.Length)); return Kind.Number; }
            if (r.IsRow)
            {
                if (ctx.Part == FormulaPart.Applies) { state.Errors.Add(FormulaError.AppliesVariableNotAllowed(v.Start,v.Length)); return Kind.Unknown; }
                if (!int.TryParse(r.Item[1..],out var row) || row < 1 || row > table.RowCount) state.Errors.Add(FormulaError.PageIndexOutOfRange(v.Raw,table.Label,table.RowCount,table.FixedRows,v.Start,v.Length));
                if (r.Property is null) return Kind.List;
                if (!RowStatistics.Contains(r.Property,StringComparer.Ordinal)) return Unknown(RowStatistics);
                return Kind.Number;
            }
            if (!table.Columns.TryGetValue(r.Item,out item)) return Unknown(table.Columns.Keys);
            if (r.Property is { } prop)
            {
                if (prop.All(char.IsAsciiDigit))
                {
                    if (!int.TryParse(prop,out var n) || n < 1 || n > table.RowCount) state.Errors.Add(FormulaError.PageIndexOutOfRange(v.Raw,table.Label,table.RowCount,table.FixedRows,v.Start,v.Length));
                    else if (table.Missing.Contains((r.Item,n))) state.Errors.Add(FormulaError.PageCellNotInRow(v.Raw,table.Label,item.Label,n,v.Start,v.Length));
                }
                else if (!state.Indexes.Contains(prop,StringComparer.Ordinal)) return Unknown(new[] { "1","rows" });
            }
        }
        if (ctx.Part == FormulaPart.Applies && item.Kind != PageColumn.Choice) { state.Errors.Add(FormulaError.AppliesVariableNotAllowed(v.Start,v.Length)); return Kind.Unknown; }
        return PageItemKind(item,table is not null && r.Property is null);
    }
    public static IReadOnlyList<FormulaProblem> ValidatePages(IReadOnlyList<SuitePage> pages, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, UnitAttributeInfo>? unitAttributes = null, IReadOnlyList<SuiteTest>? tests = null)
    {
        var problems = new List<FormulaProblem>(); var contexts = PageContext.From(pages);
        var byId = (tests ?? Array.Empty<SuiteTest>()).GroupBy(t => t.Id).ToDictionary(g => g.Key,g => g.First().IsChecklist,StringComparer.Ordinal);
        foreach (var page in pages)
        {
            void Add(string id,string? formula, PageTableContext? table)
            {
                var ctx = new ValidationContext(table is null ? FormulaPart.PageCell : FormulaPart.PageColumn,page.Test ?? "",Array.Empty<string>(),constants.Select(c => c.Id),byId)
                { Pages = contexts,Table = table,UnitAttributes = unitAttributes ?? new Dictionary<string,UnitAttributeInfo>() };
                foreach (var error in Validate(formula,ctx).Errors) problems.Add(new FormulaProblem(page.Test ?? "",id,error));
            }
            foreach (var table in page.Tables)
                foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Calculated)) Add(page.Id+"."+table.Id+"."+column.Id,column.Formula,contexts[page.Id].Tables[table.Id]);
            foreach (var cell in page.Cells.Where(c => c.Kind == PageColumn.Calculated)) Add(page.Id+"."+cell.Id,cell.Formula,null);
        }
        foreach (var cycle in SuiteDependencyGraph.Build(tests ?? Array.Empty<SuiteTest>(),pages).PageGraph!.Cycles)
            problems.Add(new FormulaProblem("",cycle[0],new FormulaError("F209","Circular reference: "+string.Join(" → ",cycle),0,0)));
        return problems;
    }
}
