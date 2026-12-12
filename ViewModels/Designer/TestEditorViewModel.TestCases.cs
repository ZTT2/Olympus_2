using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// SUI.02: saved test cases. The readings typed in the live preview are saved as a named test case with the result it must give;
// every test case is worked out again after each edit (the list below the preview) and before publish (warning W515).
public sealed partial class TestEditorViewModel
{
    /// <summary>The results a test case can expect, in the order the picker lists them.</summary>
    public IReadOnlyList<string> TestCaseStatuses => TestCaseStatusList;

    private static readonly IReadOnlyList<string> TestCaseStatusList =
        [TestStatus.Pass, TestStatus.Fail, TestStatus.Recorded, TestStatus.NotPerformed, TestStatus.Incomplete];

    /// <summary>The cases of the test, each worked out now; empty when it has none.</summary>
    public IReadOnlyList<TestCaseOutcome> TestCaseOutcomes => SuiteTestCases.Run(Test, _context?.Definition?.Constants ?? new List<SuiteConstant>());

    /// <summary>True when the test has saved test cases.</summary>
    public bool HasTestCases => Test.TestCases is { Count: > 0 };

    /// <summary>"3 cases · 1 failing" or "No test cases".</summary>
    public string TestCaseSummary
    {
        get
        {
            var outcomes = TestCaseOutcomes;
            if (outcomes.Count == 0) return "No test cases";
            var failing = outcomes.Count(o => !o.IsOk);
            return outcomes.Count.Plural("test case") + (failing > 0 ? $" · {failing} failing" : " · all as expected");
        }
    }

    /// <summary>The name typed for the next test case.</summary>
    [ObservableProperty] private string _newTestCaseName = string.Empty;

    /// <summary>The result the next test case must give.</summary>
    [ObservableProperty] private string _newTestCaseExpect = TestStatus.Pass;

    /// <summary>Save TestCase: the live preview's readings, under <see cref="NewTestCaseName"/>, expecting <see cref="NewTestCaseExpect"/>.</summary>
    [RelayCommand]
    private void SaveTestCase()
    {
        var values = Preview?.Card?.Values() ?? new Dictionary<string, string?>();
        var name = string.IsNullOrWhiteSpace(NewTestCaseName) ? $"Test case {(Test.TestCases?.Count ?? 0) + 1}" : NewTestCaseName.Trim();
        var testCase = SuiteTestCases.Capture(name, Test, values, NewTestCaseExpect);
        (Test.TestCases ??= new List<SuiteTestCase>()).RemoveAll(s => string.Equals(s.Name, testCase.Name, StringComparison.OrdinalIgnoreCase));
        Test.TestCases.Add(testCase);
        NewTestCaseName = string.Empty;
        LastEditedField = nameof(SaveTestCase);
        Edited();
    }

    /// <summary>Removes one test case.</summary>
    [RelayCommand]
    private void RemoveTestCase(TestCaseOutcome? outcome)
    {
        if (outcome is null || Test.TestCases is null || !Test.TestCases.Remove(outcome.TestCase)) return;
        if (Test.TestCases.Count == 0) Test.TestCases = null;
        LastEditedField = nameof(RemoveTestCase);
        Edited();
    }
}
