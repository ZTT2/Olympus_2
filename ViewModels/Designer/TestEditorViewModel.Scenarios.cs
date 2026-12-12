using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// SUI.02: saved test scenarios. The readings typed in the live preview are saved as a named scenario with the result it must give;
// every scenario is worked out again after each edit (the list below the preview) and before publish (warning W515).
public sealed partial class TestEditorViewModel
{
    /// <summary>The results a scenario can expect, in the order the picker lists them.</summary>
    public IReadOnlyList<string> ScenarioStatuses => ScenarioStatusList;

    private static readonly IReadOnlyList<string> ScenarioStatusList =
        [TestStatus.Pass, TestStatus.Fail, TestStatus.Recorded, TestStatus.NotPerformed, TestStatus.Incomplete];

    /// <summary>The scenarios of the test, each worked out now; empty when it has none.</summary>
    public IReadOnlyList<ScenarioOutcome> ScenarioOutcomes => SuiteScenarios.Run(Test, _context?.Definition?.Constants ?? new List<SuiteConstant>());

    /// <summary>True when the test has saved scenarios.</summary>
    public bool HasScenarios => Test.Scenarios is { Count: > 0 };

    /// <summary>"3 scenarios · 1 failing" or "No scenarios".</summary>
    public string ScenarioSummary
    {
        get
        {
            var outcomes = ScenarioOutcomes;
            if (outcomes.Count == 0) return "No scenarios";
            var failing = outcomes.Count(o => !o.IsOk);
            return outcomes.Count.Plural("scenario") + (failing > 0 ? $" · {failing} failing" : " · all as expected");
        }
    }

    /// <summary>The name typed for the next scenario.</summary>
    [ObservableProperty] private string _newScenarioName = string.Empty;

    /// <summary>The result the next scenario must give.</summary>
    [ObservableProperty] private string _newScenarioExpect = TestStatus.Pass;

    /// <summary>Save Scenario: the live preview's readings, under <see cref="NewScenarioName"/>, expecting <see cref="NewScenarioExpect"/>.</summary>
    [RelayCommand]
    private void SaveScenario()
    {
        var values = Preview?.Card?.Values() ?? new Dictionary<string, string?>();
        var name = string.IsNullOrWhiteSpace(NewScenarioName) ? $"Scenario {(Test.Scenarios?.Count ?? 0) + 1}" : NewScenarioName.Trim();
        var scenario = SuiteScenarios.Capture(name, Test, values, NewScenarioExpect);
        (Test.Scenarios ??= new List<SuiteScenario>()).RemoveAll(s => string.Equals(s.Name, scenario.Name, StringComparison.OrdinalIgnoreCase));
        Test.Scenarios.Add(scenario);
        NewScenarioName = string.Empty;
        LastEditedField = nameof(SaveScenario);
        Edited();
    }

    /// <summary>Removes one scenario.</summary>
    [RelayCommand]
    private void RemoveScenario(ScenarioOutcome? outcome)
    {
        if (outcome is null || Test.Scenarios is null || !Test.Scenarios.Remove(outcome.Scenario)) return;
        if (Test.Scenarios.Count == 0) Test.Scenarios = null;
        LastEditedField = nameof(RemoveScenario);
        Edited();
    }
}
