using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The survey's Skip (with a reason) and its finish step: the visit summed up unit by unit (completed with their counts, skipped
/// with their reasons, not tested), with the site visit plan's Sign All, Visit Report and Mark Reports Sent
/// (<see cref="SiteVisitViewModel"/>, <c>SiteVisitViewModel.Signing.cs</c>) on the tests completed at the site that day.
/// </summary>
public sealed partial class SiteSurveyViewModel
{
    // ------------------------------------------------------------------ Skip

    /// <summary>True while the skip reason is asked for (the footer shows the reason box, Skip Unit and Cancel).</summary>
    [ObservableProperty] private bool _isSkipping;

    /// <summary>Why the unit is not tested on this visit (required to skip).</summary>
    [ObservableProperty] private string? _skipReason;

    /// <summary>A unit still to test can be skipped, by physicists and administrators.</summary>
    public bool CanSkip => CanEdit && !IsFinishing && !IsChoosing && CurrentRow?.Item.IsOpen == true;

    [RelayCommand]
    private void StartSkip()
    {
        if (!CanSkip) return;
        SkipReason = null;
        IsSkipping = true;
    }

    [RelayCommand]
    private void CancelSkip() => IsSkipping = false;

    /// <summary>Skip Unit: what was entered is saved as a draft, the unit is marked skipped with the reason and the next unit opens.</summary>
    [RelayCommand]
    private void Skip()
    {
        if (!CanSkip || CurrentRow is not { } row) return;
        if (string.IsNullOrWhiteSpace(SkipReason))
        {
            Message = "Enter why this unit is skipped.";
            return;
        }

        if (!LeaveEditor()) return;
        var index = CurrentIndex;
        _skipped[row.UnitId] = SkipReason.Trim();
        IsSkipping = false;
        Message = null;
        Refresh();
        GoToNext(index);
    }

    /// <summary>Undo Skip: the unit is to test again and opens.</summary>
    [RelayCommand]
    private void UndoSkip()
    {
        if (CurrentRow is not { } row || !_skipped.Remove(row.UnitId)) return;
        Refresh();
        if (CurrentRow is { } current) Open(current);
    }

    // ------------------------------------------------------------------ the finish step

    /// <summary>True on the finish step: the summary, Sign All, Visit Report and Mark Reports Sent instead of a unit's test.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanSkip), nameof(ShowsUnitActions))]
    private bool _isFinishing;

    /// <summary>The unit footer (Previous, Next, Skip, Images, Finish) shows while a unit is on screen.</summary>
    public bool ShowsUnitActions => !IsFinishing && !IsChoosing;

    /// <summary>
    /// The finish step's actions: the site visit plan of the survey day, with its Sign All (one Sign Test and the combined check
    /// before signing), Visit Report and Mark Reports Sent; read again when the finish step shows.
    /// </summary>
    public SiteVisitViewModel Visit { get; }

    /// <summary>"5 completed (1 with failures) · 1 skipped · 1 not tested".</summary>
    [ObservableProperty] private string _summaryText = string.Empty;

    /// <summary>Finish: saves the test on screen and shows the summary of the visit.</summary>
    [RelayCommand]
    private void Finish()
    {
        Message = null;
        if (!LeaveEditor()) return;
        ShowFinish();
    }

    private void ShowFinish()
    {
        Editor = null;
        UnitProblem = null;
        IsSkipping = false;
        SetCurrent(null);
        IsChoosing = false;
        IsFinishing = true;
        Refresh();
        Visit.Reload();
    }

    /// <summary>Back to Units: the next unit still to test (or the first unit) opens again.</summary>
    [RelayCommand]
    private void BackToUnits()
    {
        if (Units.Count == 0) return;
        Message = null;
        if (SiteSurvey.NextOpen(Units.Select(r => r.Item).ToList(), -1) is { } next) Select(Units[next]);
        else Select(Units[0]);
    }

    private void RefreshSummary()
    {
        var items = Units.Select(r => r.Item).ToList();
        var done = items.Where(i => i.IsDone).ToList();
        var failed = done.Count(i => i.Session?.CountedResults.Any(r => r.Status == TestStatus.Fail) == true);
        var skipped = items.Count(i => i.State == SurveyUnitState.Skipped);
        var open = items.Count(i => i.IsOpen);
        SummaryText = string.Join(" · ", new[]
        {
            $"{done.Count} completed" + (failed > 0 ? $" ({failed} with failures)" : ""),
            $"{skipped} skipped",
            $"{open} not tested"
        });
    }
}

/// <summary>One unit on the survey's rail (and in its summary): the unit, where it stands and what came of it.</summary>
public sealed partial class SurveyUnitRow : ObservableObject
{
    public SurveyUnitRow(SurveyUnit item) => _item = item;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StateText), nameof(BadgeKind), nameof(Outcome))]
    private SurveyUnit _item;

    public int UnitId => Item.Unit.id ?? 0;

    public string Label => ExportService.UnitLabel(Item.Unit);

    /// <summary>"X-Ray · Room 3 · S/N 1234".</summary>
    public string Detail => string.Join(" · ", new[]
    {
        Modalities.Normalize(Item.Unit.Modality) ?? Item.Unit.Modality,
        string.IsNullOrWhiteSpace(Item.Unit.Room) ? null : $"Room {Item.Unit.Room}",
        string.IsNullOrWhiteSpace(Item.Unit.SerialNumber) ? null : $"S/N {Item.Unit.SerialNumber}"
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public string StateText => Item.State switch
    {
        SurveyUnitState.InProgress => "In progress",
        SurveyUnitState.Completed => "Completed",
        SurveyUnitState.Signed => "Signed",
        SurveyUnitState.Skipped => "Skipped",
        _ => "To do"
    };

    /// <summary>The chip's style class for <see cref="StateText"/>.</summary>
    public string BadgeKind => Item.State switch
    {
        SurveyUnitState.InProgress => StatusBadgeCell.Pending,
        SurveyUnitState.Completed => StatusBadgeCell.Accent,
        SurveyUnitState.Signed => StatusBadgeCell.Pass,
        SurveyUnitState.Skipped => StatusBadgeCell.Warning,
        _ => StatusBadgeCell.Neutral
    };

    /// <summary>"12 passed · 1 failed", "Skipped: room in use", "Draft from 2026-12-08" or the due state ("Due in 5 days").</summary>
    public string Outcome => Item.State switch
    {
        SurveyUnitState.Completed or SurveyUnitState.Signed => SiteSurvey.CountsText(Item.Session),
        SurveyUnitState.Skipped => $"Skipped: {Item.SkipReason}",
        SurveyUnitState.InProgress => $"Draft from {Item.Session?.TestDateDisplay}",
        _ => Item.Due?.StateText ?? string.Empty
    };
}
