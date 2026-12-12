using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>One point of the console's trends (Plan › Timeline): seconds into the run and three vitals.</summary>
public readonly record struct TrendPoint(double Seconds, int HeartRate, int Systolic, int SpO2);

/// <summary>Something the instructor can schedule from Plan (a rhythm or a complication).</summary>
public sealed record ScheduleChoice(string Name, Action<PatientPhysiology> Run);

/// <summary>Prepare and Plan: scenarios, the phase bar, the event log, trends, the score, scheduling and the review.</summary>
public sealed partial class SimMedViewModel
{
    public IReadOnlyList<Scenario> Scenarios => BuiltInScenarios.All;
    [ObservableProperty] private Scenario _selectedScenario = BuiltInScenarios.All[0];
    public IReadOnlyList<PhaseRow> SelectedScenarioPhases =>
        Enumerable.Range(0, SelectedScenario.Phases.Count).Select(i => SimMedText.Phase(SelectedScenario, i)).ToList();

    partial void OnSelectedScenarioChanged(Scenario value)
    {
        OnPropertyChanged(nameof(SelectedScenarioPhases));
        OnPropertyChanged(nameof(RunPrimaryTip));
        RunDifficulty = value.Difficulty ?? SimDifficulty.Standard;
        ScenarioToolsChanged();
    }

    // Phase bar
    [ObservableProperty] private bool _hasScenario;
    [ObservableProperty] private string _scenarioName = "";
    [ObservableProperty] private string _phaseText = "";
    [ObservableProperty] private string _nextTriggerText = "";
    public IReadOnlyList<string> PhaseNames => Physiology.Scenario?.Scenario.Phases.Select((p, i) => $"{i + 1}. {p.Name}").ToList() ?? [];
    public BulkObservableCollection<ExpectationRow> PhaseExpectations { get; } = [];

    // Event log, review, trends, score
    public BulkObservableCollection<EventRow> EventLog { get; } = [];
    public BulkObservableCollection<ExpectationRow> ReviewExpectations { get; } = [];
    public BulkObservableCollection<EventRow> ReviewTeamEvents { get; } = [];
    public List<TrendPoint> Trend { get; } = [];
    [ObservableProperty] private long _drawVersion;
    [ObservableProperty] private string _runClock = "00:00";
    [ObservableProperty] private string _nextStepText = "Nothing scheduled";

    // Scheduling
    public IReadOnlyList<ScheduleChoice> ScheduleChoices { get; } =
        CardiacRhythms.All.Select(r => new ScheduleChoice("Rhythm: " + r.Name, p => p.SetRhythm(r.Rhythm)))
            .Concat(Complications.All.Select(c => new ScheduleChoice("Complication: " + c.Name, p => p.StartComplication(c.Kind))))
            .ToList();
    [ObservableProperty] private ScheduleChoice? _selectedScheduleChoice;
    [ObservableProperty] private VitalsTransition _scheduleDelay = VitalsTransition.TwoMinutes;
    public IReadOnlyList<VitalsTransition> ScheduleDelays { get; } = VitalsTransition.All.Skip(1).ToList();
    public BulkObservableCollection<string> ScheduledRows { get; } = [];

    private void BuildPlan()
    {
        SelectedScheduleChoice = ScheduleChoices.First(c => c.Name == "Rhythm: VT with a pulse");
    }

    [RelayCommand]
    private void StartScenario()
    {
        if (IsDisposed) return;
        if (IsTimeOut) ToggleTimeOut();   // a new scenario never starts frozen
        Physiology.StartScenario(SelectedScenario, RunDifficulty);
        ResetTeachingForRun();
        ResetOrdersForRun();
        MarkScenarioRunning(true);
        RunStage = SimMedRunStage.Running;
        StartRunForScenario(SelectedSavedScenarioId);
        LoadPatientFields(Physiology.Patient);
        Load(Monitor.Target);
        ActivePreset = null;
        IsDirty = false;
        OnPropertyChanged(nameof(PhaseNames));
        Workspace = SimMedWorkspace.Run;
        Tick();
    }

    [RelayCommand]
    private void AddScheduledStep()
    {
        if (IsDisposed || SelectedScheduleChoice is not { } c) return;
        Physiology.Schedule(ScheduleDelay.Seconds, c.Name, c.Run);
        Tick();
    }

    private int _seenEvents = -1;
    private double _lastTrend = double.NegativeInfinity;

    /// <summary>
    /// Brings the console up to date with the engine (every command does after acting): values in place, lists when the
    /// event log has grown. Everything is refreshed, shown or not.
    /// </summary>
    public void Tick() => Tick(onScreenOnly: false);

    /// <summary>
    /// The page's clock, ten times a second (SMD-04): as <see cref="Tick()"/>, but the rows only a hidden workspace shows
    /// (the pumps, Assess's complications and comorbidities, Plan's scheduled steps) wait until it is on screen again
    /// (<see cref="RefreshShownLists"/>). What is on screen is refreshed exactly as by <see cref="Tick()"/>.
    /// </summary>
    public void TickOnScreen() => Tick(onScreenOnly: true);

