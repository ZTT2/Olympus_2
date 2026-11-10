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

    /// <summary>The problem that made the test Incomplete (E3xx, or F1xx for a formula that doesn't parse), or null.</summary>
    public FormulaError? Error { get; }

    /// <summary>
    /// For a test that is Not performed only because a test it needs was not performed (E307): the name of the test the
    /// physicist marked, the original source and not just the direct parent. Null for every other test.
    /// </summary>
    public string? PropagatedFrom { get; init; }

    /// <summary>
    /// True when the physicist marked the test as not performed. False for a test that is Not performed only
    /// because a test it needs was not performed (board decision, spec §4.8; see <see cref="PropagatedFrom"/>).
    /// </summary>
    public bool MarkedNotPerformed => Evaluation.Status == TestStatus.NotPerformed && PropagatedFrom is null;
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
    /// target, or a checklist answer). <paramref name="others"/> holds the results of the other tests of the session.
    /// </summary>
    public static SuiteTestResult Evaluate(SuiteTest test, IReadOnlyDictionary<string, string?> values, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, SuiteTestResult>? others = null, bool notPerformed = false)
    {
        if (notPerformed)
            return Make(test, null, TestStatus.NotPerformed, "Marked as not performed.");
        return test.IsChecklist ? Checklist(test, values) : Numeric(test, values, constants, others);
    }

    /// <summary>
    /// Evaluates every test of a resolved suite in dependency order (spec §4.8) and returns the results in suite
    /// order. A test that reads a test which has no result is Incomplete (E306); a test that reads a test that is
    /// Not performed, marked or itself propagated, is Not performed too with E307 naming the marked test (board decision).
    /// </summary>
    /// <param name="valuesByTest">The entered values of each test by test id; a missing test has none.</param>
    /// <param name="notPerformed">Ids of the tests the physicist marked as not performed.</param>
    public static IReadOnlyList<SuiteTestResult> EvaluateSuite(IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuiteConstant> constants,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> valuesByTest, ISet<string>? notPerformed = null)
    {
        var graph = SuiteDependencyGraph.Build(tests);
        var byId = new Dictionary<string, SuiteTest>(StringComparer.Ordinal);
        foreach (var t in tests) byId.TryAdd(t.Id, t);
        var empty = new Dictionary<string, string?>();
        var results = new Dictionary<string, SuiteTestResult>(StringComparer.Ordinal);

        foreach (var id in graph.Order)
        {
            var test = byId[id];
            var values = valuesByTest.TryGetValue(id, out var v) ? v : empty;
            results[id] = Evaluate(test, values, constants, results, notPerformed?.Contains(id) == true);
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
        new(test.Id, test.Name, new TestEvaluation(value, status, detail), stored, compared, min, max, error);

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
        IReadOnlyDictionary<string, SuiteTestResult>? others)
    {
        var scope = new FormulaScope();
        var missing = 0;
        InputSlot? firstMissing = null;
        foreach (var input in test.Inputs)
        {
            double? reading = values.TryGetValue(input.Id, out var text) && TestFormat.TryParse(text, out var measured) ? measured : null;
            double? target = values.TryGetValue(TestEvaluator.TargetKey(input.Id), out var targetText) && TestFormat.TryParse(targetText, out var parsedTarget)
                ? parsedTarget
                : input.Nominal;
            var slot = new InputSlot(input.Id, input.Label, reading, target);
            scope.Inputs.TryAdd(input.Id, slot);
            if (reading is null)
            {
                missing++;
                firstMissing ??= slot;
            }
        }

        foreach (var c in constants) scope.Constants.TryAdd(c.Id, c.Value);
        if (others is not null)
        {
            foreach (var (id, other) in others)
            {
                var state = other.Evaluation.Status switch
                {
                    TestStatus.Pass or TestStatus.Fail when other.StoredValue is not null => OutcomeState.Value,
                    TestStatus.NotPerformed => OutcomeState.NotPerformed,
                    _ => OutcomeState.Incomplete
                };
                scope.Tests[id] = new TestOutcome(other.PropagatedFrom ?? other.TestName, state, other.StoredValue);
            }
        }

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
            if (scope.Tests.TryGetValue(id, out var outcome) && outcome.State == OutcomeState.NotPerformed)
                return Propagated(test, FormulaError.NotPerformed(outcome, 0, 0));
        }

        if (missing > 0)
        {
            var detail = missing == test.Inputs.Count ? "No readings entered yet." : $"{missing} of {test.Inputs.Count} readings still to enter.";
            return Make(test, null, TestStatus.Incomplete, detail,
                new FormulaError("E301", $"Reading \"{firstMissing!.Label}\" is empty", 0, 0));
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

        bool passed;
        double? limitMin = null;
        double? limitMax = null;
        if (!string.IsNullOrWhiteSpace(test.Limits?.Pass))
        {
            var pass = FormulaEvaluator.Evaluate(test.Limits!.Pass, scope);
            if (pass.Error is not null) return Stop(pass.Error);
            if (pass.Value is not { IsBoolean: true } flag)
                return Incomplete(test, new FormulaError("E300", "pass must be a true/false formula", 0, 0));
            passed = flag.Boolean;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(test.Limits?.Min))
            {
                var min = FormulaEvaluator.Evaluate(test.Limits!.Min, scope);
                if (min.Error is not null) return Stop(min.Error);
                if (min.Number is not { } minValue)
                    return Incomplete(test, new FormulaError("E300", "min must be a number", 0, 0));
                if (!double.IsFinite(minValue))
                    return Incomplete(test, new FormulaError("E305", "min is not a finite number", 0, 0));
                limitMin = minValue;
            }

            if (!string.IsNullOrWhiteSpace(test.Limits?.Max))
            {
                var max = FormulaEvaluator.Evaluate(test.Limits!.Max, scope);
                if (max.Error is not null) return Stop(max.Error);
                if (max.Number is not { } maxValue)
                    return Incomplete(test, new FormulaError("E300", "max must be a number", 0, 0));
                if (!double.IsFinite(maxValue))
                    return Incomplete(test, new FormulaError("E305", "max is not a finite number", 0, 0));
                limitMax = maxValue;
            }

            passed = TestFormat.WithinLimits(compared, limitMin, limitMax);
        }

        return Make(test, raw, passed ? TestStatus.Pass : TestStatus.Fail, detailText, null, stored, compared, limitMin, limitMax);
    }
}
