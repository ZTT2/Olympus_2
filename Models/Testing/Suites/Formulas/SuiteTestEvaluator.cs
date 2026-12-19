using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// One evaluated test: today's <see cref="TestEvaluation"/> plus what the formula engine adds (spec §4.4, §4.8).
/// </summary>
public sealed class SuiteTestResult
{
    public SuiteTestResult(string testId, string testName, TestEvaluation evaluation, double? storedValue, double? compareValue,
        double? limitMin, double? limitMax, FormulaError? error)
    {
        TestId = testId;
        TestName = testName;
        Evaluation = evaluation;
        StoredValue = storedValue;
        CompareValue = compareValue;
        LimitMin = limitMin;
        LimitMax = limitMax;
        Error = error;
    }

    public string TestId { get; }
    public string TestName { get; }

    /// <summary>Value is the raw formula result (as <see cref="TestEvaluator"/> returns it), status and detail.</summary>
    public TestEvaluation Evaluation { get; }

    /// <summary>The stored value <c>s</c>: the result rounded to decimals + 2, for <c>TestResults.ResultValue</c>; what other tests see.</summary>
    public double? StoredValue { get; }

    /// <summary>The compared value <c>c</c>: the result rounded to the test's decimals.</summary>
    public double? CompareValue { get; }

    /// <summary>The evaluated limits, stored with the result (<c>null</c> for a <c>pass</c> test or an open limit).</summary>
    public double? LimitMin { get; }

    public double? LimitMax { get; }

    /// <summary>True when <see cref="LimitMin"/> is a strict bound (the suite's <c>minExclusive</c>).</summary>
    public bool LimitMinExclusive { get; init; }

    /// <summary>True when <see cref="LimitMax"/> is a strict bound (the suite's <c>maxExclusive</c>).</summary>
    public bool LimitMaxExclusive { get; init; }

    /// <summary>The problem that made the test Incomplete (E3xx, or F1xx for a formula that doesn't parse), or null.</summary>
    public FormulaError? Error { get; }

    /// <summary>
    /// For a test that is Not performed only because a test it needs was not performed (E307): the name of the test the
    /// physicist marked, the original source and not just the direct parent. Null for every other test.
    /// </summary>
    public string? PropagatedFrom { get; init; }

    /// <summary>True when the live applies condition made this test Not performed.</summary>
    public bool NotApplicable { get; init; }

    /// <summary>The unit feature the test needs and the unit lacks, as a reason ("no dual focal spot"); null when none (Q11).</summary>
    public string? MissingFeature { get; init; }

    /// <summary>The applies condition's reason or notice; null when none.</summary>
    public string? Notice { get; internal set; }

    /// <summary>
    /// True when the physicist marked the test as not performed. False for a test that is Not performed only
    /// because a test it needs was not performed (board decision, spec §4.8; see <see cref="PropagatedFrom"/>).
    /// </summary>
    public bool MarkedNotPerformed => Evaluation.Status == TestStatus.NotPerformed && PropagatedFrom is null && !NotApplicable;
}

/// <summary>
/// Works out a suite test's result from the readings entered, like <see cref="TestEvaluator"/> does for a legacy
/// protocol, but from the test's formula and limits (spec §4.4). Pure and total.
/// </summary>
public static class SuiteTestEvaluator
{
    private const int MaxDecimals = 6;

