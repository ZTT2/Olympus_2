using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// What a card shows about its result beyond Pass or Fail: the last results on this unit as a sparkline (TST.08, <see cref="ResultHistory"/>),
/// the unit's QC trend for a test with a QC twin (QC.15, <see cref="QcTwins"/>) and the Why popover, the evaluation trace of the result
/// (TST.09, <see cref="FormulaTrace"/>, shared block 22).
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The name of the "Show QC beside matching tests" flag in the account's testing layout.</summary>
    internal const string QcTwinsFlag = "qcTwins";

    /// <summary>Reads the unit's recent results once and gives each card its own (a trial run on a unit reads them too), then the QC twins.</summary>
    private void InitHistory()
    {
        if (Unit.id is not { } unitId) return;
        Dictionary<string, List<(DateTime At, double Value)>> history = new();
        if (Attempt(() => history = ResultHistory.RecentDated(unitId, _sessionId, TestDate ?? DateTime.Today),
                "The unit's recent results could not be read for the test cards.") is null)
            foreach (var entry in Tests)
                if (history.TryGetValue(entry.Definition.Id, out var points))
                    entry.SetHistory(points.Select(p => p.Value).ToList(), points.Select(p => p.At).ToList());
        InitQcTwins(unitId);
    }

    /// <summary>
    /// "Show QC beside matching tests" (QC.15, the Data menu): the unit's QC trend over the year before the test, beside each test
    /// that has a QC twin. On by default; remembered per account.
    /// </summary>
    [ObservableProperty] private bool _showQcTwins = true;

    private bool _readingQcTwins;

    partial void OnShowQcTwinsChanged(bool value)
    {
        foreach (var entry in Tests) entry.RefreshQcTwin();
        if (!_readingQcTwins && !IsTrial) TestingLayoutStore.SaveFlag(QcTwinsFlag, value);
    }

    /// <summary>Reads the QC trend of each test's twin check, if any (none in a trial run).</summary>
    private void InitQcTwins(int unitId)
    {
        _readingQcTwins = true;
        ShowQcTwins = IsTrial || TestingLayoutStore.LoadFlag(QcTwinsFlag, true);
        _readingQcTwins = false;
        if (IsTrial) return;
        Dictionary<string, QcTwinTrend> twins = new();
        if (Attempt(() => twins = QcTwins.For(unitId, Tests.Select(t => (t.Definition.Id, t.Definition.Name)), TestDate ?? DateTime.Today),
                "The unit's QC values could not be read for the test cards.") is not null) return;
        foreach (var entry in Tests) entry.SetQcTwin(twins.GetValueOrDefault(entry.Definition.Id));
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
