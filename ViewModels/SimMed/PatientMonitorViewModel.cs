using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>The traces of the Sim Med patient monitor, top to bottom.</summary>
public enum MonitorTrace { Ecg, Respiration, Pleth, Co2, Arterial, Cvp }

/// <summary>
/// The simulated patient behind the Sim Med patient monitor window: the vitals now (moving along the current
/// <see cref="VitalsRamp"/>), the beat and breath under way, a <see cref="SweepBuffer"/> per trace, and the numerics,
/// which refresh once a second like a real monitor's. The cuff pressure (NIBP) changes only when it is cycled.
/// Time moves only through <see cref="Advance"/>, which the patient monitor window calls once per frame.
/// </summary>
public sealed partial class PatientMonitorViewModel : ObservableObject
{
    /// <summary>Samples per second of every trace.</summary>
    public const int SampleRate = 250;

    /// <summary>Seconds of signal across the screen (a 25 mm/s sweep on a monitor-sized trace).</summary>
    public const double SweepSeconds = 6;

    /// <summary>The longest step <see cref="Advance"/> takes (a stalled frame doesn't fast-forward the patient).</summary>
    public const double MaxStepSeconds = 0.25;

    private const double Dt = 1.0 / SampleRate;
    private const double NumericsRefreshSeconds = 1;

    private readonly Func<DateTime> _now;
    private readonly Dictionary<MonitorTrace, SweepBuffer> _traces = new();
    private VitalsRamp _ramp;
    private double _rampElapsed;
    private double _sinceNumerics;
    private double _carry;
    private double _beatTime;
    private double _beatSeconds;
    private double _breathPhase;

