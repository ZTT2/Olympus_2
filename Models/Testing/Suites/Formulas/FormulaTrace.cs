using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>One value a formula read: the reference as written (<c>{kv80.average}</c>), what it names, and its value.</summary>
public sealed record TraceValue(string Reference, string Name, string Value);

/// <summary>One step of a formula trace (SUI.07): a sub-expression as written and its value.</summary>
public sealed record TraceStep(string Expression, string Value)
{
    /// <summary>"mean({r}) = 100.4".</summary>
    public string Text => $"{Expression} = {Value}";
}

/// <summary>
/// How a result was reached (shared block 22, TST.09): the formula as written and with the numbers put in, each value it read, the
/// result before and after rounding, the limits as written and as worked out, the verdict in words, the margin to the nearer limit and
/// the source of the limit (the suite test's Reference). Built by <see cref="FormulaTrace.Explain"/>; the testing dialog shows it in the
/// card's Why popover and Test Suites can show it beside a test.
/// </summary>
public sealed record FormulaExplanation
{
    public required string TestName { get; init; }

    /// <summary>The formula as written, or empty for a checklist.</summary>
    public string Formula { get; init; } = string.Empty;

    /// <summary>The formula with each reference replaced by its value ("(12.1 + 12.3) / 2").</summary>
    public string WithNumbers { get; init; } = string.Empty;

    public IReadOnlyList<TraceValue> Values { get; init; } = [];

    /// <summary>"12.2 mGy (12.2 before rounding to 1 decimal)", or empty without a result.</summary>
    public string Result { get; init; } = string.Empty;

    /// <summary>"Limits: 10 to 14 mGy" / "Pass when: {result} <= {const.max}" with the worked-out values, or empty.</summary>
    public string Limits { get; init; } = string.Empty;

    /// <summary>"Pass: 12.2 is between 10 and 14." / "Fail: 15.1 is above the maximum 14." / why there is no result.</summary>
    public required string Verdict { get; init; }

    /// <summary>"Margin 45 % of the limit", or empty.</summary>
    public string Margin { get; init; } = string.Empty;

    /// <summary>Each sub-expression of the formula with its value, innermost first (SUI.07); empty for a checklist.</summary>
    public IReadOnlyList<TraceStep> Steps { get; init; } = [];

    /// <summary>The source of the limit (the suite test's Reference: a state rule, an AAPM report), or empty.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>The whole explanation as plain text (one line per part), for copying into a note or a client answer.</summary>
    public string Text
    {
        get
        {
            var b = new StringBuilder();
            void Line(string label, string text) { if (!string.IsNullOrWhiteSpace(text)) b.AppendLine($"{label}{text}"); }
            Line("Formula: ", Formula);
            Line("With your numbers: ", WithNumbers);
            foreach (var v in Values) Line($"{v.Name}: ", v.Value);
            Line("Result: ", Result);
            Line(string.Empty, Limits);
            Line(string.Empty, Verdict);
            Line(string.Empty, Margin);
            Line("Source: ", Source);
            return b.ToString().TrimEnd();
        }
    }
}