    /// <summary>
    /// Evaluates one test. <paramref name="values"/> holds readings by input id (and <c>id:target</c> for a changed
    /// target, or a checklist answer), and <c>id#n</c> for reading n of a multi-reading input. <paramref name="others"/> holds the
    /// results of the other tests of the session. <paramref name="unit"/> holds the unit attributes of the unit under test
    /// (<c>{unit.key}</c>). <paramref name="leftOut"/> holds the ids of the tests a condition left out of this unit's resolved
    /// suite; a test that reads one is Not performed with E311. <paramref name="rules"/> are the test session's formula rules (WP-69).
    /// </summary>
    public static SuiteTestResult Evaluate(SuiteTest test, IReadOnlyDictionary<string, string?> values, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, SuiteTestResult>? others = null, bool notPerformed = false,
        IReadOnlyDictionary<string, UnitAttributeValue>? unit = null, IReadOnlyCollection<string>? leftOut = null, IReadOnlyDictionary<string, PageSlots>? pages = null,
        bool evaluatePages = true, FormulaRuleSet rules = FormulaRuleSets.Newest)
    {
        if (pages is not null && !notPerformed && evaluatePages) PageEvaluator.Evaluate(pages,new[] { test },constants,unit,rules);
        return EvaluateCore(test,values,constants,others,notPerformed,unit,leftOut,pages,rules);
    }
    private static SuiteTestResult EvaluateCore(SuiteTest test,IReadOnlyDictionary<string,string?> values,IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string,SuiteTestResult>? others,bool notPerformed,IReadOnlyDictionary<string,UnitAttributeValue>? unit,
        IReadOnlyCollection<string>? leftOut,IReadOnlyDictionary<string,PageSlots>? pages,FormulaRuleSet rules)
    {
        // The one row of a for-each test on a unit with none of that kind fitted (ForEachExpander).
        if (test.ComponentKey == string.Empty && ForEachKinds.IsKnown(test.ForEach))
            return new SuiteTestResult(test.Id,test.Name,new TestEvaluation(null,TestStatus.NotPerformed,ForEachKinds.NoneFittedText(test.ForEach!) + "."),null,null,null,null,null)
                { NotApplicable = true,Notice = ForEachKinds.NoneFittedText(test.ForEach!) + "." };
        // Q11: the unit lacks what this test needs.
        if (UnitFeatures.ReasonFor(test.Id, unit) is { } missing)
            return new SuiteTestResult(test.Id,test.Name,new TestEvaluation(null,TestStatus.NotPerformed,$"Not applicable: {missing}."),null,null,null,null,null)
                { NotApplicable = true,MissingFeature = missing };
        if (notPerformed) return Make(test,null,TestStatus.NotPerformed,"Marked as not performed.");
        string? notice = null;
        if (!string.IsNullOrWhiteSpace(test.Applies))
        {
            var scope = new FormulaScope { Rules = rules };
            scope.AddConstants(constants, lastWins: rules == FormulaRuleSet.Original);   // A07-09: the original rules let the last one win here
            scope.AddUnitValues(unit,test.ComponentKey);
            if (pages is not null) foreach (var p in pages) scope.Pages[p.Key] = p.Value;
            var applies = FormulaEvaluator.Evaluate(test.Applies,scope);
            if (applies.Value is { IsBoolean: true, Boolean: false })
            {
                var label = "Condition"; var text = "false";
                Expr Cause(Expr expr)
                {
                    if (expr is GroupExpr group) return Cause(group.Inner);
                    if (expr is BinaryExpr { Op: "and" } and)
                    {
                        var left = FormulaEvaluator.Evaluate(and.Left,scope);
                        return left.Value is { IsBoolean: true,Boolean: false } ? Cause(and.Left) : Cause(and.Right);
                    }
                    if (expr is BinaryExpr { Op: "or" } or) return Cause(or.Left);
                    return expr;
                }
                if (FormulaParser.Parse(test.Applies).Root is { } root)
                    foreach (var reference in FormulaWalker.DataReferences(Cause(root)))
                        if (reference.Table is not null && pages?.GetValueOrDefault(reference.Page)?.Tables.GetValueOrDefault(reference.Table) is { } table)
                        {
                            label = table.Definition.Columns.FirstOrDefault(c => c.Id == reference.Item)?.Label ?? reference.Item;
                            if (int.TryParse(reference.Property,out var row)) text = table.Cell(reference.Item,row).Text ?? "";
                            break;
                        }
                var error = FormulaError.NotApplicable(label,text,0,test.Applies.Length);
                return new SuiteTestResult(test.Id,test.Name,new TestEvaluation(null,TestStatus.NotPerformed,error.Message),null,null,null,null,error) { NotApplicable = true,Notice = error.Message };
            }
            if (applies.Error is not null || applies.Value is not { IsBoolean: true })
            {
                var error = applies.Error;
                if (error?.Code == "E319")
                {
                    var match = System.Text.RegularExpressions.Regex.Match(error.Message,"\"([^\"]+)\"");
                    notice = $"'{test.Name}' applies because \"{(match.Success ? match.Groups[1].Value : "Choice")}\" isn't chosen yet.";
                }
                else notice = $"'{test.Name}' applies because its applies condition could not be evaluated: {error?.Message ?? "it is not a true or false formula"}.";
            }
        }
        var result = test.IsChecklist ? Checklist(test,values) : Numeric(test,values,constants,others,unit,leftOut,pages,rules);
        result.Notice = notice; return result;
    }

