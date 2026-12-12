using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Sim Med page (sidebar Education and training › Sim Med; Client applications › Sim Med for clients): the instructor console
/// of a medical simulation. Workspaces Prepare, Run, Treat, Assess and Plan around one simulated patient, with the phase
/// bar, ABCDE rail and score strip (each collapsible) and the Resus bay sheet. The patient monitor window (opened by the
/// page's view, ideally on a second screen) shows the patient to the students. Runs, scenarios and saved drugs and comorbidities
/// are stored by <see cref="SimMedStore"/> (D152). Every signed-in account opens it, client accounts too. Disposing the page
/// asks the view to close the patient monitor window.
/// </summary>
public sealed partial class SimMedViewModel : PageViewModel, IDisposable, ISimOrderTarget
{
    public const string Lead = "Run a simulated patient: treat, assess and plan here, students watch the monitor.";

    public SimMedViewModel() : this(null) { }

    /// <summary>
    /// A console over a patient with the given clock and imaging provider (tests pass their own; the app's is Sim Rad).
    /// </summary>
    public SimMedViewModel(Func<DateTime>? now, ISimImagingProvider? imaging = null)
    {
        PageName = ApplicationPageNames.SimMed;
        _wallClock = now ?? (() => DateTime.Now);
        Monitor = new PatientMonitorViewModel(PatientPresets.NormalAdult.Vitals, now,
            new PatientPhysiology(infusionDevice: Rigs.Infusion, valves: Rigs.Valves, imaging: imaging ?? SimRadScannerDoor.App));
        _selectedTransition = VitalsTransition.HalfMinute;
        _activePreset = PatientPresets.NormalAdult;
        Load(PatientPresets.NormalAdult.Vitals);
        IsDirty = false;
        LoadLibraries();
        BuildTreat();
        RefreshScreening();
        BuildAssess();
        BuildPlan();
        BuildRuns();
        SetUpScenarioFilters();
        RefreshScenarios();
        LoadPatientFields(Physiology.Patient);
        Tick();
    }

    /// <summary>The simulated patient the patient monitor window draws.</summary>
    public PatientMonitorViewModel Monitor { get; }

    /// <summary>The Sim Med engine behind the monitor.</summary>
    public PatientPhysiology Physiology => Monitor.Physiology;

    public IReadOnlyList<PatientPreset> Presets => PatientPresets.All;

    /// <summary>The transitions offered: the built-in steps, plus a custom one once set.</summary>
    public ObservableCollection<VitalsTransition> Transitions { get; } = new(VitalsTransition.All);

    [ObservableProperty] private VitalsTransition _selectedTransition;

    /// <summary>A custom transition length in seconds (Run › Vitals).</summary>
    [ObservableProperty] private decimal? _customTransitionSeconds = 45;

    /// <summary>The preset last applied; null once the vitals were typed in by hand.</summary>
    [ObservableProperty] private PatientPreset? _activePreset;

    // The vitals being edited (applied with Apply). NumericUpDown binds decimals.
    [ObservableProperty] private decimal? _heartRate;
    [ObservableProperty] private decimal? _respiratoryRate;
    [ObservableProperty] private decimal? _spO2;
    [ObservableProperty] private decimal? _etCo2;
    [ObservableProperty] private decimal? _temperature;
    [ObservableProperty] private decimal? _artSystolic;
    [ObservableProperty] private decimal? _artDiastolic;
    [ObservableProperty] private decimal? _cvp;
    [ObservableProperty] private decimal? _nibpSystolic;
    [ObservableProperty] private decimal? _nibpDiastolic;

    /// <summary>True when the fields differ from what was last applied.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>Why Apply refused the fields; null when they are fine.</summary>
    [ObservableProperty] private string? _validationMessage;

    /// <summary>True while the patient monitor window is open (set by the page's view).</summary>
    [ObservableProperty] private bool _isMonitorOpen;

    private bool _loading;

    /// <summary>"Monitor open" / "Monitor closed": shown beside the Show Monitor button.</summary>
    public string MonitorStatus => IsMonitorOpen ? "Patient monitor open" : "Patient monitor closed";

