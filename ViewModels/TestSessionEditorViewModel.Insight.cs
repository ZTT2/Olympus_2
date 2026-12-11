using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.Testing;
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
        try
        {
            var history = ResultHistory.Recent(unitId, _sessionId, TestDate ?? DateTime.Today);
            foreach (var entry in Tests)
                if (history.TryGetValue(entry.Definition.Id, out var values)) entry.SetHistory(values);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("The unit's recent results could not be read for the test cards.", e);
        }
    }

    /// <summary>How the card's result was reached; null for a test that is not from a suite.</summary>
    internal FormulaExplanation? Explain(TestEntryViewModel entry)
    {
        if (_suite is null || entry.SuiteTest is not { } test || !_suiteResults.TryGetValue(test.Id, out var result)) return null;
        return FormulaTrace.Explain(test, result, entry.Values(), _suite.Constants, _suiteResults, _unitAttributes, _pageSlots, Rules);
    }
}
