using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Plan › Runs (D152): the run being recorded (team label, trainees, notes; Save run, New run) and the saved runs the
/// signed-in account may see (<see cref="SimMedAccess.CanSee"/>): every run for physicists and administrators, a client
/// account's own runs and the runs it took part in ("My sim runs").
/// </summary>
public sealed partial class SimMedViewModel
{
    public static readonly IReadOnlyList<string> TraineeRoles = ["Lead", "Airway", "Breathing", "Circulation", "Drugs", "Scribe", "Observer"];

    private readonly SimRunRecorder _recorder = new();

    /// <summary>The saved scenario the current run started from, so the run links to it; null for a built-in or none.</summary>
    private int? _runScenarioId;

    [ObservableProperty] private string _runTeamLabel = string.Empty;
    [ObservableProperty] private string _runNotes = string.Empty;
    [ObservableProperty] private string _runStatusText = string.Empty;
    [ObservableProperty] private string _runMessage = string.Empty;

    public ObservableCollection<TraineeRow> RunTrainees { get; } = [];

    /// <summary>The accounts a trainee can be linked to, after "Typed name".</summary>
    public IReadOnlyList<AccountChoice> Accounts { get; private set; } = [AccountChoice.None];

    public BulkObservableCollection<SavedRunRow> SavedRuns { get; } = new();

    public bool HasSavedRuns => SavedRuns.Count > 0;

    /// <summary>"My sim runs" for a client account, "Saved runs" for staff.</summary>
    public string SavedRunsTitle => SimMedAccess.IsStaff(GlobalConfig.currentUser) || GlobalConfig.currentUser is null ? "Saved runs" : "My sim runs";

    /// <summary>Puts the saved drugs and comorbidities into the libraries; without a database the built-ins alone.</summary>
    private static void LoadLibraries() => SimMedStore.LoadLibrariesIfAny();

    private void BuildRuns()
    {
        _recorder.Start(Physiology);
        Accounts = [AccountChoice.None, .. SimMedStore.AccountsIfAny().Select(a => new AccountChoice(a.Id, a.Name))];

        AddTrainee();
        StartRotationClock();
        RefreshSavedRuns();
    }

    [RelayCommand]
    private void AddTrainee() => RunTrainees.Add(new TraineeRow(Accounts, r => RunTrainees.Remove(r)));

    /// <summary>Saves the run so far and starts a new one (team label and trainees stay; the notes are cleared).</summary>
    [RelayCommand]
    private void SaveRun()
    {
        if (!IsDisposed) SaveCurrentRun();
    }

    /// <summary>Saves the run so far and starts a new one; the saved run's id, or null when it wasn't saved (RunMessage says why).</summary>
    private int? SaveCurrentRun()
    {
        if (GlobalConfig.currentUser is null)
        {
            RunMessage = SimMedAccess.SignInMessage;
            return null;
        }

        NoteRunForRecording();   // SMD.17: the run's events map onto a session recording through the engine's clock
        var run = _recorder.Finish(Physiology, _runScenarioId);
        run.TeamLabel = RunTeamLabel;
        run.Notes = RunNotes;
        run.Trainees = RunTrainees.Select(t => t.ToTrainee()).OfType<SimRunTrainee>().ToList();
        int id;
        try
        {
            id = SimMedStore.Save(run);
        }
        catch (UnauthorizedAccessException e)
        {
            RunMessage = "The run wasn't saved: " + e.Message;
            return null;
        }

        RunMessage = $"Saved \"{run.Title}\" ({SimMedText.Clock(run.DurationSeconds)}). A new run has started.";
        RunNotes = string.Empty;
        AfterRunSaved(id);   // SMD.13: rotation time with the run, then rotate the roles
        _recorder.Start(Physiology);
        RefreshSavedRuns();
        UpdateRunStatus();
        return id;
    }

    /// <summary>Starts a new run without saving the current one.</summary>
    [RelayCommand]
    private void NewRun()
    {
        if (IsDisposed) return;
        _recorder.Start(Physiology);
        _runScenarioId = null;
        RunMessage = "A new run has started. The previous one wasn't saved.";
        UpdateRunStatus();
    }

    private int? _confirmDeleteRunId;

    /// <summary>Deletes a saved run on the second click (the first asks), as deleting can't be undone.</summary>
    [RelayCommand]
    private void DeleteRun(SavedRunRow? row)
    {
        if (row is null) return;
        if (_confirmDeleteRunId != row.Id)
        {
            _confirmDeleteRunId = row.Id;
            RunMessage = $"Delete \"{row.Title}\" ({row.When})? It can't be undone. Click Delete again to delete it.";
            return;
        }

        _confirmDeleteRunId = null;
        try
        {
            SimMedStore.DeleteRun(row.Id);
            RunMessage = $"Deleted \"{row.Title}\".";
        }
        catch (UnauthorizedAccessException e)
        {
            RunMessage = e.Message;
        }

        RefreshSavedRuns();
    }

    private void RefreshSavedRuns()
    {
        var runs = SimMedStore.RunsIfAny();
        SavedRuns.ReplaceAll(runs.Select(r => new SavedRunRow(r, SimMedAccess.CanDelete(r.OwnerUserId))));
        OnPropertyChanged(nameof(HasSavedRuns));
        OnPropertyChanged(nameof(SavedRunsTitle));
        RefreshTraineeChoices();
    }

    /// <summary>Called by <see cref="Tick"/>: one trend sample a second and the status line.</summary>
    private void RecordRun()
    {
        _recorder.Sample(Physiology);
        UpdateRunStatus();
    }

    private void UpdateRunStatus()
    {
        var events = _recorder.Events(Physiology).Count;
        RunStatusText = $"Recording since {_recorder.StartedAt.ToLocalTime():HH:mm} · {SimMedText.Clock(_recorder.Duration(Physiology))} · " +
                        (events == 1 ? "1 event" : $"{events} events");
    }

    /// <summary>A scenario starting begins a new run, linked to the saved scenario it came from (null for a built-in).</summary>
    private void StartRunForScenario(int? savedScenarioId)
    {
        _recorder.Start(Physiology);
        _runScenarioId = savedScenarioId;
        RunMessage = "A new run started with the scenario.";
    }
}
