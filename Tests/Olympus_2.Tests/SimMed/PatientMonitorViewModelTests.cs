using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The simulated patient behind the Sim Med patient monitor: time, beats, ramps, numerics and the cuff.</summary>
public class PatientMonitorViewModelTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;
    private static readonly DateTime Noon = new(2026, 11, 30, 12, 0, 0);

    private static PatientMonitorViewModel Monitor(PatientVitals? vitals = null)
    {
        var time = Noon;
        return new PatientMonitorViewModel(vitals ?? Normal, () => time += TimeSpan.FromSeconds(1));
    }

    /// <summary>Runs <paramref name="seconds"/> in frame-sized steps.</summary>
    private static void Run(PatientMonitorViewModel monitor, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += 1 / 60.0) monitor.Advance(1 / 60.0);
    }

    private static int Peaks(SweepBuffer ecg)
    {
        var peaks = 0;
        for (var i = 1; i < ecg.Length; i++)
            if (ecg[i] >= 0.6f && !(ecg[i - 1] >= 0.6f)) peaks++;
        return peaks;
    }

    [Fact]
    public void Advance_writes_every_trace_at_the_sample_rate_and_keeps_fractions()
    {
        var monitor = Monitor();
        Assert.Equal(50, monitor.Advance(0.2));
        Assert.Equal(1, monitor.Advance(0.006));     // 1.5 samples' worth: one now, half carried
        Assert.Equal(2, monitor.Advance(0.006));
        foreach (var trace in Enum.GetValues<MonitorTrace>()) Assert.Equal(53, monitor.Trace(trace).Written);
    }

    [Fact]
    public void A_stalled_frame_does_not_fast_forward_the_patient()
    {
        var monitor = Monitor();
        Assert.Equal((int)(PatientMonitorViewModel.MaxStepSeconds * PatientMonitorViewModel.SampleRate), monitor.Advance(5));
        Assert.Equal(0, monitor.Advance(-1));
        Assert.Equal(0, monitor.Advance(double.NaN));
    }

    [Theory]
    [InlineData(60, 6)]
    [InlineData(120, 12)]
    [InlineData(40, 4)]
    public void One_sweep_holds_one_R_wave_per_beat(int heartRate, int beats)
    {
        var monitor = Monitor(Normal with { HeartRate = heartRate });
        Run(monitor, PatientMonitorViewModel.SweepSeconds);
        Assert.InRange(Peaks(monitor.Trace(MonitorTrace.Ecg)), beats - 1, beats + 1);
    }

    [Fact]
    public void A_heart_rate_of_zero_flatlines_and_restarts_when_set_again()
    {
        var monitor = Monitor(Normal with { HeartRate = 0 });
        Run(monitor, PatientMonitorViewModel.SweepSeconds);
        Assert.Equal(0, Peaks(monitor.Trace(MonitorTrace.Ecg)));
        monitor.SetTarget(Normal, 0);
        Run(monitor, PatientMonitorViewModel.SweepSeconds);
        Assert.InRange(Peaks(monitor.Trace(MonitorTrace.Ecg)), 7, 9);
    }

    [Fact]
    public void An_instant_change_shows_at_once()
    {
        var monitor = Monitor();
        monitor.SetTarget(Normal with { HeartRate = 130 }, 0);
        Assert.Equal(130, monitor.Current.HeartRate);
        Assert.Equal(130, monitor.Shown.HeartRate);
        Assert.False(monitor.IsInTransition);
    }

    [Fact]
    public void A_transition_moves_the_vitals_over_its_length_and_the_numerics_follow_each_second()
    {
        var monitor = Monitor();
        var target = Normal with { SpO2 = 79, HeartRate = 140 };
        monitor.SetTarget(target, 30);
        Assert.True(monitor.IsInTransition);
        Assert.Equal(target, monitor.Target);
        Assert.Equal(99, monitor.Shown.SpO2);

        Run(monitor, 15);
        Assert.InRange(monitor.Current.SpO2, 88, 90);
        Assert.InRange(monitor.Shown.HeartRate, 105, 112);

        Run(monitor, 16);
        Assert.False(monitor.IsInTransition);
        Assert.Equal(target, monitor.Current);
        Assert.Equal(target, monitor.Shown);
    }

    [Fact]
    public void A_new_target_mid_transition_starts_from_where_the_patient_is()
    {
        var monitor = Monitor();
        monitor.SetTarget(Normal with { HeartRate = 140 }, 60);
        Run(monitor, 30);
        var midway = monitor.Current.HeartRate;
        monitor.SetTarget(Normal with { HeartRate = 50 }, 60);
        Assert.Equal(midway, monitor.Current.HeartRate);
    }

    [Fact]
    public void The_cuff_reading_changes_only_when_cycled()
    {
        var monitor = Monitor();
        var first = monitor.NibpTime;
        monitor.SetTarget(Normal with { NibpSystolic = 90, NibpDiastolic = 50 }, 0);
        Run(monitor, 3);
        Assert.Equal(120, monitor.Nibp.NibpSystolic);

        monitor.CycleNibp();
        Assert.Equal((90, 50, 63), (monitor.Nibp.NibpSystolic, monitor.Nibp.NibpDiastolic, monitor.Nibp.NibpMean));
        Assert.True(monitor.NibpTime > first);
        Assert.StartsWith("Manual ", monitor.NibpCaption);
    }

    [Fact]
    public void Targets_are_clamped()
    {
        var monitor = Monitor();
        monitor.SetTarget(Normal with { HeartRate = 900, SpO2 = 120 }, 0);
        Assert.Equal((300, 100), (monitor.Current.HeartRate, monitor.Current.SpO2));
    }

    [Fact]
    public void Apnoea_flattens_respiration_and_capnography()
    {
        var monitor = Monitor(Normal with { RespiratoryRate = 0 });
        Run(monitor, 2);
        var co2 = monitor.Trace(MonitorTrace.Co2);
        var resp = monitor.Trace(MonitorTrace.Respiration);
        for (var i = 0; i < 400; i++)
        {
            Assert.Equal(0f, co2[i]);
            Assert.Equal(0f, resp[i]);
        }
    }

    [Fact]
    public void A_ramp_up_from_asystole_beats_at_the_rising_rate_not_after_a_one_minute_beat()
    {
        var monitor = Monitor(Normal with { HeartRate = 0 });
        monitor.SetTarget(Normal, 30);
        Run(monitor, 15);   // 0 → 40 bpm: the last sweep holds a few beats
        Assert.True(Peaks(monitor.Trace(MonitorTrace.Ecg)) >= 2);
    }

    [Fact]
    public void An_instant_recovery_after_a_ramp_to_asystole_beats_at_once()
    {
        var monitor = Monitor();
        monitor.SetTarget(Normal with { HeartRate = 0 }, 30);
        Run(monitor, 31);
        monitor.SetTarget(Normal, 0);
        Run(monitor, PatientMonitorViewModel.SweepSeconds);
        Assert.InRange(Peaks(monitor.Trace(MonitorTrace.Ecg)), 7, 9);
    }

    [Fact]
    public void Trace_scales_step_up_to_hold_the_vitals_and_back_down()
    {
        var monitor = Monitor();
        Assert.Equal((160d, 50d, 20d), (monitor.ArtScaleMax, monitor.Co2ScaleMax, monitor.CvpScaleMax));
        monitor.SetTarget(Normal with { ArtSystolic = 185, EtCo2 = 65, Cvp = 25 }, 0);
        Assert.Equal((200d, 80d, 40d), (monitor.ArtScaleMax, monitor.Co2ScaleMax, monitor.CvpScaleMax));
        monitor.SetTarget(Normal with { ArtSystolic = 290, EtCo2 = 100, Cvp = 40 }, 0);
        Assert.Equal((300d, 100d, 40d), (monitor.ArtScaleMax, monitor.Co2ScaleMax, monitor.CvpScaleMax));
        monitor.SetTarget(Normal, 0);
        Assert.Equal((160d, 50d, 20d), (monitor.ArtScaleMax, monitor.Co2ScaleMax, monitor.CvpScaleMax));
    }

    [Fact]
    public void During_a_transition_the_scale_holds_where_the_patient_starts_and_where_it_ends()
    {
        var monitor = Monitor(Normal with { ArtSystolic = 220 });
        monitor.SetTarget(Normal, 30);
        Assert.Equal(240, monitor.ArtScaleMax);
        Run(monitor, 31);
        Assert.Equal(160, monitor.ArtScaleMax);
    }
}
