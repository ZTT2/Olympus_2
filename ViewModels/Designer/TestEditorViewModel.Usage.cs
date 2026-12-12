using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// SUI.05 test usage statistics and SUI.06 the limit check against real results: read once per form from the completed sessions of the
// suite's modality (the test's id and its previous ids), then worked out again on each edit of the limits.
public sealed partial class TestEditorViewModel
{
    private IReadOnlyList<TestHistoryRow>? _history;
    private double? _groupMinutes;

    private IReadOnlyList<TestHistoryRow> History
    {
        get
        {
            if (_history is not null) return _history;
            _history = Array.Empty<TestHistoryRow>();
            try
            {
                var ids = (Test.PreviousIds ?? new List<string>()).Prepend(Test.Id).Where(i => !string.IsNullOrWhiteSpace(i)).ToList();
                _history = TestManager.GetTestHistory(ids, _context?.Modality);
                if (_history.Count > 0 && SuiteMinutes.LearntByGroup(_context?.Modality).TryGetValue(Test.Section, out var minutes)) _groupMinutes = minutes;
            }
            catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
            {
                Services.LogService.Warn("The test's stored results could not be read for its usage statistics.", e);
            }
            return _history;
        }
    }

    /// <summary>"Run 42 times on 12 units · Not performed 3 (7 %) · Failed 5 (12 %) · group median 12 min".</summary>
    public string UsageText => TestUsage.Stats(History, _groupMinutes).Text;

    /// <summary>The limit check against each unit's latest result; null for formula limits or no results.</summary>
    private LimitFleetCheck? FleetCheck => Test.IsChecklist || Test.IsInformational || Test.Limits is not { } limits || !string.IsNullOrWhiteSpace(limits.Pass)
        ? null
        : TestUsage.CheckLimits(History, TestUsage.Literal(limits.Min), TestUsage.Literal(limits.Max), limits.MinExclusive, limits.MaxExclusive);

    /// <summary>The limit check line under the limits; empty when it does not apply.</summary>
    public string LimitFleetText => FleetCheck?.Text ?? string.Empty;

    /// <summary>True when the check found too many or no failing units (the line shows as a warning).</summary>
    public bool IsLimitFleetSuspicious => FleetCheck?.IsSuspicious == true;

    /// <summary>True when there is a limit check line to show.</summary>
    public bool HasLimitFleetText => LimitFleetText.Length > 0;
}
