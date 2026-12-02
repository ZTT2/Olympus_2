using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The patient monitor driven by the Sim Med engine: rhythms, ECG changes, CPR and scenarios on the traces.</summary>
public class PatientMonitorRhythmTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    private static PatientMonitorViewModel Monitor(PatientPhysiology? physiology = null)
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new PatientMonitorViewModel(Normal, () => time += TimeSpan.FromSeconds(1), physiology);
    }

    private static void Run(PatientMonitorViewModel monitor, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += 1 / 60.0) monitor.Advance(1 / 60.0);
    }

    private static float[] Samples(SweepBuffer b) => Enumerable.Range(0, b.Length).Select(i => b[i]).ToArray();

    /// <summary>Upward crossings of <paramref name="level"/>: one per R wave.</summary>
    private static int Crossings(float[] s, float level)
    {
        var n = 0;
        for (var i = 1; i < s.Length; i++) if (s[i] >= level && s[i - 1] < level) n++;
        return n;
    }

    /// <summary>The intervals between R waves, in samples.</summary>
    private static List<int> RrIntervals(float[] s, float level)
    {
        var at = new List<int>();
        for (var i = 1; i < s.Length; i++) if (s[i] >= level && s[i - 1] < level) at.Add(i);
        return at.Zip(at.Skip(1), (a, b) => b - a).ToList();
    }

    [Fact]
    public void Drugs_given_to_the_engine_show_on_the_monitor()
    {
        var monitor = Monitor();
        monitor.Physiology.GiveBolus(SimDrugs.Ketamine, 3.5);
        Run(monitor, 60);
        Assert.True(monitor.Current.HeartRate > 120, $"HR {monitor.Current.HeartRate}");
        Assert.Equal(monitor.Current, monitor.Shown);
    }

    [Fact]
    public void Ventricular_fibrillation_has_no_R_waves_no_pressure_and_no_pleth()
    {
        var monitor = Monitor();
        monitor.Physiology.SetRhythm(CardiacRhythm.VentricularFibrillation);
        Run(monitor, PatientMonitorViewModel.SweepSeconds);
        var ecg = Samples(monitor.EcgTrace);
        Assert.Equal(0, Crossings(ecg, 0.9f));
        Assert.True(ecg.Max() > 0.3f, "VF should still be coarse");
        Assert.All(Samples(monitor.ArterialTrace), x => Assert.Equal(0f, x));
        Assert.All(Samples(monitor.PlethTrace), x => Assert.Equal(0f, x));
    }

    [Fact]
    public void CPR_shows_compressions_on_the_arterial_line()
    {
        var monitor = Monitor();
        monitor.Physiology.SetRhythm(CardiacRhythm.Asystole);
        monitor.Physiology.Perform(InterventionKind.Cpr);
        Run(monitor, PatientMonitorViewModel.SweepSeconds);
        var art = Samples(monitor.ArterialTrace);
        Assert.InRange(art.Max(), 50f, 56f);
        Assert.InRange(Crossings(art, 40f), 9, 13);   // about 110 a minute over 6 s
    }

    [Fact]
    public void Atrial_fibrillation_is_irregular_and_sinus_is_regular()
    {
        var sinus = Monitor();
        Run(sinus, PatientMonitorViewModel.SweepSeconds);
        var sinusRr = RrIntervals(Samples(sinus.EcgTrace), 0.6f);
        Assert.True(sinusRr.Max() - sinusRr.Min() <= 2);

        var af = Monitor();
        af.Physiology.SetRhythm(CardiacRhythm.AtrialFibrillation);
        Run(af, PatientMonitorViewModel.SweepSeconds * 2);
        var afRr = RrIntervals(Samples(af.EcgTrace), 0.6f);
        Assert.True(afRr.Max() - afRr.Min() > 30, $"AF intervals {string.Join(",", afRr)}");
    }

    [Fact]
    public void Third_degree_block_beats_slowly_with_wide_complexes()
    {
        var monitor = Monitor();
        monitor.Physiology.SetRhythm(CardiacRhythm.ThirdDegreeBlock);
        Run(monitor, PatientMonitorViewModel.SweepSeconds * 2);
        Assert.Equal(36, monitor.Current.HeartRate);
        var ecg = Samples(monitor.EcgTrace);
        Assert.InRange(Crossings(ecg, 0.6f), 3, 5);
        // A wide QRS stays above half its height for far longer than a sinus R wave (about 8 samples).
        var widest = 0;
        for (int i = 0, run = 0; i < ecg.Length; i++) widest = Math.Max(widest, run = ecg[i] > 0.5f ? run + 1 : 0);
        Assert.True(widest > 15, $"widest {widest}");
    }

    [Fact]
    public void A_Brugada_pattern_shows_in_V1_and_ST_depression_in_II()
    {
        var plain = new RhythmGenerator();
        var changed = new RhythmGenerator();
        var morphology = new EcgMorphology(-0.2, 0, 1);
        double plainV1Max = 0, v1Max = 0, plainIiMin = 0, iiStMin = 0;
        for (var i = 0; i < 1500; i++)
        {
            var (pii, pv1) = plain.Next(0.004, 75, CardiacRhythm.Sinus, EcgMorphology.Normal);
            var (ii, v1) = changed.Next(0.004, 75, CardiacRhythm.Sinus, morphology);
            if (plain.BeatTime is > 0.3 and < 0.45) { plainV1Max = Math.Max(plainV1Max, pv1); plainIiMin = Math.Min(plainIiMin, pii); }
            if (changed.BeatTime is > 0.3 and < 0.45) { v1Max = Math.Max(v1Max, v1); iiStMin = Math.Min(iiStMin, ii); }
        }
        Assert.True(v1Max > plainV1Max + 0.2, $"V1 ST {v1Max} vs {plainV1Max}");
        Assert.True(iiStMin < plainIiMin - 0.15, $"II ST {iiStMin} vs {plainIiMin}");
    }

    [Fact]
    public void Plain_sinus_draws_exactly_the_original_ECG()
    {
        var g = new RhythmGenerator();
        double beatTime = 0, beatSeconds = 0.8;
        for (var i = 0; i < 2000; i++)
        {
            var (ii, _) = g.Next(0.004, 75, CardiacRhythm.Sinus, EcgMorphology.Normal);
            beatTime += 0.004;
            if (beatTime >= beatSeconds) beatTime -= beatSeconds;
            Assert.Equal(PatientWaveforms.Ecg(beatTime, beatSeconds), ii, 9);
        }
    }

    [Fact]
    public void Every_rhythm_draws_finite_values_on_every_trace()
    {
        foreach (var rhythm in Enum.GetValues<CardiacRhythm>())
        {
            var monitor = Monitor();
            monitor.Physiology.SetRhythm(rhythm);
            Run(monitor, 3);
            foreach (var trace in Enum.GetValues<MonitorTrace>())
                Assert.All(Samples(monitor.Trace(trace)).Where(x => !float.IsNaN(x)), x => Assert.True(float.IsFinite(x), $"{rhythm} {trace}"));
        }
    }

    [Fact]
    public void A_scenario_phase_moves_the_monitor_to_its_vitals()
    {
        var monitor = Monitor();
        monitor.Physiology.StartScenario(BuiltInScenarios.MotorcycleCrash);
        Assert.Equal(118, monitor.Target.HeartRate);
        Run(monitor, 2);
        Assert.True(monitor.Current.HeartRate >= 118);
        Run(monitor, 120);
        Assert.Equal(1, monitor.Physiology.Scenario!.PhaseIndex);
        Assert.Equal(138, monitor.Target.HeartRate);
    }
}