    /// <summary>
    /// Evaluates every test of a resolved suite in dependency order (spec §4.8) and returns the results in suite
    /// order. A test that reads a test which has no result is Incomplete (E306); a test that reads a test that is
    /// Not performed, marked or itself propagated, is Not performed too with E307 naming the marked test (board decision).
    /// </summary>
    /// <param name="valuesByTest">The entered values of each test by test id; a missing test has none.</param>
    /// <param name="notPerformed">Ids of the tests the physicist marked as not performed.</param>
    /// <param name="unit">The unit attributes of the unit under test, by key.</param>
    /// <param name="leftOut">Ids of the tests a condition left out of this unit's resolved suite (they are not in <paramref name="tests"/>).</param>
    /// <param name="rules">The test session's formula rules (WP-69).</param>
    public static IReadOnlyList<SuiteTestResult> EvaluateSuite(IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> valuesByTest, ISet<string>? notPerformed = null,
        IReadOnlyDictionary<string, UnitAttributeValue>? unit = null, IReadOnlyCollection<string>? leftOut = null, IReadOnlyDictionary<string, PageSlots>? pages = null,
        FormulaRuleSet rules = FormulaRuleSets.Newest)
    {
        if (pages is not null) PageEvaluator.Evaluate(pages,tests,constants,unit,rules);
        var graph = SuiteDependencyGraph.Build(tests);
        var byId = new Dictionary<string, SuiteTest>(StringComparer.Ordinal);
        foreach (var t in tests) byId.TryAdd(t.Id, t);
        var empty = new Dictionary<string, string?>();
        var results = new Dictionary<string, SuiteTestResult>(StringComparer.Ordinal);

        foreach (var id in graph.Order)
        {
            var test = byId[id];
            var values = valuesByTest.TryGetValue(id, out var v) ? v : empty;
            results[id] = EvaluateCore(test, values, constants, results, notPerformed?.Contains(id) == true, unit, leftOut, pages, rules);
        }

        foreach (var id in graph.Unordered)
        {
            var test = byId[id];
            if (notPerformed?.Contains(id) == true)
            {
                results[id] = Make(test, null, TestStatus.NotPerformed, "Marked as not performed.");
                continue;
            }

            var message = graph.CyclicTests.Contains(id)
                ? "Circular reference: " + string.Join(" → ", graph.Cycles.First(c => c.Contains(id, StringComparer.Ordinal)))
                : "Needs the result of a test that is part of a circular reference";
            var error = new FormulaError("E306", message, 0, 0);
            results[id] = Make(test, null, TestStatus.Incomplete, message, error);
        }

        return tests.Select(t => results[t.Id]).ToList();
    }

