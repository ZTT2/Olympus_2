using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Med patient monitor's synthetic waveforms: shape landmarks and ranges, not physiology.</summary>
public class PatientWaveformsTests
{
    private const double Step = 0.0005;

    private static IEnumerable<double> Times(double length)
    {
        for (var t = 0.0; t < length; t += Step) yield return t;
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(1.5)]
    [InlineData(0.3)]
    public void The_ECG_peaks_at_the_R_wave(double beat)
    {
        var peak = Times(beat).MaxBy(t => PatientWaveforms.Ecg(t, beat));
        Assert.Equal(PatientWaveforms.RWaveTime, peak, 3);
        Assert.InRange(PatientWaveforms.Ecg(PatientWaveforms.RWaveTime, beat), 1.1, 1.3);
    }

    [Fact]
    public void Asystole_is_a_flat_line()
    {
        Assert.Equal(0, PatientWaveforms.Ecg(0.2, double.PositiveInfinity));
        Assert.Equal(80, PatientWaveforms.Arterial(0.3, double.PositiveInfinity, 120, 80));
        Assert.Equal(0, PatientWaveforms.Pleth(0.3, double.PositiveInfinity));
        Assert.Equal(6, PatientWaveforms.CentralVenous(0.3, double.PositiveInfinity, 6));
    }

    [Theory]
    [InlineData(0.75, 120, 80)]
    [InlineData(0.46, 78, 42)]
    [InlineData(1.43, 185, 110)]
    public void Arterial_pressure_runs_from_diastolic_to_systolic(double beat, int systolic, int diastolic)
    {
        var values = Times(beat).Select(t => PatientWaveforms.Arterial(t, beat, systolic, diastolic)).ToList();
        Assert.Equal(systolic, values.Max(), 0);
        Assert.Equal(diastolic, values.Min(), 0);
    }

    [Fact]
    public void The_pulse_is_zero_at_both_ends_one_at_its_peak_and_has_a_dicrotic_notch()
    {
        const double beat = 0.75;
        Assert.Equal(0, PatientWaveforms.Pulse(0, beat));
        Assert.Equal(0, PatientWaveforms.Pulse(beat, beat));
        Assert.Equal(1, Times(beat).Max(t => PatientWaveforms.Pulse(t, beat)), 4);
        // After the notch the dicrotic wave rises again before the run-off.
        var notch = PatientWaveforms.Pulse(0.30 * 0.9375, beat);
        var wave = PatientWaveforms.Pulse(0.30 * 0.9375 + 0.035 * 0.9375, beat);
        Assert.True(wave > notch);
        Assert.All(Times(beat), t => Assert.InRange(PatientWaveforms.Pulse(t, beat), 0, 1));
    }

    [Fact]
    public void The_pleth_follows_the_arterial_upstroke()
    {
        const double beat = 0.8;
        var art = Times(beat).MaxBy(t => PatientWaveforms.Arterial(t, beat, 120, 80));
        var pleth = Times(beat).MaxBy(t => PatientWaveforms.Pleth(t, beat));
        Assert.Equal(PatientWaveforms.PlethDelay - PatientWaveforms.ArterialDelay, pleth - art, 2);
    }

    [Fact]
    public void Central_venous_pressure_stays_near_its_mean()
    {
        const double beat = 0.75;
        var values = Times(beat).Select(t => PatientWaveforms.CentralVenous(t, beat, 6)).ToList();
        Assert.InRange(values.Average(), 4, 8);
        Assert.InRange(values.Max() - values.Min(), 1.5, 6);
    }

    [Fact]
    public void Respiration_rises_while_breathing_in_and_falls_while_breathing_out()
    {
        Assert.Equal(0, PatientWaveforms.Respiration(0), 6);
        Assert.Equal(1, PatientWaveforms.Respiration(PatientWaveforms.InspiratoryFraction), 6);
        Assert.Equal(0, PatientWaveforms.Respiration(1), 6);
        Assert.True(PatientWaveforms.Respiration(0.2) < PatientWaveforms.Respiration(0.3));
        Assert.True(PatientWaveforms.Respiration(0.6) > PatientWaveforms.Respiration(0.8));
    }

    [Theory]
    [InlineData(38)]
    [InlineData(28)]
    public void The_capnogram_is_zero_breathing_in_and_reaches_end_tidal_at_the_end_of_its_plateau(int endTidal)
    {
        Assert.Equal(0, PatientWaveforms.Capnogram(0.2, endTidal));
        var values = Times(1).Select(p => PatientWaveforms.Capnogram(p, endTidal)).ToList();
        Assert.Equal(endTidal, values.Max(), 1);
        Assert.Equal(0, values.Min());
        Assert.True(PatientWaveforms.Capnogram(0.6, endTidal) > 0.85 * endTidal);
    }

    [Theory]
    [InlineData(60.0 / 135)]
    [InlineData(60.0 / 180)]
    public void Fast_beats_join_without_a_step(double beat)
    {
        Assert.InRange(Math.Abs(PatientWaveforms.Ecg(beat - 1e-4, beat) - PatientWaveforms.Ecg(0, beat)), 0, 0.02);
        Assert.InRange(Math.Abs(PatientWaveforms.CentralVenous(beat - 1e-4, beat, 6) - PatientWaveforms.CentralVenous(0, beat, 6)), 0, 0.05);
        Assert.InRange(Math.Abs(PatientWaveforms.Arterial(beat - 1e-4, beat, 120, 80) - PatientWaveforms.Arterial(0, beat, 120, 80)), 0, 0.5);
    }
}
