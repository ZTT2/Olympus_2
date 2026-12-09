using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>A CBT section a reading can link to; <see cref="None"/> removes the link.</summary>
public sealed record CbtReadingChoice(int? Id, string Path)
{
    public static readonly CbtReadingChoice None = new(null, "No reading");

    public override string ToString() => Path;
}

/// <summary>
/// One expected action of the summary (SMD-09): what, in which phase, its state as a pill, and for a missed or late one the CBT section to
/// read before the next session (saved as soon as it is chosen).
/// </summary>
public sealed partial class SummaryExpectationRow : ObservableObject
{
    private readonly Action<SummaryExpectationRow, CbtReadingChoice>? _link;
    private bool _loading;

    public SummaryExpectationRow(ExpectationResult result, IReadOnlyList<CbtReadingChoice> choices, CbtReadingChoice current,
        Action<SummaryExpectationRow, CbtReadingChoice>? link)
    {
        Result = result;
        Choices = choices;
        _link = link;
        _loading = true;
        _reading = current;
        _loading = false;
    }

    public ExpectationResult Result { get; }

    public string Action => Result.ActionName;

    public string Phase => Result.PhaseName;

    /// <summary>"Met", "Late" or "Missed" (a word, never colour alone).</summary>
    public string StateText => Result.State switch
    {
        ExpectationState.Met => "Met",
        ExpectationState.Late => "Late",
        ExpectationState.Missed => "Missed",
        _ => "Due",
    };

    public string Tone => Result.State switch
    {
        ExpectationState.Met => "Ok",
        ExpectationState.Late => "Warn",
        ExpectationState.Missed => "Bad",
        _ => "Neutral",
    };

    /// <summary>A missed or late expectation offers Link CBT Reading… (when the account may change the run and sees CBT).</summary>
    public bool CanLink => _link is not null && Result.State is ExpectationState.Late or ExpectationState.Missed;

    public IReadOnlyList<CbtReadingChoice> Choices { get; }

    /// <summary>The CBT section linked to this expectation; choosing one saves it.</summary>
    [ObservableProperty] private CbtReadingChoice _reading;

    partial void OnReadingChanged(CbtReadingChoice value)
    {
        if (!_loading) _link?.Invoke(this, value ?? CbtReadingChoice.None);
    }
}

/// <summary>
/// The end-of-run summary in a side sheet (SMD-09): opened by End and Save Run with the run just saved. Duration, expectations met, late
/// and missed as pills, the team, trainees and notes, then Debrief PDF and Events CSV (the page's commands); each missed or late expectation
/// can link a CBT section (<see cref="SimRunReadings"/>), shown again in Plan, Review, so trainees know what to read before the next session.
/// </summary>
public sealed partial class RunSummaryViewModel : ObservableObject
{
    public RunSummaryViewModel(SimRunRecord run, IReadOnlyList<ExpectationResult> expectations, IReadOnlyList<CbtReadingChoice> sections,
        IReadOnlyList<SimRunReading> readings, bool canLink)
    {
        ArgumentNullException.ThrowIfNull(run);
        Run = run;
        var choices = new List<CbtReadingChoice> { CbtReadingChoice.None };
        choices.AddRange(sections);
        Rows = expectations.Select(e =>
        {
            var linked = readings.FirstOrDefault(r => r.ActionKey == e.ActionKey) is { NodeId: { } node }
                ? choices.FirstOrDefault(c => c.Id == node) ?? CbtReadingChoice.None : CbtReadingChoice.None;
            return new SummaryExpectationRow(e, choices, linked, canLink && sections.Count > 0 ? Link : null);
        }).ToList();
    }

    public SimRunRecord Run { get; }

    public IReadOnlyList<SummaryExpectationRow> Rows { get; }

    public bool HasExpectations => Rows.Count > 0;

    /// <summary>"Motorcycle crash · 14:32" for the sheet's lead.</summary>
    public string Lead => string.Create(CultureInfo.CurrentCulture, $"{Run.Title} · {SimMedText.Clock(Run.DurationSeconds)}");

    public string MetText => Count(ExpectationState.Met) + " met";

    public string LateText => Count(ExpectationState.Late) + " late";

    public string MissedText => Count(ExpectationState.Missed) + " missed";

    public string TeamText => string.IsNullOrWhiteSpace(Run.TeamLabel) ? "No team label" : Run.TeamLabel!;

    public string TraineesText => Run.Trainees.Count == 0 ? "No trainees named"
        : string.Join(", ", Run.Trainees.Select(t => string.IsNullOrWhiteSpace(t.Role) ? t.DisplayName : $"{t.DisplayName} ({t.Role})"));

    public string NotesText => string.IsNullOrWhiteSpace(Run.Notes) ? "No notes" : Run.Notes!;

    /// <summary>Why a link was not saved, or the last link saved.</summary>
    [ObservableProperty] private string _message = string.Empty;

    private const string NotLinked = "The reading wasn't linked: ";

    private string Count(ExpectationState state) => Rows.Count(r => r.Result.State == state).ToString(CultureInfo.CurrentCulture);

    private void Link(SummaryExpectationRow row, CbtReadingChoice choice)
    {
        try
        {
            SimRunReadings.Set(Run.Id, row.Result.ActionKey, choice.Id);
            Message = choice.Id is null ? $"No reading for {row.Action}." : $"Linked \"{choice.Path}\" to {row.Action}.";
        }
        catch (UnauthorizedAccessException e)
        {
            Message = NotLinked + e.Message;
        }
        catch (InvalidOperationException e)
        {
            Message = NotLinked + e.Message;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("A sim run's CBT reading could not be saved", e);
            Message = NotLinked + "the database could not be written.";
        }
    }

    /// <summary>The account may link readings: it may change the run and use CBT (staff; client accounts never see CBT).</summary>
    public static bool AccountCanLink(SimRunRecord run) =>
        SimMedAccess.CanEdit(run.OwnerUserId) && GlobalConfig.currentUser?.CanUseEducationApplications != false;
}
