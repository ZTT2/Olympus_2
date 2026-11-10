using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>Result statuses for a test, and the overall result of a session.</summary>
public static class TestStatus
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public const string Incomplete = "Incomplete";
    public const string NotPerformed = "Not performed";

    /// <summary>An informational test has a value and no pass/fail judgement.</summary>
    public const string Recorded = "Recorded";

    /// <summary>Checklist item answers.</summary>
    public const string ItemPass = "Pass";
    public const string ItemFail = "Fail";
    public const string ItemNotApplicable = "N/A";

    public static readonly IReadOnlyList<string> ItemChoices = new[] { ItemPass, ItemFail, ItemNotApplicable };

    /// <summary>
    /// The session result: Fail when any test failed, Pass when every test was done and passed,
    /// otherwise Incomplete. Tests marked "Not performed" don't count against a pass. A Recorded test counts as a Pass
    /// (it can make the session Pass, but never fails it).
    /// </summary>
    public static string Overall(IEnumerable<string?> statuses)
    {
        var list = statuses.ToList();
        if (list.Any(s => s == Fail)) return Fail;
        if (list.Any(s => s == Incomplete || s is null)) return Incomplete;
        return list.Any(s => s == Pass || s == Recorded) ? Pass : Incomplete;
    }
}

/// <summary>The outcome of one test: its result value (null for checklists), status and a short explanation.</summary>
public sealed record TestEvaluation(double? Value, string Status, string Detail)
{
    public bool Passed => Status == TestStatus.Pass;
}

/// <summary>
/// Works out a test's result from the values entered for its inputs. Inputs are stored by input id
/// (a measured value, or a checklist answer); a changed target is stored as "&lt;id&gt;:target".
/// </summary>
public static class TestEvaluator
{
    public static string TargetKey(string inputId) => inputId + ":target";

    /// <summary>The target for an input: the entered one, or the protocol's nominal value.</summary>
    public static double? Target(TestInput input, IReadOnlyDictionary<string, string?> values) =>
        values.TryGetValue(TargetKey(input.Id), out var t) && TestFormat.TryParse(t, out var parsed) ? parsed : input.Nominal;

    public static TestEvaluation Evaluate(TestDefinition test, IReadOnlyDictionary<string, string?> values, bool notPerformed = false)
    {
        if (notPerformed) return new TestEvaluation(null, TestStatus.NotPerformed, "Marked as not performed.");
        return test.IsChecklist ? EvaluateChecklist(test, values) : EvaluateNumeric(test, values);
    }

    private static TestEvaluation EvaluateChecklist(TestDefinition test, IReadOnlyDictionary<string, string?> values)
    {
        var answers = test.Inputs.Select(i => values.TryGetValue(i.Id, out var v) ? v : null).ToList();
        var failed = answers.Count(a => a == TestStatus.ItemFail);
        var unanswered = answers.Count(string.IsNullOrWhiteSpace);
        if (failed > 0)
            return new TestEvaluation(null, TestStatus.Fail, $"{failed} of {answers.Count} items failed.");
        if (unanswered > 0)
            return new TestEvaluation(null, TestStatus.Incomplete, $"{unanswered} of {answers.Count} items not checked yet.");
        return new TestEvaluation(null, TestStatus.Pass, "All items pass.");
    }

    private static TestEvaluation EvaluateNumeric(TestDefinition test, IReadOnlyDictionary<string, string?> values)
    {
        // Every input needs a reading (and a target, for methods that compare with one).
        var readings = new List<(TestInput Input, double Measured, double? Target)>();
        var missing = 0;
        foreach (var input in test.Inputs)
        {
            if (values.TryGetValue(input.Id, out var text) && TestFormat.TryParse(text, out var measured))
                readings.Add((input, measured, Target(input, values)));
            else
                missing++;
        }

        if (missing > 0)
            return new TestEvaluation(null, TestStatus.Incomplete,
                missing == test.Inputs.Count ? "No readings entered yet." : $"{missing} of {test.Inputs.Count} readings still to enter.");

        double value;
        string detail;
        switch (test.Method)
        {
            case var m when TestMethods.Is(m, TestMethods.PercentError):
            {
                if (readings.Any(r => r.Target is null or 0))
                    return new TestEvaluation(null, TestStatus.Incomplete, "Every reading needs a non-zero target.");
                var errors = readings.Select(r => (r.Input, Error: (r.Measured - r.Target!.Value) / r.Target.Value * 100)).ToList();
                var worst = errors.MaxBy(e => Math.Abs(e.Error));
                value = worst.Error;
                detail = errors.Count > 1 ? $"Worst: {worst.Input.Label}" : string.Empty;
                break;
            }
            case var m when TestMethods.Is(m, TestMethods.Deviation):
            {
                if (readings.Any(r => r.Target is null))
                    return new TestEvaluation(null, TestStatus.Incomplete, "Every reading needs a target.");
                var differences = readings.Select(r => (r.Input, Difference: r.Measured - r.Target!.Value)).ToList();
                var worst = differences.MaxBy(d => Math.Abs(d.Difference));
                value = worst.Difference;
                detail = differences.Count > 1 ? $"Worst: {worst.Input.Label}" : string.Empty;
                break;
            }
            case var m when TestMethods.Is(m, TestMethods.Cov):
            {
                if (readings.Count < 2)
                    return new TestEvaluation(null, TestStatus.Incomplete, "At least two readings are needed.");
                var mean = readings.Average(r => r.Measured);
                if (Math.Abs(mean) < 1e-12)
                    return new TestEvaluation(null, TestStatus.Incomplete, "The readings average to zero.");
                var sd = Math.Sqrt(readings.Sum(r => (r.Measured - mean) * (r.Measured - mean)) / (readings.Count - 1));
                value = sd / mean;
                detail = $"Mean {TestFormat.Number(mean, test.Decimals)}, SD {TestFormat.Number(sd, test.Decimals + 1)}";
                break;
            }
            case var m when TestMethods.Is(m, TestMethods.Linearity):
            {
                if (readings.Count < 2 || readings.Any(r => r.Target is null or <= 0))
                    return new TestEvaluation(null, TestStatus.Incomplete, "At least two readings with positive targets are needed.");
                var perUnit = readings.Select(r => r.Measured / r.Target!.Value).ToList();
                var max = perUnit.Max();
                var min = perUnit.Min();
                value = max + min == 0 ? 0 : (max - min) / (max + min);
                detail = $"Per unit: {TestFormat.Number(min, 4)} – {TestFormat.Number(max, 4)}";
                break;
            }
            default:
                value = readings.Average(r => r.Measured);
                detail = readings.Count > 1 ? $"Average of {readings.Count} readings" : string.Empty;
                break;
        }

        var passed = TestFormat.WithinLimits(Math.Round(value, Math.Clamp(test.Decimals, 0, 6)), test.Limits?.Min, test.Limits?.Max);
        return new TestEvaluation(value, passed ? TestStatus.Pass : TestStatus.Fail, detail);
    }
}