    private static SuiteTestResult Make(SuiteTest test, double? value, string status, string detail, FormulaError? error = null,
        double? stored = null, double? compared = null, double? min = null, double? max = null) =>
        new(test.Id, test.Name, new TestEvaluation(value, status, detail), stored, compared, min, max, error)
        {
            LimitMinExclusive = min is not null && test.Limits?.MinExclusive == true,
            LimitMaxExclusive = max is not null && test.Limits?.MaxExclusive == true
        };

    private static SuiteTestResult Checklist(SuiteTest test, IReadOnlyDictionary<string, string?> values)
    {
        var answers = test.Inputs.Select(i => values.TryGetValue(i.Id, out var v) ? v : null).ToList();
        var failed = answers.Count(a => a == TestStatus.ItemFail);
        var unanswered = answers.Count(string.IsNullOrWhiteSpace);
        if (failed > 0) return Make(test, null, TestStatus.Fail, $"{failed} of {answers.Count} items failed.");
        if (unanswered > 0) return Make(test, null, TestStatus.Incomplete, $"{unanswered} of {answers.Count} items not checked yet.");
        return Make(test, null, TestStatus.Pass, "All items pass.");
    }

    private static SuiteTestResult Incomplete(SuiteTest test, FormulaError error) =>
        Make(test, null, TestStatus.Incomplete, error.Message, error);

    /// <summary>The test reads a test that is Not performed, so it is Not performed too; the E307 message names the marked test.</summary>
    private static SuiteTestResult Propagated(SuiteTest test, FormulaError error) =>
        new(test.Id, test.Name, new TestEvaluation(null, TestStatus.NotPerformed, error.Message), null, null, null, null, error)
            { PropagatedFrom = error.NotPerformedSource ?? test.Name };

    private static SuiteTestResult Numeric(SuiteTest test, IReadOnlyDictionary<string, string?> values, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, SuiteTestResult>? others, IReadOnlyDictionary<string, UnitAttributeValue>? unit,
        IReadOnlyCollection<string>? leftOut, IReadOnlyDictionary<string,PageSlots>? pages, FormulaRuleSet rules)
    {
        var (scope, missing, firstMissingText) = ScopeFor(test, values, constants, others, unit, leftOut, pages, rules);
        return NumericIn(test, scope, missing, firstMissingText);
    }

    /// <summary>
    /// The scope a numeric test's formula and limits are evaluated in: its readings, the unit attributes, the suite constants and the other
    /// tests' results; with the count of inputs still missing a reading and the first one's text. Also used by <see cref="FormulaTrace"/>.
    /// </summary>
    internal static (FormulaScope Scope, int Missing, string? FirstMissingText) ScopeFor(SuiteTest test, IReadOnlyDictionary<string, string?> values,
        IReadOnlyList<SuiteConstant> constants, IReadOnlyDictionary<string, SuiteTestResult>? others, IReadOnlyDictionary<string, UnitAttributeValue>? unit,
        IReadOnlyCollection<string>? leftOut, IReadOnlyDictionary<string, PageSlots>? pages, FormulaRuleSet rules)
    {
        var scope = new FormulaScope { Rules = rules };
        if (pages is not null) foreach (var page in pages) scope.Pages[page.Key] = page.Value;
        var missing = 0;
        string? firstMissingText = null;
        foreach (var input in test.Inputs)
        {
            var texts = ReadingKeys.ReadList(input, values);
            var parsed = new List<double?>(texts.Count);
            foreach (var text in texts) parsed.Add(TestFormat.TryParse(text, out var measured) ? measured : null);
            double? target = values.TryGetValue(TestEvaluator.TargetKey(input.Id), out var targetText) && TestFormat.TryParse(targetText, out var parsedTarget)
                ? parsedTarget
                : input.Nominal;
            var slot = input.IsMultiReading
                ? new InputSlot(input.Id, input.Label, parsed, target, input.ReadingRule)
                : new InputSlot(input.Id, input.Label, parsed[0], target);
            scope.Inputs.TryAdd(input.Id, slot);

            // An input is missing when it has no readings (an "n" input with none entered) or any reading is empty:
            // a hole below the highest reading of an "n" input, or a fixed-count input with fewer readings than its count.
            var hole = parsed.FindIndex(p => p is null);
            if (parsed.Count == 0 || hole >= 0)
            {
                missing++;
                firstMissingText ??= input.IsMultiReading && hole >= 0
                    ? $"Reading \"{input.Label}\" {hole + 1} is empty"
                    : $"Reading \"{input.Label}\" is empty";
            }
        }

        scope.AddUnitValues(unit, test.ComponentKey);

        scope.AddConstants(constants);
        if (others is not null)
        {
            foreach (var (id, other) in others)
            {
                var state = other.Evaluation.Status switch
                {
                    TestStatus.Pass or TestStatus.Fail or TestStatus.Recorded when other.StoredValue is not null => OutcomeState.Value,
                    TestStatus.NotPerformed when other.Error?.Code == "E311" => OutcomeState.LeftOut,
                    TestStatus.NotPerformed => OutcomeState.NotPerformed,
                    _ => OutcomeState.Incomplete
                };
                scope.Tests[id] = new TestOutcome(other.PropagatedFrom ?? other.TestName, state, other.StoredValue);
            }
        }

        if (leftOut is not null)
        {
            foreach (var id in leftOut) scope.Tests[id] = new TestOutcome(id, OutcomeState.LeftOut, null);
        }
        return (scope, missing, firstMissingText);
    }

