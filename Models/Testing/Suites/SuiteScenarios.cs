using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The outcome of one saved scenario (SUI.02): the result status it gave and whether that is the one it expects.</summary>
/// <param name="Scenario">The scenario.</param>
/// <param name="Actual">The status the readings gave.</param>
/// <param name="Detail">The evaluation's detail (why), or empty.</param>
public sealed record ScenarioOutcome(SuiteScenario Scenario, string Actual, string Detail)
{
    /// <summary>True when the status is the expected one.</summary>
    public bool IsOk => string.Equals(Actual, Scenario.Expect, StringComparison.Ordinal);

    /// <summary>"Exactly at upper limit → Pass" or "Reading missing → expected Not performed, got Fail".</summary>
    public string Text => IsOk ? $"{Scenario.Name} → {Actual}" : $"{Scenario.Name} → expected {Scenario.Expect}, got {Actual}";
}

/// <summary>
/// Saved test scenarios (SUI.02): named sample-reading sets with the result each must give, run like unit tests on each edit and before
/// publish. A failing scenario is warning W515. Pure: works the test out with <see cref="SuiteTestEvaluator"/> on the suite constants.
/// </summary>
public static class SuiteScenarios
{
    /// <summary>Runs every scenario of <paramref name="test"/>; empty when it has none.</summary>
    public static IReadOnlyList<ScenarioOutcome> Run(SuiteTest test, IReadOnlyList<SuiteConstant> constants)
    {
        if (test.Scenarios is not { Count: > 0 } scenarios) return Array.Empty<ScenarioOutcome>();
        var outcomes = new List<ScenarioOutcome>();
        foreach (var scenario in scenarios)
        {
            var result = SuiteTestEvaluator.Evaluate(test, scenario.Values, constants);
            outcomes.Add(new ScenarioOutcome(scenario, result.Evaluation.Status, result.Evaluation.Detail ?? string.Empty));
        }
        return outcomes;
    }

    /// <summary>A scenario from the readings now typed in (the live preview's): every reading key of the test's inputs, blank ones as null.</summary>
    public static SuiteScenario Capture(string name, SuiteTest test, IReadOnlyDictionary<string, string?> values, string expect)
    {
        var scenario = new SuiteScenario { Name = string.IsNullOrWhiteSpace(name) ? "Scenario" : name.Trim(), Expect = expect };
        foreach (var (key, value) in values)
            if (test.Inputs.Any(i => ReadingKeys.TryParse(key, out var id, out _) ? string.Equals(id, i.Id, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(key, i.Id, StringComparison.OrdinalIgnoreCase)))
                scenario.Values[key] = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return scenario;
    }
}

public static partial class SuiteValidator
{
    /// <summary>W515: a saved scenario of the test gives another result than it expects (SUI.02).</summary>
    private static void AddScenarioProblems(List<SuiteProblem> problems, SuiteTest test, string scope, string prefix, IReadOnlyList<SuiteConstant> constants)
    {
        foreach (var outcome in SuiteScenarios.Run(test, constants).Where(o => !o.IsOk))
            problems.Add(new SuiteProblem("W515", ProblemSeverity.Warning, scope, test.Id,
                prefix + $"'{test.Id}' scenario '{outcome.Scenario.Name}' expects {outcome.Scenario.Expect} but gives {outcome.Actual}."));
    }
}
