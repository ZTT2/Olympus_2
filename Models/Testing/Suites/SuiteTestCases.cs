using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The outcome of one saved test case (SUI.02): the result status it gave and whether that is the one it expects.</summary>
/// <param name="TestCase">The test case.</param>
/// <param name="Actual">The status the readings gave.</param>
/// <param name="Detail">The evaluation's detail (why), or empty.</param>
public sealed record TestCaseOutcome(SuiteTestCase TestCase, string Actual, string Detail)
{
    /// <summary>True when the status is the expected one.</summary>
    public bool IsOk => string.Equals(Actual, TestCase.Expect, StringComparison.Ordinal);

    /// <summary>"Exactly at upper limit → Pass" or "Reading missing → expected Not performed, got Fail".</summary>
    public string Text => IsOk ? $"{TestCase.Name} → {Actual}" : $"{TestCase.Name} → expected {TestCase.Expect}, got {Actual}";
}

/// <summary>
/// Saved test cases (SUI.02): named sample-reading sets with the result each must give, run like unit tests on each edit and before
/// publish. A failing test case is warning W515. Pure: works the test out with <see cref="SuiteTestEvaluator"/> on the suite constants.
/// </summary>
public static class SuiteTestCases
{
    /// <summary>Runs every test case of <paramref name="test"/>; empty when it has none.</summary>
    public static IReadOnlyList<TestCaseOutcome> Run(SuiteTest test, IReadOnlyList<SuiteConstant> constants)
    {
        if (test.TestCases is not { Count: > 0 } cases) return Array.Empty<TestCaseOutcome>();
        var outcomes = new List<TestCaseOutcome>();
        foreach (var testCase in cases)
        {
            var result = SuiteTestEvaluator.Evaluate(test, testCase.Values, constants);
            outcomes.Add(new TestCaseOutcome(testCase, result.Evaluation.Status, result.Evaluation.Detail ?? string.Empty));
        }
        return outcomes;
    }

    /// <summary>A test case from the readings now typed in (the live preview's): every reading key of the test's inputs, blank ones as null.</summary>
    public static SuiteTestCase Capture(string name, SuiteTest test, IReadOnlyDictionary<string, string?> values, string expect)
    {
        var testCase = new SuiteTestCase { Name = string.IsNullOrWhiteSpace(name) ? "Test case" : name.Trim(), Expect = expect };
        foreach (var (key, value) in values)
            if (test.Inputs.Any(i => ReadingKeys.TryParse(key, out var id, out _) ? string.Equals(id, i.Id, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(key, i.Id, StringComparison.OrdinalIgnoreCase)))
                testCase.Values[key] = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return testCase;
    }
}

public static partial class SuiteValidator
{
    /// <summary>W515: a saved test case of the test gives another result than it expects (SUI.02).</summary>
    private static void AddTestCaseProblems(List<SuiteProblem> problems, SuiteTest test, string scope, string prefix, IReadOnlyList<SuiteConstant> constants)
    {
        foreach (var outcome in SuiteTestCases.Run(test, constants).Where(o => !o.IsOk))
            problems.Add(new SuiteProblem("W515", ProblemSeverity.Warning, scope, test.Id,
                prefix + $"'{test.Id}' test case '{outcome.TestCase.Name}' expects {outcome.TestCase.Expect} but gives {outcome.Actual}."));
    }
}