    /// <summary>The numeric part of <see cref="EvaluateCore"/>, after the scope is built.</summary>
    private static SuiteTestResult NumericIn(SuiteTest test, FormulaScope scope, int missing, string? firstMissingText)
    {
        SuiteTestResult Stop(FormulaError error) => error.IsNotPerformed ? Propagated(test, error) : Incomplete(test, error);

        var formula = FormulaParser.Parse(test.Formula);

        // A test that reads a test which is Not performed is Not performed too, whatever its own readings are (board decision 2026-11-08).
        var readTests = new List<string>();
        if (formula.Root is not null) readTests.AddRange(FormulaWalker.TestIds(formula.Root));
        foreach (var limit in new[] { test.Limits?.Pass, test.Limits?.Min, test.Limits?.Max })
        {
            if (string.IsNullOrWhiteSpace(limit)) continue;
            var parsed = FormulaParser.Parse(limit);
            if (parsed.Root is not null) readTests.AddRange(FormulaWalker.TestIds(parsed.Root));
        }

        foreach (var id in readTests)
        {
            if (!scope.Tests.TryGetValue(id, out var outcome)) continue;
            if (outcome.State == OutcomeState.NotPerformed) return Propagated(test, FormulaError.NotPerformed(outcome, 0, 0));
            if (outcome.State == OutcomeState.LeftOut) return Propagated(test, FormulaError.LeftOut(outcome, 0, 0));
        }

        if (missing > 0)
        {
            var detail = missing == test.Inputs.Count ? "No readings entered yet." : $"{missing} of {test.Inputs.Count} readings still to enter.";
            return Make(test, null, TestStatus.Incomplete, detail,
                new FormulaError("E301", firstMissingText!, 0, 0));
        }

        if (formula.Root is null)
            return Incomplete(test, formula.Errors.Count > 0 ? formula.Errors[0] : new FormulaError("F101", "The test has no formula", 0, 0));

        var evaluated = FormulaEvaluator.Evaluate(formula.Root, scope);
        if (evaluated.Error is not null) return Stop(evaluated.Error);
        if (evaluated.Number is not { } raw)
            return Incomplete(test, new FormulaError("E300", "The formula must give a number", formula.Root.Start, formula.Root.Length));

        if (!double.IsFinite(raw))
            return Incomplete(test, new FormulaError("E305", "Result is not a finite number", formula.Root.Start, formula.Root.Length));

        var decimals = Math.Clamp(test.Decimals, 0, MaxDecimals);
        var compared = Math.Round(raw, decimals, MidpointRounding.ToEven);
        var stored = Math.Round(raw, Math.Clamp(decimals + 2, 0, MaxDecimals + 2), MidpointRounding.ToEven);
        scope.Result = compared;

        var detailText = string.Empty;
        var root = formula.Root;
        while (root is GroupExpr group) root = group.Inner;
        if (root is CallExpr { Name: "worst", Args.Count: > 1 } worst && evaluated.WorstIndex is { } winner)
        {
            var used = FormulaWalker.InputIds(worst.Args[winner]);
            if (used.Count == 1 && scope.Inputs.TryGetValue(used[0], out var slot)) detailText = $"Worst: {slot.Label}";
        }

        if (test.IsInformational)
            return Make(test, raw, TestStatus.Recorded, detailText, null, stored, compared);

        var limits = EvaluateLimits(test, scope, compared);
        if (limits.Error is not null) return Stop(limits.Error);
        return Make(test, raw, limits.Passed == true ? TestStatus.Pass : TestStatus.Fail, detailText, null, stored, compared, limits.Min, limits.Max);
    }