    public PatientMonitorViewModel(PatientVitals initial, Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.Now);
        var start = initial.Clamped();
        _ramp = VitalsRamp.At(start);
        _current = start;
        _shown = start;
        _target = start;
        _nibp = start;
        _nibpTime = _now();
        _clock = _now();
        _beatSeconds = BeatSeconds(start.HeartRate);
        UpdateScales(start, start);
        foreach (var trace in Enum.GetValues<MonitorTrace>())
            _traces[trace] = new SweepBuffer((int)(SampleRate * SweepSeconds));
    }

    /// <summary>The vitals at this moment of the simulation (along the ramp).</summary>
    [ObservableProperty] private PatientVitals _current;

    /// <summary>The vitals the monitor is moving towards (the last ones applied).</summary>
    [ObservableProperty] private PatientVitals _target;

    /// <summary>The numerics on screen: <see cref="Current"/>, refreshed once a second.</summary>
    [ObservableProperty] private PatientVitals _shown;

    /// <summary>The last cuff reading (its systolic and diastolic only) and when it was taken.</summary>
    [ObservableProperty] private PatientVitals _nibp;
    [ObservableProperty] private DateTime _nibpTime;

    /// <summary>The monitor's clock, refreshed with the numerics.</summary>
    [ObservableProperty] private DateTime _clock;

    /// <summary>True while the vitals are still moving towards <see cref="Target"/>.</summary>
    [ObservableProperty] private bool _isInTransition;

    /// <summary>"Manual 10:42": the cuff mode and the time of the last reading.</summary>
    public string NibpCaption => $"Manual {NibpTime:HH:mm}";

    public string ClockText => Clock.ToString("HH:mm:ss");

    // The numerics as the tiles show them: "120/80", "(93)", "37.0".
    public string ArtText => $"{Shown.ArtSystolic}/{Shown.ArtDiastolic}";
    public string ArtMeanText => $"({Shown.ArtMean})";
    public string CvpText => $"({Shown.Cvp})";
    public string TemperatureText => Shown.Temperature.ToString("0.0", CultureInfo.CurrentCulture);
    public string NibpText => $"{Nibp.NibpSystolic}/{Nibp.NibpDiastolic}";
    public string NibpMeanText => $"({Nibp.NibpMean})";

    partial void OnShownChanged(PatientVitals value)
    {
        OnPropertyChanged(nameof(ArtText));
        OnPropertyChanged(nameof(ArtMeanText));
        OnPropertyChanged(nameof(CvpText));
        OnPropertyChanged(nameof(TemperatureText));
    }

    partial void OnNibpChanged(PatientVitals value)
    {
        OnPropertyChanged(nameof(NibpText));
        OnPropertyChanged(nameof(NibpMeanText));
    }

    partial void OnNibpTimeChanged(DateTime value) => OnPropertyChanged(nameof(NibpCaption));

    partial void OnClockChanged(DateTime value) => OnPropertyChanged(nameof(ClockText));

    /// <summary>The samples of one trace.</summary>
    public SweepBuffer Trace(MonitorTrace trace) => _traces[trace];

    // One property per trace for the window's bindings.
    public SweepBuffer EcgTrace => _traces[MonitorTrace.Ecg];
    public SweepBuffer RespirationTrace => _traces[MonitorTrace.Respiration];
    public SweepBuffer PlethTrace => _traces[MonitorTrace.Pleth];
    public SweepBuffer Co2Trace => _traces[MonitorTrace.Co2];
    public SweepBuffer ArterialTrace => _traces[MonitorTrace.Arterial];
    public SweepBuffer CvpTrace => _traces[MonitorTrace.Cvp];

    /// <summary>
    /// Moves the patient towards <paramref name="vitals"/> over <paramref name="seconds"/> (0 = at once; the numerics
    /// then show the new values straight away). The cuff reading stays until <see cref="CycleNibp"/>.
    /// </summary>
    public void SetTarget(PatientVitals vitals, double seconds)
    {
        var target = vitals.Clamped();
        Target = target;
        _ramp = new VitalsRamp(Current, target, Math.Max(0, seconds));
        _rampElapsed = 0;
        IsInTransition = !_ramp.IsDoneAt(0);
        UpdateScales(IsInTransition ? Current : target, target);
        if (IsInTransition) return;
        Current = target;
        Shown = target;
    }

    /// <summary>Takes a cuff reading now: the NIBP numerics show the current cuff pressure and the time.</summary>
    public void CycleNibp()
    {
        Nibp = Current;
        NibpTime = _now();
    }

    /// <summary>
    /// Runs the patient on by <paramref name="seconds"/> (at most <see cref="MaxStepSeconds"/>), writing every trace at
    /// <see cref="SampleRate"/>. Returns how many samples each trace received.
    /// </summary>
    public int Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0) return 0;
        _carry += Math.Min(seconds, MaxStepSeconds);
        var samples = (int)Math.Floor(_carry * SampleRate + 1e-9);
        _carry -= samples * Dt;

        for (var i = 0; i < samples; i++) Step();

        _sinceNumerics += samples * Dt;
        if (_sinceNumerics >= NumericsRefreshSeconds)
        {
            _sinceNumerics %= NumericsRefreshSeconds;
            Shown = Current;
            Clock = _now();
        }
        return samples;
    }

    private void Step()
    {
        if (IsInTransition)
        {
            _rampElapsed += Dt;
            var now = _ramp.ValueAt(_rampElapsed);
            if (now != Current) Current = now;
            if (_ramp.IsDoneAt(_rampElapsed))
            {
                IsInTransition = false;
                UpdateScales(Target, Target);
            }
        }
        var v = Current;

        // A beat keeps its length, so a change of rate doesn't jump the trace, but it ends early when the rate now
        // asks for a shorter one: a recovery from a very slow rate (or asystole) beats again at once, not after 60 s.
        _beatTime += Dt;
        var limit = Math.Min(_beatSeconds, BeatSeconds(v.HeartRate));
        if (_beatTime >= limit)
        {
            _beatTime = limit == _beatSeconds ? _beatTime - limit : 0;
            _beatSeconds = BeatSeconds(v.HeartRate);
        }

        if (v.RespiratoryRate > 0) _breathPhase = (_breathPhase + Dt * v.RespiratoryRate / 60.0) % 1;

        _traces[MonitorTrace.Ecg].Add(PatientWaveforms.Ecg(_beatTime, _beatSeconds));
        _traces[MonitorTrace.Respiration].Add(v.RespiratoryRate > 0 ? PatientWaveforms.Respiration(_breathPhase) : 0);
        _traces[MonitorTrace.Pleth].Add(v.SpO2 > 0 ? PatientWaveforms.Pleth(_beatTime, _beatSeconds) : 0);
        _traces[MonitorTrace.Co2].Add(v.RespiratoryRate > 0 ? PatientWaveforms.Capnogram(_breathPhase, v.EtCo2) : 0);
        _traces[MonitorTrace.Arterial].Add(PatientWaveforms.Arterial(_beatTime, _beatSeconds, v.ArtSystolic, v.ArtDiastolic));
        _traces[MonitorTrace.Cvp].Add(PatientWaveforms.CentralVenous(_beatTime, _beatSeconds, v.Cvp));
    }

    // The traces' full-scale values, stepped like a real monitor's so the waveform's size still shows the pressure.
    [ObservableProperty] private double _artScaleMax = 160;
    [ObservableProperty] private double _co2ScaleMax = 50;
    [ObservableProperty] private double _cvpScaleMax = 20;

    private static readonly double[] ArtScales = [160, 200, 240, 300];
    private static readonly double[] Co2Scales = [50, 80, 100];
    private static readonly double[] CvpScales = [20, 40];

    /// <summary>The smallest step that holds <paramref name="value"/> with a little headroom (the largest when none does).</summary>
    internal static double ScaleFor(double value, double[] steps)
    {
        foreach (var step in steps)
            if (value + step * 0.05 <= step) return step;
        return steps[^1];
    }

    /// <summary>Scales that hold both where the patient is and where it is going, so a transition never clips.</summary>
    private void UpdateScales(PatientVitals from, PatientVitals to)
    {
        ArtScaleMax = ScaleFor(Math.Max(from.ArtSystolic, to.ArtSystolic), ArtScales);
        Co2ScaleMax = ScaleFor(Math.Max(from.EtCo2, to.EtCo2), Co2Scales);
        CvpScaleMax = ScaleFor(Math.Max(from.Cvp, to.Cvp) + 4, CvpScales);
    }

    /// <summary>Seconds per beat; infinite with no heart rate (asystole: a flat line).</summary>
    internal static double BeatSeconds(int heartRate) => heartRate > 0 ? 60.0 / heartRate : double.PositiveInfinity;
}
