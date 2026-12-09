using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Studies tab's filter bar (SRD-03, standards S2): search (Ctrl+F) and one on/off chip per state (Draft, Running, Complete,
/// Failed) plus "Raw data not here", each with its count. Chips of different states widen the list (any of them), the raw-data
/// chip narrows it. The list is short, so it filters on the UI thread at once.
/// </summary>
public sealed partial class StudiesTabViewModel
{
    public const string RawDataChip = "RawData";

    private static readonly SimulatedStudyState[] ChipStates =
        [SimulatedStudyState.Draft, SimulatedStudyState.Running, SimulatedStudyState.Complete, SimulatedStudyState.Failed];

    /// <summary>The filter bar above the list.</summary>
    public FilterBarState Filters { get; } = new();

    private void InitFilters()
    {
        foreach (var state in ChipStates)
            Filters.AddToggle(state.ToString(), StudyStates.ChipFor(state).Label, state == SimulatedStudyState.Failed ? FilterChip.Bad : FilterChip.Neutral);
        Filters.AddToggle(RawDataChip, "Raw data not here");
        Filters.Changed += (_, _) => ApplyFilter(SelectedStudy?.Id);
    }

    /// <summary>What is typed in the filter bar's search (kept for callers and tests that set it directly).</summary>
    public string? FilterText
    {
        get => Filters.SearchText;
        set
        {
            Filters.SearchText = value ?? string.Empty;
            Filters.CommitSearch();
        }
    }

    /// <summary>Every study, whatever the filter (the tab's count).</summary>
    public int TotalCount => _all.Count;

    /// <summary>Studies acquiring now: the Info pill on the Studies tab ("Running 1").</summary>
    public int RunningCount => _all.Count(r => r.Study.State == SimulatedStudyState.Running);

    public bool HasRunning => RunningCount > 0;

    public string RunningText => string.Create(CultureInfo.CurrentCulture, $"Running {RunningCount}");

    /// <summary>The row passes the search and the chips that are on.</summary>
    internal static bool Keeps(StudyRow row, FilterQuery query)
    {
        if (query.Terms.Count > 0 && !query.Terms.All(row.Matches)) return false;
        var states = ChipStates.Where(s => query.IsOn(s.ToString())).ToList();
        if (states.Count > 0 && !states.Contains(row.Study.State)) return false;
        return !query.IsOn(RawDataChip) || row.RawDataNotOnThisComputer;
    }

    private void ApplyFilter(int? keepSelected)
    {
        var query = Filters.Query;
        Studies.ReplaceAll(_all.Where(r => Keeps(r, query)).ToList());
        SelectedStudy = Studies.FirstOrDefault(r => r.Id == keepSelected);
        foreach (var state in ChipStates)
            Filters.Chip(state.ToString())!.Count = _all.Count(r => r.Study.State == state);
        Filters.Chip(RawDataChip)!.Count = _all.Count(r => r.RawDataNotOnThisComputer);
        Filters.ResultText = Filters.HasActiveFilters
            ? string.Create(CultureInfo.CurrentCulture, $"{Studies.Count} of {_all.Count.Plural("study", "studies")}")
            : null;
        RaiseListState();
    }

    /// <summary>Clear Filter (the filtered-empty state): the search and every chip off.</summary>
    [RelayCommand]
    private void ClearFilter() => Filters.ClearAll();
}
