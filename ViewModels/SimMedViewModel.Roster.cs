using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// The session roster (SMD.13): the trainees and their roles, listed in Prepare (the same list Plan › Runs saves with each run),
/// a rotation that moves every role on to the next person, a rotation timer, and the option to rotate after each saved run.
/// The time of each rotation is kept with the run as time entries (shared block 20) when a staff account saves it.
/// </summary>
public sealed partial class SimMedViewModel
{
    private readonly TimeTracker _rotationTime = new();
    private DateTime _rotationStarted;
    private int _rotationNumber = 1;

    /// <summary>Minutes between role rotations (the timer's length).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RotationText), nameof(IsRotationDue))]
    private decimal? _rotationMinutes = 10;

    /// <summary>Rotate the roles each time a run is saved (on by default).</summary>
    [ObservableProperty] private bool _rotateAfterSave = true;

    /// <summary>"Rotation 2 · next in 06:40", or "Time to rotate roles".</summary>
    public string RotationText => IsRotationDue
        ? $"Rotation {_rotationNumber} · time to rotate roles"
        : $"Rotation {_rotationNumber} · next in {SimMedText.Clock(RotationSecondsLeft)}";

    public bool IsRotationDue => RotationMinutes is > 0 && RotationSecondsLeft <= 0;

    private double RotationSecondsLeft => (double)(RotationMinutes ?? 0) * 60 - (_wallClock() - _rotationStarted).TotalSeconds;

    private void StartRotationClock()
    {
        _rotationStarted = _wallClock();
        _rotationTime.Switch(RotationPart, _rotationStarted);
    }

    private string RotationPart => $"Rotation {_rotationNumber}";

    /// <summary>Moves every role on to the next trainee (the last one's role goes to the first) and restarts the timer.</summary>
    [RelayCommand]
    private void RotateRoles()
    {
        var people = RunTrainees.Where(t => t.ToTrainee() is not null).ToList();
        if (people.Count >= 2)
        {
            var roles = people.Select(t => t.Role).ToList();
            for (var i = 0; i < people.Count; i++) people[i].Role = roles[(i - 1 + roles.Count) % roles.Count];
        }
        _rotationNumber++;
        StartRotationClock();
        if (people.Count >= 2 && !IsDisposed)
            Physiology.Record("Roles rotated: " + string.Join(", ", people.Select(t => $"{t.Role ?? "no role"}: {t.ToTrainee()!.DisplayName}")));
        OnPropertyChanged(nameof(RotationText));
        OnPropertyChanged(nameof(IsRotationDue));
    }

    /// <summary>Called every tick: the timer text.</summary>
    private void TickRoster()
    {
        OnPropertyChanged(nameof(RotationText));
        OnPropertyChanged(nameof(IsRotationDue));
    }

    /// <summary>After a run is saved: its rotation time goes with it (staff accounts), then the roles rotate when asked.</summary>
    private void AfterRunSaved(int runId)
    {
        var spans = _rotationTime.Drain(_wallClock());
        if (SimMedAccess.IsStaff(GlobalConfig.currentUser))
        {
            try
            {
                TimeEntries.Add("SimMedRuns", runId, spans);
            }
            catch (Microsoft.Data.Sqlite.SqliteException e)
            {
                Services.LogService.Warn("Sim Med rotation time not saved", e);
            }
            catch (InvalidOperationException e)
            {
                Services.LogService.Warn("Sim Med rotation time not saved", e);
            }
            catch (UnauthorizedAccessException e)
            {
                Services.LogService.Warn("Sim Med rotation time not saved", e);
            }
        }
        if (RotateAfterSave) RotateRoles();
    }

    /// <summary>Seconds of each rotation saved with a run (for the review), or none.</summary>
    internal static IReadOnlyList<(string Part, int Seconds)> RotationTimes(int runId)
    {
        try
        {
            return TimeEntries.ByPart(TimeEntries.For("SimMedRuns", runId));
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return [];
        }
    }
}
