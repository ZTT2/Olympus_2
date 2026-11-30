using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Sim Med page (sidebar Education and training › Sim Med; physicists and administrators): the instructor console
/// of a medical simulation. The instructor picks a patient preset or types vitals and applies them; the patient
/// monitor window (opened by the page's view, ideally on a second screen) shows them to the students, moving there over
/// the chosen transition. Nothing is stored. Disposing the page asks the view to close the patient monitor window.
/// </summary>
public sealed partial class SimMedViewModel : PageViewModel, IDisposable
{
    public const string Lead = "Run a patient monitor for teaching: change the vitals here, students watch the monitor.";

    public SimMedViewModel() : this(null) { }

    /// <summary>A console over a patient with the given clock (tests pass their own).</summary>
    public SimMedViewModel(Func<DateTime>? now)
    {
        PageName = ApplicationPageNames.SimMed;
        Monitor = new PatientMonitorViewModel(PatientPresets.NormalAdult.Vitals, now);
        _selectedTransition = VitalsTransition.HalfMinute;
        _activePreset = PatientPresets.NormalAdult;
        Load(PatientPresets.NormalAdult.Vitals);
        IsDirty = false;
    }

    /// <summary>The simulated patient the patient monitor window draws.</summary>
    public PatientMonitorViewModel Monitor { get; }

    public IReadOnlyList<PatientPreset> Presets => PatientPresets.All;

    public IReadOnlyList<VitalsTransition> Transitions => VitalsTransition.All;

    [ObservableProperty] private VitalsTransition _selectedTransition;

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

    partial void OnIsMonitorOpenChanged(bool value) => OnPropertyChanged(nameof(MonitorStatus));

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
        Monitor.SetTarget(FromFields(), SelectedTransition.Seconds);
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

    /// <summary>Takes a cuff reading now (the NIBP numerics change only then, as on a real monitor).</summary>
    [RelayCommand]
    private void CycleNibp()
    {
        if (!IsDisposed) Monitor.CycleNibp();
    }

    [RelayCommand]
    private void ShowMonitor()
    {
        if (!IsDisposed) MonitorWindowRequested?.Invoke(this, EventArgs.Empty);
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

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        MonitorWindowCloseRequested?.Invoke(this, EventArgs.Empty);
        MonitorWindowRequested = null;
        MonitorWindowCloseRequested = null;
    }
}
