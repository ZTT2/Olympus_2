using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What a card shows about its result beyond Pass or Fail: the last results on this unit as a sparkline (TST.08, <see cref="ResultHistory"/>)
/// and the Why popover, the evaluation trace of the result (TST.09, <see cref="FormulaTrace"/>, shared block 22).
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Reads the unit's recent results once and gives each card its own (a trial run on a unit reads them too).</summary>
    private void InitHistory()
    {
        if (Unit.id is not { } unitId) return;
        Dictionary<string, List<double>> history = new();
        if (Attempt(() => history = ResultHistory.Recent(unitId, _sessionId, TestDate ?? DateTime.Today),
                "The unit's recent results could not be read for the test cards.") is not null) return;
        foreach (var entry in Tests)
            if (history.TryGetValue(entry.Definition.Id, out var values)) entry.SetHistory(values);
    }

    /// <summary>How the card's result was reached; null for a test that is not from a suite.</summary>
    internal FormulaExplanation? Explain(TestEntryViewModel entry)
    {
        if (_suite is null || entry.SuiteTest is not { } test || !_suiteResults.TryGetValue(test.Id, out var result)) return null;
        var explained = FormulaTrace.Explain(test, result, entry.Values(), _suite.Constants, _suiteResults, _unitAttributes, _pageSlots, Rules);
        // SUI.03: a cited Resources document reads as its title and page.
        return explained with { Source = Olympus_2.Models.Documents.DocumentReference.Readable(test.Reference) };
    }

    /// <summary>True when a formula, limit or condition of the test reads the result of a test that a condition left out of this unit's suite.</summary>
    private static bool ReadsLeftOut(SuiteTest test, IReadOnlyList<string> leftOutIds)
    {
        if (leftOutIds.Count == 0 || test.IsChecklist) return false;
        foreach (var text in new[] { test.Formula, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass, test.When })
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            var parsed = FormulaParser.Parse(text);
            if (parsed.Root is not null && FormulaWalker.TestIds(parsed.Root).Any(id => leftOutIds.Contains(id, StringComparer.Ordinal))) return true;
        }

        return false;
    }
}