    partial void OnIsMonitorOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(MonitorStatus));
        OnPropertyChanged(nameof(MonitorPillText));
        OnPropertyChanged(nameof(MonitorPillTone));
        // SMD.17: the recording shows the monitor window, so it ends when the window closes.
        if (!value && IsRecording) _ = StopRecordingAsync("The patient monitor closed, so the recording stopped.");
    }

    /// <summary>"Normal Adult", or "Custom vitals" once vitals were typed in and applied.</summary>
    public string ActivePresetText => ActivePreset?.Name ?? "Custom vitals";

    partial void OnActivePresetChanged(PatientPreset? value) => OnPropertyChanged(nameof(ActivePresetText));

    partial void OnHeartRateChanged(decimal? value) => Edited();
    partial void OnRespiratoryRateChanged(decimal? value) => Edited();
    partial void OnSpO2Changed(decimal? value) => Edited();
    partial void OnEtCo2Changed(decimal? value) => Edited();
    partial void OnTemperatureChanged(decimal? value) => Edited();
    partial void OnArtSystolicChanged(decimal? value) => Edited();
    partial void OnArtDiastolicChanged(decimal? value) => Edited();
    partial void OnCvpChanged(decimal? value) => Edited();
    partial void OnNibpSystolicChanged(decimal? value) => Edited();
    partial void OnNibpDiastolicChanged(decimal? value) => Edited();

    private void Edited()
    {
        if (_loading) return;
        IsDirty = true;
        ValidationMessage = null;
        UpdateStaged();
    }

    /// <summary>Raised when the patient monitor window should open, or come to the front if it is open.</summary>
    public event EventHandler? MonitorWindowRequested;

    /// <summary>Raised once when the page is disposed: the patient monitor window must close.</summary>
    public event EventHandler? MonitorWindowCloseRequested;

    public bool IsDisposed { get; private set; }

    /// <summary>Fills the fields with a preset's vitals and applies them over the selected transition.</summary>
    [RelayCommand]
    private void ApplyPreset(PatientPreset? preset)
    {
        if (preset is null || IsDisposed) return;
        Load(preset.Vitals);
        ValidationMessage = null;
        Monitor.SetTarget(preset.Vitals, SelectedTransition.Seconds);
        Physiology.Note($"Patient preset: {preset.Name} ({SelectedTransition.Name.ToLowerInvariant()})");
        ActivePreset = preset;
        IsDirty = false;
    }

    /// <summary>Sends the fields to the patient monitor over the selected transition.</summary>
    [RelayCommand]
    private void Apply()
    {
        if (IsDisposed) return;
        if (Validate() is { } problem)
        {
            ValidationMessage = problem;
            return;
        }
        ValidationMessage = null;
        var v = FromFields();
        Monitor.SetTarget(v, SelectedTransition.Seconds);
        Physiology.Note($"Vitals: HR {v.HeartRate}, BP {v.ArtSystolic}/{v.ArtDiastolic}, SpO2 {v.SpO2}, RR {v.RespiratoryRate} ({SelectedTransition.Name.ToLowerInvariant()})");
        ActivePreset = null;
        IsDirty = false;
    }

    /// <summary>Puts the fields back to what the monitor is moving towards.</summary>
    [RelayCommand]
    private void Revert()
    {
        Load(Monitor.Target);
        ValidationMessage = null;
        IsDirty = false;
    }

    /// <summary>Uses <see cref="CustomTransitionSeconds"/> as the transition.</summary>
    [RelayCommand]
    private void UseCustomTransition()
    {
        if (CustomTransitionSeconds is not { } s) return;
        var t = VitalsTransition.Custom((double)s);
        if (!Transitions.Contains(t)) Transitions.Add(t);
        SelectedTransition = t;
    }

    /// <summary>Takes a cuff reading now (the NIBP numerics change only then, as on a real monitor).</summary>
    [RelayCommand]
    public void CycleNibp()
    {
        if (IsDisposed) return;
        Monitor.CycleNibp();
        Physiology.Note($"NIBP cycled: {Monitor.NibpText}");
    }

    [RelayCommand]
    private void ShowMonitor()
    {
        if (!IsDisposed) MonitorWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    // ---- ISimOrderTarget ----

    double ISimOrderTarget.DefaultTransitionSeconds => SelectedTransition.Seconds;

    void ISimOrderTarget.SetVitals(VitalsPatch patch, double seconds)
    {
        var v = patch.ApplyTo(Monitor.Target);
        Monitor.SetTarget(v, seconds);
        Load(v);
        ActivePreset = null;
        IsDirty = false;
    }

    /// <summary>The first problem with the fields, or null: every field filled, and each diastolic below its systolic (or both 0).</summary>
    internal string? Validate()
    {
        if (HeartRate is null || RespiratoryRate is null || SpO2 is null || EtCo2 is null || Temperature is null
            || ArtSystolic is null || ArtDiastolic is null || Cvp is null || NibpSystolic is null || NibpDiastolic is null)
            return "Fill in every vital before applying.";
        // 0/0 is allowed: an arrest has no pressure.
        if (ArtDiastolic >= ArtSystolic && !(ArtSystolic == 0 && ArtDiastolic == 0))
            return "Arterial diastolic must be lower than systolic.";
        if (NibpDiastolic >= NibpSystolic && !(NibpSystolic == 0 && NibpDiastolic == 0))
            return "NIBP diastolic must be lower than systolic.";
        return null;
    }

    /// <summary>The fields as vitals, whole numbers rounded as the fields show them (79.6 → 80).</summary>
    private PatientVitals FromFields() => new PatientVitals(
        Whole(HeartRate), Whole(RespiratoryRate), Whole(SpO2), Whole(EtCo2),
        (double)Temperature!.Value, Whole(ArtSystolic), Whole(ArtDiastolic), Whole(Cvp),
        Whole(NibpSystolic), Whole(NibpDiastolic)).Clamped();

    private static int Whole(decimal? value) => (int)Math.Round(value!.Value, MidpointRounding.AwayFromZero);

    private void Load(PatientVitals v)
    {
        _loading = true;
        try
        {
            HeartRate = v.HeartRate;
            RespiratoryRate = v.RespiratoryRate;
            SpO2 = v.SpO2;
            EtCo2 = v.EtCo2;
            Temperature = (decimal)v.Temperature;
            ArtSystolic = v.ArtSystolic;
            ArtDiastolic = v.ArtDiastolic;
            Cvp = v.Cvp;
            NibpSystolic = v.NibpSystolic;
            NibpDiastolic = v.NibpDiastolic;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>The consoles whose scenario is running (started and the page still open).</summary>
    private static readonly HashSet<SimMedViewModel> RunningScenarios = [];

    /// <summary>
    /// A Sim Med scenario is running on an open Sim Med page: the idle lock's timer doesn't count (D227), so the instructor
    /// console never locks mid-run. A scenario runs from Start Scenario until the page is closed.
    /// </summary>
    public static bool AnyScenarioRunning
    {
        get
        {
            lock (RunningScenarios) return RunningScenarios.Count > 0;
        }
    }

    /// <summary>This console holds the idle lock: its scenario runs.</summary>
    internal bool HoldsIdleLock
    {
        get
        {
            lock (RunningScenarios) return RunningScenarios.Contains(this);
        }
    }

    private void MarkScenarioRunning(bool running)
    {
        lock (RunningScenarios)
        {
            if (running) RunningScenarios.Add(this);
            else RunningScenarios.Remove(this);
        }
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        if (IsRecording) _ = StopRecordingAsync();   // SMD.17: the video is kept
        MarkScenarioRunning(false);
        CloseRigs();
        CloseRemote();
        CloseVoice();
        CloseImaging();
        ScenarioFilters.Dispose();
        MonitorWindowCloseRequested?.Invoke(this, EventArgs.Empty);
        MonitorWindowRequested = null;
        MonitorWindowCloseRequested = null;
    }
}
