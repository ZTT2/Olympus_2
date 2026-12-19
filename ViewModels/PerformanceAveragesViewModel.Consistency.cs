using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// Physicist consistency check (B3.22) on the Performance Averages tab: the make and model's results split by physicist, for
/// administrators and senior reviewers only (<see cref="PhysicistConsistency.MaySee"/>), behind "Compare physicists" (off by default).
/// </summary>
public sealed partial class PerformanceAveragesViewModel
{
    /// <summary>The signed-in account may compare physicists (administrator or senior reviewer).</summary>
    public bool CanCompareByPhysicist => PhysicistConsistency.MaySee(GlobalConfig.currentUser);

    /// <summary>"Compare physicists" is ticked: the section shows. Off by default each time the tab opens.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowConsistency))]
    private bool _compareByPhysicist;

    public bool ShowConsistency => CompareByPhysicist && CanCompareByPhysicist && HasSummary;

    public IReadOnlyList<ConsistencyTest> ConsistencyTests { get; private set; } = Array.Empty<ConsistencyTest>();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ConsistencyRows))]
    private ConsistencyTest? _selectedConsistencyTest;

    public IReadOnlyList<PhysicistSpread> ConsistencyRows => SelectedConsistencyTest?.Physicists ?? Array.Empty<PhysicistSpread>();

    /// <summary>One sentence per flagged physicist and test.</summary>
    public IReadOnlyList<string> ConsistencyFindings { get; private set; } = Array.Empty<string>();

    public bool HasConsistencyFindings => ConsistencyFindings.Count > 0;
    public bool HasConsistencyTests => ConsistencyTests.Count > 0;

    /// <summary>Why there is nothing to compare, or the "no one stands apart" line.</summary>
    public string ConsistencySummary => ConsistencyTests.Count == 0
        ? "No test of this make and model has results by two or more physicists yet."
        : ConsistencyFindings.Count == 0
            ? $"No physicist's results sit apart on any of the {ConsistencyTests.Count.Plural("test")} measured by more than one physicist."
            : $"{ConsistencyFindings.Count.Plural("finding")} across {ConsistencyTests.Count.Plural("test")} measured by more than one physicist.";

    public string ConsistencyMethod =>
        "Each physicist against everyone else on the units both measured (paired t-test, Holm-adjusted for the many comparisons). " +
        $"Flagged: p < {PhysicistConsistency.Alpha:0.00} and at least {PhysicistConsistency.MinDiffPercent:0} % apart (near zero: " +
        $"{PhysicistConsistency.MinEffectSd:0} SD), with {PhysicistConsistency.MinResults} results and {PhysicistConsistency.MinUnits} shared units or more. " +
        "Units differ too: talk about methods, not mistakes.";

    /// <summary>The results split by physicist; null when the account may not see them (nothing is read then).</summary>
    private List<ConsistencyTest>? ReadConsistency(Func<string, IReadOnlyList<string>>? idsOf)
    {
        if (!CanCompareByPhysicist) return null;
        var units = PerformanceAverages.FindUnits(_modality, _referenceModelId, _make, _model).Select(u => u.UnitId).ToList();
        return PhysicistConsistency.Analyse(PhysicistConsistency.Load(units), idsOf);
    }

    private void ApplyConsistency(IReadOnlyList<ConsistencyTest>? tests)
    {
        ConsistencyTests = tests ?? Array.Empty<ConsistencyTest>();
        ConsistencyFindings = ConsistencyTests.SelectMany(t => t.Physicists.Where(p => p.Flagged).Select(p => PhysicistConsistency.Finding(t, p))).ToList();
        SelectedConsistencyTest = ConsistencyTests.FirstOrDefault();
        OnPropertyChanged(nameof(ConsistencyTests));
        OnPropertyChanged(nameof(ConsistencyFindings));
        OnPropertyChanged(nameof(HasConsistencyFindings));
        OnPropertyChanged(nameof(HasConsistencyTests));
        OnPropertyChanged(nameof(ConsistencySummary));
        OnPropertyChanged(nameof(ShowConsistency));
    }
}
