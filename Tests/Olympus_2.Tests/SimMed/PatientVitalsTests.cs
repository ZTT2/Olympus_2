using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>Sim Med vitals, patient presets and transitions (pure model).</summary>
public class PatientVitalsTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    [Fact]
    public void Mean_arterial_pressure_is_diastolic_plus_a_third_of_the_pulse_pressure()
    {
        Assert.Equal(93, PatientVitals.MeanArterial(120, 80));
        Assert.Equal(93, Normal.ArtMean);
        Assert.Equal(54, PatientVitals.MeanArterial(78, 42));
    }

    [Fact]
    public void Clamped_keeps_every_value_in_range()
    {
        var wild = new PatientVitals(999, -3, 140, 300, 51.27, 400, -10, 90, 500, 400).Clamped();
        Assert.Equal(new PatientVitals(300, 0, 100, 100, 45.0, 300, 0, 40, 300, 300), wild);
        Assert.Equal(36.6, new PatientVitals(80, 14, 99, 38, 36.63, 120, 80, 6, 120, 80).Clamped().Temperature);
    }

    [Fact]
    public void Blend_moves_in_a_straight_line_and_clamps_the_fraction()
    {
        var hypo = new PatientVitals(120, 30, 80, 30, 38.0, 80, 40, 2, 80, 40);
        var half = PatientVitals.Blend(Normal, hypo, 0.5);
        Assert.Equal(100, half.HeartRate);
        Assert.Equal(22, half.RespiratoryRate);
        Assert.Equal(90, half.SpO2);
        Assert.Equal(37.5, half.Temperature);
        Assert.Equal(100, half.ArtSystolic);
        Assert.Equal(Normal, PatientVitals.Blend(Normal, hypo, -1));
        Assert.Equal(hypo, PatientVitals.Blend(Normal, hypo, 7));
    }

    [Fact]
    public void A_ramp_reaches_its_target_at_its_length_and_an_instant_one_at_once()
    {
        var target = Normal with { HeartRate = 140 };
        var ramp = new VitalsRamp(Normal, target, 30);
        Assert.Equal(80, ramp.ValueAt(0).HeartRate);
        Assert.Equal(110, ramp.ValueAt(15).HeartRate);
        Assert.False(ramp.IsDoneAt(29.9));
        Assert.Equal(target, ramp.ValueAt(30));
        Assert.True(ramp.IsDoneAt(30));

        var instant = new VitalsRamp(Normal, target, 0);
        Assert.True(instant.IsDoneAt(0));
        Assert.Equal(target, instant.ValueAt(0));
    }

    [Fact]
    public void Presets_have_unique_names_valid_vitals_and_start_with_normal_adult()
    {
        Assert.Same(PatientPresets.NormalAdult, PatientPresets.All[0]);
        Assert.Equal(PatientPresets.All.Count, PatientPresets.All.Select(p => p.Name).Distinct().Count());
        foreach (var preset in PatientPresets.All)
        {
            Assert.Equal(preset.Vitals, preset.Vitals.Clamped());
            Assert.True(preset.Vitals.ArtDiastolic < preset.Vitals.ArtSystolic, preset.Name);
            Assert.True(preset.Vitals.NibpDiastolic < preset.Vitals.NibpSystolic, preset.Name);
        }
    }

    [Fact]
    public void The_reference_screen_values_are_the_normal_adult()
    {
        Assert.Equal((80, 14, 99, 38), (Normal.HeartRate, Normal.RespiratoryRate, Normal.SpO2, Normal.EtCo2));
        Assert.Equal((120, 80, 93), (Normal.NibpSystolic, Normal.NibpDiastolic, Normal.NibpMean));
    }

    [Fact]
    public void A_sweep_buffer_wraps_and_starts_blank()
    {
        var buffer = new SweepBuffer(3);
        Assert.True(float.IsNaN(buffer[0]));
        buffer.Add(1); buffer.Add(2); buffer.Add(3);
        Assert.Equal(0, buffer.WriteIndex);
        buffer.Add(4);
        Assert.Equal(new[] { 4f, 2f, 3f }, new[] { buffer[0], buffer[1], buffer[2] });
        Assert.Equal(1, buffer.WriteIndex);
        Assert.Equal(4, buffer.Written);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SweepBuffer(1));
    }
}
