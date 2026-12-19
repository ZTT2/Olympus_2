using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus.Look;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>
/// The plain words and tones of the Daily QC page (DQC-05, DQC-08): one colour per meaning, Due = info, Missed = warn, Outside
/// range = bad, Done = ok, and the review pills of a technologist's record (DQC-06).
/// </summary>
public static class DailyQcWords
{
    public const string Outside = "Outside range";
    public const string Done = "Done";
    public const string Logged = "Logged";
    public const string Missed = "Missed";
    public const string NoRange = "Logged, no range";
    public const string Waiting = "Waiting for review";

    /// <summary>The allowed range in plain words: "-7 to 7 HU", "up to 6 HU", or "Logged, no range".</summary>
    public static string Range(QcCheck check) => (check.LowLimit, check.HighLimit) switch
    {
        (not null, not null) => $"{check.LowLimit} to {check.HighLimit} {check.Units}".Trim(),
        (not null, null) => $"at least {check.LowLimit} {check.Units}".Trim(),
        (null, not null) => $"up to {check.HighLimit} {check.Units}".Trim(),
        _ => NoRange
    };

    /// <summary>A recorded value with its unit, or "Logged" for a record without a value.</summary>
    public static string Value(QcRecord record, QcCheck check) =>
        record.Value is { } v ? $"{v.ToString("0.###", CultureInfo.CurrentCulture)} {check.Units}".Trim() : Logged;

    /// <summary>The result of a record: Outside range (bad), Done (ok), or Logged (ok) for a check without a range.</summary>
    public static (string Text, string Tone) Result(QcRecord record) => record.Status switch
    {
        QualityControl.Fail => (Outside, StatusBadgeCell.Bad),
        QualityControl.Pass => (Done, StatusBadgeCell.Ok),
        _ => (Logged, StatusBadgeCell.Ok)
    };

    /// <summary>The review pill of a technologist's record; null for a staff record (nothing to review).</summary>
    public static (string Text, string Tone)? Review(QcRecord record) => record.ReviewState switch
    {
        null => null,
        ClientWrites.AwaitingReview => (Waiting, StatusBadgeCell.Info),
        QualityControl.Rejected => ("Rejected", StatusBadgeCell.Bad),
        _ => ("Reviewed", StatusBadgeCell.Ok)
    };
}

/// <summary>A unit of the Today list: its label, how many of its checks are done, and its rows (none: no checks set up yet).</summary>
public sealed class DailyQcUnitGroup(QcTodayUnit unit, IReadOnlyList<DailyQcRow> rows)
{
    public Units Unit => unit.Unit;
    public string Label => unit.Label;
    public IReadOnlyList<DailyQcRow> Rows => rows;
    public bool HasChecks => rows.Count > 0;
    public string EmptyTitle => $"No checks set up for {Units.MakeModelLabel(unit.Unit)} yet";

    /// <summary>The unit's QC hold (QC.14), read-only here: only staff set or clear it.</summary>
    public bool HasHold => unit.Hold is not null;
    public string HoldText => unit.Hold?.Text ?? string.Empty;
}

/// <summary>
/// One check of the Today list (DQC-02): its range, a value box while it still needs a value, and its pills. Recording updates
/// the row in place (<see cref="Show"/>, DQC-03). A value outside the range shows the next step (DQC-07).
/// </summary>
public sealed partial class DailyQcRow : ObservableObject, Olympus_2.Services.IReadingEntrySource
{
    public DailyQcRow(QcTodayCheck item, string unitLabel)
    {
        Check = item.Check;
        State = item.State;
        UnitLabel = unitLabel;
        Previous = item.Previous;
        Show(item.Latest);
    }

    string? Olympus_2.Services.IReadingEntrySource.EntryUnit => Check.HasLimits ? Check.Units.NullIfBlank() : null;

    double? Olympus_2.Services.IReadingEntrySource.EntryPrevious => Previous?.Value;

    /// <summary>QC.16: the last record before this period (yesterday's value for a daily check), or null.</summary>
    public QcRecord? Previous { get; }

    /// <summary>The last value as the box takes it: the number, or the note of a check recorded without one.</summary>
    public string? PreviousInput => Previous is { } p
        ? p.Value?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? (Check.HasLimits ? null : p.Notes.NullIfBlank())
        : null;

    /// <summary>Quick fill shows while the row takes a value, the box is empty and there is a last value to copy.</summary>
    public bool CanQuickFill => NeedsValue && string.IsNullOrWhiteSpace(Input) && PreviousInput is not null;

    /// <summary>"Same as last: 0.4".</summary>
    public string QuickFillText => ClientText.Format("Qc.SameAsLast", PreviousInput);

    /// <summary>Copies the last value into the box (Enter then records it). False when there is none.</summary>
    public bool QuickFill()
    {
        if (PreviousInput is not { } last || !NeedsValue) return false;
        Input = last;
        return true;
    }

