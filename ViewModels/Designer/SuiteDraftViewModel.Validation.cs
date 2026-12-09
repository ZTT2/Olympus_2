using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// TST-05, validation: after the pause, a test form edit checks only the edited tests and the tests that read them
/// (<see cref="SuiteValidator.ValidateTests"/>, <see cref="SuiteFormulaGraph"/>) and swaps just their per-test problems. The draft
/// stays due for a whole-suite validation, which <see cref="EnsureValidated"/> runs before every screen change, save and publish (D129).
/// Any other edit (structure, pages, constants, layers, Undo, a test's id, own page or for-each) validates the whole suite at the pause.
/// </summary>
public partial class SuiteDraftViewModel
{
    /// <summary>The pause validates the whole suite (an edit that was not one test's form field came since the last validation).</summary>
    private bool _fullAtPause;

    /// <summary>The tests edited on the test form since the last validation.</summary>
    private readonly HashSet<string> _testsToCheck = new(StringComparer.Ordinal);

    /// <summary>How many tests the last partial validation checked (for tests).</summary>
    internal int LastPartialValidationSize { get; private set; }

    private void ValidateTouchedTests()
    {
        var graph = SuiteFormulaGraph.Build(Definition);
        var ids = new HashSet<string>(_testsToCheck, StringComparer.Ordinal);
        foreach (var id in _testsToCheck) ids.UnionWith(graph.TestsReading(id));
        ids.RemoveWhere(id => Definition.Find(id) is null);
        _testsToCheck.Clear();
        LastPartialValidationSize = ids.Count;
        var fresh = SuiteValidator.ValidateTests(Definition, ids, _modality, SuiteManager.StepImageExists);
        var merged = Problems.Where(p => !SuiteValidator.IsPerTestProblem(p, ids)).Concat(fresh)
            .OrderBy(p => p.IsError ? 0 : p.Severity == ProblemSeverity.Warning ? 1 : 2).ToList();
        // _validationStale stays true: the whole suite is checked at the next screen change, save or publish.
        ShowProblems(merged);
    }
}
