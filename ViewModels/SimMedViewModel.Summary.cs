using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// The end-of-run summary (SMD-09): End and Save Run opens it in a side sheet over the console, with the run's expectations as pills,
/// its team, trainees and notes, Debrief PDF and Events CSV, and Link CBT Reading… per missed or late expectation. The readings show
/// again in Plan, Review (<see cref="ReviewReadings"/>).
/// </summary>
public sealed partial class SimMedViewModel
{
    /// <summary>The summary's side sheet; open after End and Save Run.</summary>
    public SideSheetState<RunSummaryViewModel> SummarySheet { get; } = new();

    /// <summary>"Read “Airway › Intubation” (for Intubate)" lines of the reviewed run.</summary>
    public BulkObservableCollection<string> ReviewReadings { get; } = new();

    public bool HasReviewReadings => ReviewReadings.Count > 0;

    /// <summary>Opens the summary of saved run <paramref name="runId"/> (and loads it into Plan, Review for the exports).</summary>
    internal void OpenRunSummary(int runId)
    {
        RefreshSavedRuns();
        if (SavedRuns.FirstOrDefault(r => r.Id == runId) is not { } row) return;
        ReviewRun(row);
        if (ReviewedRun is not { } run) return;
        var canLink = RunSummaryViewModel.AccountCanLink(run);
        IReadOnlyList<CbtReadingChoice> sections = canLink ? ReadSections() : [];
        IReadOnlyList<SimRunReading> readings = ReadReadings(run.Id);
        SummarySheet.Open(new RunSummaryViewModel(run, SimRunReview.Expectations(run), sections, readings, canLink),
            (_, _) => LoadReviewReadings(run.Id));
    }

    /// <summary>Closes the summary (the run is already saved; links are saved as they are chosen).</summary>
    [RelayCommand]
    private void CloseRunSummary() => SummarySheet.Close(saved: true);

    /// <summary>The reviewed run's readings, for Plan, Review.</summary>
    private void LoadReviewReadings(int? runId)
    {
        IReadOnlyList<ExpectationResult> expectations = ReviewedRun is { } run ? SimRunReview.Expectations(run) : [];
        ReviewReadings.ReplaceAll(runId is { } id
            ? ReadReadings(id).Select(r => ReadingLine(r, expectations.FirstOrDefault(e => e.ActionKey == r.ActionKey)?.ActionName ?? r.ActionKey)).ToList()
            : []);
        OnPropertyChanged(nameof(HasReviewReadings));
    }

    /// <summary>"Read “Trauma › Haemorrhage” (for Tranexamic acid)", or "(for X) the CBT item was deleted".</summary>
    internal static string ReadingLine(SimRunReading reading, string action) =>
        reading.NodeId is null || reading.Title.Length == 0 ? $"For {action}: the CBT item was deleted" : $"Read “{reading.Title}” (for {action})";

    private static List<CbtReadingChoice> ReadSections()
    {
        try
        {
            return SimRunReadings.Sections().Select(s => new CbtReadingChoice(s.Id, s.Path)).ToList();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    private static List<SimRunReading> ReadReadings(int runId)
    {
        try
        {
            return SimRunReadings.Of(runId);
        }
        catch (SqliteException)
        {
            return [];
        }
    }
}