    [RelayCommand]
    private void QuickFillValue() => QuickFill();


    partial void OnInputChanged(string? value) => OnPropertyChanged(nameof(CanQuickFill));

    partial void OnLatestChanged(QcRecord? value) => OnPropertyChanged(nameof(CanQuickFill));

    public QcCheck Check { get; }

    private QcProcedureCard? _procedure;

    /// <summary>The check's procedure card (QC.13): its steps and reference photo, folded under the row.</summary>
    public QcProcedureCard Procedure => _procedure ??= new QcProcedureCard(Check);

    public QcDueState State { get; }
    public string UnitLabel { get; }
    public string Name => Check.Name;
    public string Hint => Check.Frequency == QcCheck.Weekly ? "Weekly" : string.Empty;
    public bool HasHint => Hint.Length > 0;
    public string RangeText => DailyQcWords.Range(Check);
    public string Placeholder => Check.HasLimits ? Check.Units ?? ClientText.Get("Qc.Value") : ClientText.Get("Qc.ValueOrNote");

    /// <summary>The newest record of the check's period, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsValue), nameof(StatusText), nameof(StatusTone), nameof(ValueText), nameof(ReviewText),
        nameof(ReviewTone), nameof(HasReview), nameof(IsOutside), nameof(OutsideMessage))]
    private QcRecord? _latest;

    /// <summary>What the technologist types: a number, or for a check without a range, a note.</summary>
    [ObservableProperty] private string? _input;

    /// <summary>Why the last Record did nothing ("Type a value"), shown under the box.</summary>
    [ObservableProperty] private string? _problem;

    /// <summary>
    /// The row still takes a value: nothing recorded in its period and it is due (or missed), or its record was rejected or is
    /// outside the range (record it again).
    /// </summary>
    public bool NeedsValue => Latest is null ? State != QcDueState.NotDue : Latest.IsRejected || Latest.Status == QualityControl.Fail;

    public bool IsOutside => Latest?.Status == QualityControl.Fail;

    public string ValueText => Latest is { } r ? DailyQcWords.Value(r, Check) : string.Empty;

    public string StatusText => Latest is { } r ? DailyQcWords.Result(r).Text : State switch
    {
        QcDueState.Missed => ClientText.Get(Check.Frequency == QcCheck.Weekly ? "Qc.MissedLastWeek" : "Qc.Missed"),
        QcDueState.NotDue => ClientText.Get("Qc.NotDueToday"),
        _ => ClientText.Get(Check.Frequency == QcCheck.Weekly ? "Qc.DueThisWeek" : "Qc.DueToday")
    };

    public string StatusTone => Latest is { } r ? DailyQcWords.Result(r).Tone : State switch
    {
        QcDueState.Missed => StatusBadgeCell.Warn,
        QcDueState.NotDue => StatusBadgeCell.Neutral,
        _ => StatusBadgeCell.Info
    };

    public string? ReviewText => Latest is { } r ? DailyQcWords.Review(r)?.Text : null;
    public string ReviewTone => Latest is { } r ? DailyQcWords.Review(r)?.Tone ?? StatusBadgeCell.Neutral : StatusBadgeCell.Neutral;
    public bool HasReview => ReviewText is not null;

    /// <summary>The next step after a value outside the range (DQC-07); null while inside.</summary>
    public string? OutsideMessage => IsOutside && Latest is { } r
        ? $"{DailyQcWords.Value(r, Check)} is outside {RangeText}. Repeat the check once. If it is still outside, tell your physicist before scanning patients."
        : null;

    /// <summary>Shows a record of this check (the one just recorded, DQC-03): the pills, the value and the next step follow.</summary>
    public void Show(QcRecord? record)
    {
        Latest = record;
        Input = null;
        Problem = null;
    }
}

/// <summary>A row of the My records tab: a technologist's record with its result and review pills (DQC-06).</summary>
public sealed class DailyQcRecordRow(QcTodayRecord item)
{
    public string Title => $"{item.UnitLabel} · {item.Check.Name}";
    public string Detail => $"{item.Record.Performed.ToString("ddd d MMM", CultureInfo.CurrentCulture)} · {DailyQcWords.Value(item.Record, item.Check)}"
                            + (string.IsNullOrWhiteSpace(item.Record.PerformedBy) ? "" : $" · by {item.Record.PerformedBy}");
    public string ResultText => DailyQcWords.Result(item.Record).Text;
    public string ResultTone => DailyQcWords.Result(item.Record).Tone;
    public string ReviewText => DailyQcWords.Review(item.Record)?.Text ?? string.Empty;
    public string ReviewTone => DailyQcWords.Review(item.Record)?.Tone ?? StatusBadgeCell.Neutral;
    public string? ReviewNote => item.Record.ReviewNote;
    public bool HasReviewNote => !string.IsNullOrWhiteSpace(ReviewNote);
}
