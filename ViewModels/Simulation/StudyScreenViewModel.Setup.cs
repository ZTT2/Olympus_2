using System;
using Avalonia.Threading;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Set-up (step 6.5a): the study's sections (<see cref="Setup"/>), editable only in Draft and autosaved one second after the last
/// change (<see cref="DraftAutosave{T}"/>, not audited) and when the screen is left or the study is acquired. Otherwise the sections
/// are read-only: while Running with "Cancel to change settings", when acquired with <b>Duplicate to Change…</b> (a new Draft with
/// the same settings). No workspace restarts a job on an edit.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>The read-only note while the study runs (plan §3.0).</summary>
    public const string RunningLockText = "Cancel to change settings";

    /// <summary>The read-only note of an acquired study (Duplicate to Change… beside it).</summary>
    public const string AcquiredLockText = "This study has been acquired, so its set-up can't change.";

    /// <summary>The set-up when the study's simulated unit can't be read.</summary>
    public const string NoSetupText = "The set-up can't be shown: the study's saved copy of its simulated unit can't be read.";

    /// <summary>The hint under the set-up estimate in every workspace (<c>SetupEstimateView</c>, the Notebook's §2 line).</summary>
    public const string EstimateHint = "Approximate: the time comes from a short benchmark of this computer; the dose is a simulated CTDIvol, not a measurement.";

    /// <summary>How often the set-up's autosave looks whether its wait has passed.</summary>
    private static readonly TimeSpan SetupTick = TimeSpan.FromMilliseconds(250);

    private DraftAutosave<SimulatedStudy>? _setupAutosave;
    private DispatcherTimer? _setupTimer;

    /// <summary>The study as last read (its snapshots and stored set-up), or null before the first read or when it is gone.</summary>
    private SimulatedStudy? _stored;

    /// <summary>The study's simulated unit (from its snapshot), or null when it can't be read.</summary>
    private SimulatedUnitDefinition? _unit;

    /// <summary>The Set-up sections (Technique, Geometry, Detector, Physics, Placement).</summary>
    public StudySetupViewModel Setup { get; }

    /// <summary>The set-up is read-only (any state but Draft).</summary>
    public bool IsSetupLocked => !IsMissing && State != SimulatedStudyState.Draft;

    /// <summary>The note over read-only sections: "Cancel to change settings" while Running, otherwise the acquired note.</summary>
    public string SetupLockText => State == SimulatedStudyState.Running ? RunningLockText : AcquiredLockText;

    /// <summary>Duplicate to Change… shows over the read-only sections of an acquired study (Complete, Failed, Interrupted).</summary>
    public bool ShowsDuplicateToChange => IsSetupLocked && State != SimulatedStudyState.Running;

    /// <summary>The stored study's acquisition fingerprint (JSON; null in Draft or for an older study): the recipe that actually ran.</summary>
    internal string? StoredFingerprintJson => _stored?.FingerprintJson;

    /// <summary>True when the study has a set-up to show (its unit could be read).</summary>
    public bool HasSetup => Setup.IsLoaded;

    /// <summary>The set-up as shown now (null when a field is out of range or there is none).</summary>
    public StudySettings? CurrentSettings => Setup.Current();

    /// <summary>Called by <see cref="Apply"/>: shows the stored set-up, unless a change is waiting to be saved.</summary>
    private void ApplySetup(SimulatedStudy study, SimulatedUnitPhysics? unitPhysics)
    {
        _stored = study;
        OnPropertyChanged(nameof(IsSetupLocked));
        OnPropertyChanged(nameof(SetupLockText));
        OnPropertyChanged(nameof(ShowsDuplicateToChange));
        if (_setupAutosave?.HasPending == true && State == SimulatedStudyState.Draft) return;
        try
        {
            _unit = SimulationRequestMapper.Unit(study);
            Setup.Load(SimulationRequestMapper.Settings(study, unitPhysics), _unit, editable: State == SimulatedStudyState.Draft, PhantomOrNull(study));
        }
        catch (InvalidOperationException)
        {
            _unit = null;
            Setup.IsLoaded = false;
        }
        OnPropertyChanged(nameof(HasSetup));
        RefreshEstimate();
    }

    /// <summary>The study's synthetic phantom, or null when its snapshot can't be read (Acquire says so).</summary>
    private static PhantomDefinition? PhantomOrNull(SimulatedStudy study)
    {
        try
        {
            return SimulationRequestMapper.Phantom(study);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A section changed: autosave, the recipe line, the estimate and (with Auto Preview) Preview Image after 600 ms.</summary>
    private void OnSetupChanged()
    {
        if (_disposed || IsMissing || State != SimulatedStudyState.Draft || _stored is not { } stored) return;
        RefreshEstimate(settled: false);
        if (Setup.Current() is not { } settings) return;
        var copy = Copy(stored);
        SimulationRequestMapper.Apply(settings, copy);
        _stored = copy;
        RecipeParts.ReplaceAll(StudyStates.RecipeOf(copy));
        _setupAutosave ??= new DraftAutosave<SimulatedStudy>(SaveSetupNow);
        _setupAutosave.Changed(copy);
        if (_setupTimer is null)
        {
            _setupTimer = new DispatcherTimer { Interval = SetupTick };
            _setupTimer.Tick += (_, _) =>
            {
                // the dose entries first: the set-up's save stops the timer
                _ctdiQueue?.Tick();
                _setupAutosave?.Tick();
            };
        }
        _setupTimer.Start();
        SchedulePreview();
    }

    /// <summary>Saves a changed set-up now (leaving the screen, Acquire, tests); true when it saved or nothing waited.</summary>
    public bool FlushSetup()
    {
        if (_setupAutosave is not { HasPending: true } autosave) return true;
        var saved = false;
        _setupSaved = () => saved = true;
        autosave.Flush();
        _setupSaved = null;
        return saved;
    }

    private Action? _setupSaved;

    private void SaveSetupNow(SimulatedStudy study)
    {
        _setupTimer?.Stop();
        // The notes have their own autosave; the set-up's save writes the notes column too, so it carries the ones shown.
        study.Notes = Notes;
        if (Try("Set-up", () => SimulationManager.SaveDraft(study), failure: "The set-up could not be saved.")) _setupSaved?.Invoke();
    }

    private static SimulatedStudy Copy(SimulatedStudy s) => new()
    {
        Id = s.Id, Uid = s.Uid, Name = s.Name, PhantomId = s.PhantomId, BuiltInPhantomKey = s.BuiltInPhantomKey, PhantomSnapshotJson = s.PhantomSnapshotJson,
        SimulatedUnitId = s.SimulatedUnitId, BuiltInUnitKey = s.BuiltInUnitKey, UnitSnapshotJson = s.UnitSnapshotJson, PlacementJson = s.PlacementJson,
        ParametersJson = s.ParametersJson, PhysicsJson = s.PhysicsJson, Quality = s.Quality, Seed = s.Seed, FingerprintJson = s.FingerprintJson,
        GroupUid = s.GroupUid, GroupKind = s.GroupKind, GroupRole = s.GroupRole, Notes = s.Notes, State = s.State, Error = s.Error, RawBytes = s.RawBytes,
        IsDemo = s.IsDemo, CreatedBy = s.CreatedBy, CreatedAt = s.CreatedAt, CompletedAt = s.CompletedAt, DurationSeconds = s.DurationSeconds,
    };

    private void DisposeSetup()
    {
        _ctdiQueue?.Cancel();
        FlushSetup();
        _setupTimer?.Stop();
        _setupTimer = null;
    }
}