    /// <summary>
    /// Judges <paramref name="compared"/> (the result rounded to the test's decimals, already set as <c>scope.Result</c>) against the test's
    /// limits in <paramref name="scope"/>: the pass condition, else the minimum and maximum. Passed is null when a limit cannot be worked
    /// out (<see cref="LimitVerdict.Error"/> says why). Shared by the evaluation and the limit replay (B4.07).
    /// </summary>
    internal static LimitVerdict EvaluateLimits(SuiteTest test, FormulaScope scope, double compared)
    {
        double? limitMin = null;
        double? limitMax = null;
        if (!string.IsNullOrWhiteSpace(test.Limits?.Pass))
        {
            var pass = FormulaEvaluator.Evaluate(test.Limits!.Pass, scope);
            if (pass.Error is not null) return new LimitVerdict(null, null, null, pass.Error);
            if (pass.Value is not { IsBoolean: true } flag)
                return new LimitVerdict(null, null, null, new FormulaError("E300", "pass must be a true/false formula", 0, 0));
            return new LimitVerdict(flag.Boolean, null, null, null);
        }

        if (!string.IsNullOrWhiteSpace(test.Limits?.Min))
        {
            var min = FormulaEvaluator.Evaluate(test.Limits!.Min, scope);
            if (min.Error is not null) return new LimitVerdict(null, null, null, min.Error);
            if (min.Number is not { } minValue)
                return new LimitVerdict(null, null, null, new FormulaError("E300", "min must be a number", 0, 0));
            if (!double.IsFinite(minValue))
                return new LimitVerdict(null, null, null, new FormulaError("E305", "min is not a finite number", 0, 0));
            limitMin = minValue;
        }

        if (!string.IsNullOrWhiteSpace(test.Limits?.Max))
        {
            var max = FormulaEvaluator.Evaluate(test.Limits!.Max, scope);
            if (max.Error is not null) return new LimitVerdict(null, null, null, max.Error);
            if (max.Number is not { } maxValue)
                return new LimitVerdict(null, null, null, new FormulaError("E300", "max must be a number", 0, 0));
            if (!double.IsFinite(maxValue))
                return new LimitVerdict(null, null, null, new FormulaError("E305", "max is not a finite number", 0, 0));
            limitMax = maxValue;
        }

        var passed = TestFormat.WithinLimits(compared, limitMin, limitMax, test.Limits?.MinExclusive == true, test.Limits?.MaxExclusive == true);
        return new LimitVerdict(passed, limitMin, limitMax, null);
    }
}

/// <summary>A result judged against a test's limits: passed (null when the limits could not be worked out), the evaluated limits and the problem.</summary>
internal readonly record struct LimitVerdict(bool? Passed, double? Min, double? Max, FormulaError? Error);