/// <summary>
/// The evaluation trace of a suite test (shared block 22): explains a <see cref="SuiteTestResult"/> by evaluating each reference of the
/// formula and limits on its own in the same scope <see cref="SuiteTestEvaluator"/> used. Pure: no database, no UI.
/// </summary>
public static class FormulaTrace
{
    /// <summary>Explains how <paramref name="result"/> (the evaluation of <paramref name="test"/> with these values) was reached.</summary>
    public static FormulaExplanation Explain(SuiteTest test, SuiteTestResult result, IReadOnlyDictionary<string, string?> values,
        IReadOnlyList<SuiteConstant> constants, IReadOnlyDictionary<string, SuiteTestResult>? others = null,
        IReadOnlyDictionary<string, UnitAttributeValue>? unit = null, IReadOnlyDictionary<string, PageSlots>? pages = null,
        FormulaRuleSet rules = FormulaRuleSets.Newest, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var status = result.Evaluation.Status;
        var source = test.Reference?.Trim() ?? string.Empty;
        if (test.IsChecklist)
            return new FormulaExplanation
            {
                TestName = test.Name, Source = source,
                Verdict = $"{StatusWord(status)}: {Fallback(result.Evaluation.Detail, "a checklist passes when every item is answered as expected")}."
            };

        var (scope, _, _) = SuiteTestEvaluator.ScopeFor(test, values, constants, others, unit, null, pages, rules);
        var traced = new List<TraceValue>();
        var withNumbers = Substitute(test.Formula, scope, test, traced, culture);
        var unitText = string.IsNullOrWhiteSpace(test.ResultUnit) ? string.Empty : " " + test.ResultUnit.Trim();

        var resultText = string.Empty;
        if (result.Evaluation.Value is { } raw)
        {
            var compared = result.CompareValue ?? raw;
            resultText = $"{Number(compared, culture)}{unitText}";
            if (Math.Abs(compared - raw) > 1e-12) resultText += $" ({Number(raw, culture)} before rounding to {test.Decimals.Plural("decimal")})";
            scope.Result = compared;
        }

        var limits = LimitsText(test, result, scope, traced, culture, unitText);
        return new FormulaExplanation
        {
            TestName = test.Name,
            Formula = test.Formula?.Trim() ?? string.Empty,
            WithNumbers = withNumbers,
            Values = traced.DistinctBy(t => t.Reference).ToList(),
            Steps = Steps(test.Formula, scope, culture),
            Result = resultText,
            Limits = limits,
            Verdict = Verdict(test, result, culture, unitText),
            Margin = status is TestStatus.Pass or TestStatus.Fail ? ResultMargin.Text(result.CompareValue ?? result.Evaluation.Value, result.LimitMin, result.LimitMax) : string.Empty,
            Source = source
        };
    }

    /// <summary>
    /// The sub-expressions of <paramref name="formula"/> with their values, innermost first (SUI.07): each operation, function call and
    /// sum or product as written, worked out on its own in <paramref name="scope"/>. A part that cannot be worked out on its own (one that
    /// reads a sum's index) is left out; plain numbers, references and brackets are not steps. Empty for a blank or unreadable formula.
    /// </summary>
    public static IReadOnlyList<TraceStep> Steps(string? formula, FormulaScope scope, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (string.IsNullOrWhiteSpace(formula)) return [];
        var parsed = FormulaParser.Parse(formula);
        if (parsed.Root is null) return [];
        var nodes = new List<Expr>();
        FormulaWalker.Walk(parsed.Root, e => { if (e is BinaryExpr or UnaryExpr or CallExpr or BigOperatorExpr) nodes.Add(e); });
        var steps = new List<TraceStep>();
        foreach (var node in nodes.OrderBy(n => n.Start + n.Length).ThenBy(n => n.Length))
        {
            if (node.Start < 0 || node.Start + node.Length > formula.Length) continue;
            var evaluated = FormulaEvaluator.Evaluate(node, scope);
            if (evaluated.Error is not null || evaluated.Value is not { } value) continue;
            steps.Add(new TraceStep(formula.Substring(node.Start, node.Length).Trim(), Show(value, culture)));
        }
        return steps.DistinctBy(s => s.Expression).ToList();
    }