    private void Tick(bool onScreenOnly)
    {
        var p = Physiology;
        RunClock = SimMedText.Clock(p.Seconds);
        RecordRun();
        TickRecording();   // SMD.17
        RefreshTreat(pumps: !onScreenOnly || ArePumpsOnScreen);
        RefreshAssess(lists: !onScreenOnly || IsAssessOnScreen);
        if (IsDevicesMode) RefreshRigs();
        RefreshRemote();
        TickTeaching();
        TickOrders();

        if (p.Seconds - _lastTrend >= 1 || Trend.Count == 0)
        {
            _lastTrend = p.Seconds;
            Trend.Add(new TrendPoint(p.Seconds, p.Current.HeartRate, p.Current.ArtSystolic, p.Current.SpO2));
            if (Trend.Count > 7200) Trend.RemoveAt(0);
        }

        if (_seenEvents != p.Events.Count)
        {
            AppendEvents(p.Events);
            _seenEvents = p.Events.Count;
            var recent = p.Events.Reverse().Take(200).ToList();
            TeamLog.ReplaceAll(recent.Where(e => e.Kind is SimEventKind.Assessed or SimEventKind.TeamDecision).Take(30).Select(EventRow.Of));
            _reviewStale = true;
            OnPropertyChanged(nameof(PhaseNames));
        }

        var expectations = LiveExpectations();
        if (IsPlanOnScreen) RefreshLiveReview(expectations);
        if (p.Scenario is { } run)
        {
            HasScenario = true;
            ScenarioName = run.Scenario.Name;
            PhaseText = $"Phase {run.PhaseIndex + 1} of {run.Scenario.Phases.Count}: {run.Phase.Name}";
            NextTriggerText = run.NextTimedTrigger(p.Seconds) is { } next
                ? $"Moves to {next.PhaseName} in {SimMedText.Clock(next.InSeconds)} unless the team acts"
                : "No timed trigger in this phase";
            var current = expectations.Where(e => e.Phase == run.PhaseIndex || e.State == ExpectationState.Missed).Select(ExpectationRow.Of).ToList();
            if (!current.SequenceEqual(PhaseExpectations)) PhaseExpectations.ReplaceAll(current);
        }
        else HasScenario = false;

        var scheduled = p.Scheduled.OrderBy(s => s.At).ToList();
        NextStepText = scheduled.Count == 0 ? "Nothing scheduled" : $"Next: {scheduled[0].Label} in {SimMedText.Clock(scheduled[0].At - p.Seconds)}";
        if (!onScreenOnly || IsPlanOnScreen) RefreshScheduledRows(scheduled);
        DrawVersion++;
    }

    /// <summary>Plan's list of scheduled steps.</summary>
    private void RefreshScheduledRows(IEnumerable<ScheduledStep>? scheduled = null)
    {
        var rows = (scheduled ?? Physiology.Scheduled.OrderBy(s => s.At)).Select(s => $"{s.Label} · at {SimMedText.Clock(s.At)}").ToList();
        if (!rows.SequenceEqual(ScheduledRows)) ScheduledRows.ReplaceAll(rows);
    }

    private bool _reviewStale = true;

    /// <summary>Plan is on screen, here or in its own window: only then does its review of the live run follow every tick (SMD-04).</summary>
    private bool IsPlanOnScreen => Workspace == SimMedWorkspace.Plan || IsPlanOut;

    /// <summary>Plan, Review of the run going on now: its expected actions and team events (a saved run under review stays as it is).</summary>
    private void RefreshLiveReview(IReadOnlyList<ExpectationResult>? expectations = null)
    {
        if (ReviewedRun is not null) return;
        var p = Physiology;
        if (_reviewStale)
        {
            _reviewStale = false;
            ReviewTeamEvents.ReplaceAll(p.Events.Where(e => e.Kind is SimEventKind.Assessed or SimEventKind.TeamDecision || e.Lane == SimEventLane.Phase)
                .Select(EventRow.Of));
        }

        var review = (expectations ?? LiveExpectations()).Select(ExpectationRow.Of).ToList();
        if (!review.SequenceEqual(ReviewExpectations)) ReviewExpectations.ReplaceAll(review);
    }

    /// <summary>
    /// The event log, newest first, for the whole run (SMD-05): new events go in at the top instead of the list being rebuilt;
    /// it is rebuilt only when the engine's log is shorter than what is shown (a new patient) or after Back to the live run.
    /// </summary>
    private void AppendEvents(IReadOnlyList<SimEvent> events)
    {
        if (_seenEvents < 0 || events.Count < EventLog.Count || _seenEvents != EventLog.Count)
        {
            EventLog.ReplaceAll(events.Reverse().Select(EventRow.Of));
            return;
        }

        for (var i = _seenEvents; i < events.Count; i++) EventLog.Insert(0, EventRow.Of(events[i]));
    }
}