    /// <summary>The formula text with each <c>{reference}</c> replaced by its value (a list in brackets); references that fail stay as written.</summary>
    private static string Substitute(string? formula, FormulaScope scope, SuiteTest test, List<TraceValue> traced, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(formula)) return string.Empty;
        var parsed = FormulaParser.Parse(formula);
        if (parsed.Root is null) return formula.Trim();
        var references = new List<VariableExpr>();
        FormulaWalker.Walk(parsed.Root, e => { if (e is VariableExpr v) references.Add(v); });
        var b = new StringBuilder(formula);
        foreach (var reference in references.OrderByDescending(r => r.Start))
        {
            var text = formula.Substring(reference.Start, reference.Length);
            var evaluated = FormulaEvaluator.Evaluate(text, scope);
            if (evaluated.Error is not null || evaluated.Value is not { } value) continue;
            var shown = Show(value, culture);
            traced.Add(new TraceValue(text, NameOf(reference, test), shown));
            b.Remove(reference.Start, reference.Length).Insert(reference.Start, shown);
        }
        traced.Reverse();
        return b.ToString().Trim();
    }

    private static string LimitsText(SuiteTest test, SuiteTestResult result, FormulaScope scope, List<TraceValue> traced, CultureInfo culture, string unitText)
    {
        if (test.IsInformational) return "No limits: the result is recorded only.";
        if (!string.IsNullOrWhiteSpace(test.Limits?.Pass))
        {
            var passed = Substitute(test.Limits!.Pass, scope, test, traced, culture);
            return $"Pass when: {test.Limits.Pass!.Trim()}" + (passed != test.Limits.Pass.Trim() ? $" → {passed}" : string.Empty);
        }
        var (min, max) = (result.LimitMin, result.LimitMax);
        if (min is null && max is null) return string.Empty;
        var minSign = test.Limits?.MinExclusive == true ? ">" : "≥";
        var maxSign = test.Limits?.MaxExclusive == true ? "<" : "≤";
        var range = (min, max) switch
        {
            ({ } lo, { } hi) => $"{Number(lo, culture)} to {Number(hi, culture)}{unitText}",
            ({ } lo, null) => $"{minSign} {Number(lo, culture)}{unitText}",
            (null, { } hi) => $"{maxSign} {Number(hi, culture)}{unitText}",
            _ => string.Empty
        };
        var written = new[] { test.Limits?.Min, test.Limits?.Max }
            .Where(l => !string.IsNullOrWhiteSpace(l) && !double.TryParse(l, NumberStyles.Float, CultureInfo.InvariantCulture, out _)).ToList();
        if (written.Count > 0)
        {
            foreach (var l in written) Substitute(l, scope, test, traced, culture);
            range += $" (from {string.Join(" and ", written.Select(l => l!.Trim()))})";
        }
        return $"Limits: {range}";
    }

    private static string Verdict(SuiteTest test, SuiteTestResult result, CultureInfo culture, string unitText)
    {
        var e = result.Evaluation;
        var value = result.CompareValue ?? e.Value;
        switch (e.Status)
        {
            case TestStatus.Recorded:
                return $"Recorded: {Number(value, culture)}{unitText}, with no limits to pass or fail.";
            case TestStatus.Incomplete or TestStatus.NotPerformed:
                return $"{StatusWord(e.Status)}: {Fallback(result.Error?.Message ?? e.Detail, "no result yet")}.";
        }
        if (!string.IsNullOrWhiteSpace(test.Limits?.Pass))
            return $"{StatusWord(e.Status)}: the pass condition is {(e.Status == TestStatus.Pass ? "true" : "false")} for {Number(value, culture)}{unitText}.";
        var v = Number(value, culture);
        var (min, max) = (result.LimitMin, result.LimitMax);
        if (e.Status == TestStatus.Pass)
            return (min, max) switch
            {
                ({ } lo, { } hi) => $"Pass: {v} is between {Number(lo, culture)} and {Number(hi, culture)}.",
                ({ } lo, null) => $"Pass: {v} is at least {Number(lo, culture)}.",
                (null, { } hi) => $"Pass: {v} is at most {Number(hi, culture)}.",
                _ => $"Pass: {v}."
            };
        if (max is { } top && value > top) return $"Fail: {v} is above the maximum {Number(top, culture)}.";
        if (min is { } bottom && value < bottom) return $"Fail: {v} is below the minimum {Number(bottom, culture)}.";
        return $"Fail: {v} is on an excluded limit.";
    }

    private static string NameOf(VariableExpr reference, SuiteTest test)
    {
        switch (reference.Kind)
        {
            case VariableKind.Input when test.Inputs.FirstOrDefault(i => i.Id == reference.Name) is { } input:
                var label = string.IsNullOrWhiteSpace(input.Label) ? input.Id : input.Label;
                return reference.Property is { Length: > 0 } property ? $"{label} ({property})" : label;
            case VariableKind.Const:
                return $"Constant {reference.Name}";
            case VariableKind.Result:
                return "Result";
            case VariableKind.Test:
                return $"Test {reference.Name}";
            default:
                return reference.Raw;
        }
    }

    private static string Show(FormulaValue value, CultureInfo culture) =>
        value.IsList ? "[" + string.Join(", ", value.List.Select(n => Number(n, culture))) + "]"
        : value.IsBoolean ? (value.Boolean ? "true" : "false")
        : value.IsText ? $"\"{value.Text}\""
        : Number(value.Number, culture);

    private static string Number(double? value, CultureInfo culture) => value is { } v ? v.ToString("0.######", culture) : "—";

    private static string StatusWord(string status) => status switch
    {
        TestStatus.Pass => "Pass",
        TestStatus.Fail => "Fail",
        TestStatus.Recorded => "Recorded",
        TestStatus.NotPerformed => "Not performed",
        _ => "Incomplete"
    };

    private static string Fallback(string? text, string fallback) => string.IsNullOrWhiteSpace(text) ? fallback : text.Trim().TrimEnd('.');
}
