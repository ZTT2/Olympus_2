using System;

namespace Olympus_2.Models.SimMed;

/// <summary>Which ECG lead a sample is for.</summary>
public enum EcgLead { II, V1 }

/// <summary>
/// One beat of the rhythm generator: its length, whether it has a P wave, its PR interval, whether the QRS follows
/// (a dropped beat has none), whether the QRS is ventricular (wide), and whether it gives a pulse.
/// </summary>
internal readonly record struct Beat(double Length, bool HasP, double Pr, bool Conducted, bool Ventricular, bool Perfusing)
{
    public static Beat Sinus(double length) => new(length, true, PatientWaveforms.NormalPr, true, false, true);
}

/// <summary>
/// Draws the patient monitor's ECG (lead II and V1) for every <see cref="CardiacRhythm"/>, with the patient's
/// <see cref="EcgMorphology"/>, and keeps the beat clock the pulse traces follow. A beat keeps its length when the rate
/// changes (no jump in the trace) but ends early when the new rate asks for a shorter one, so a recovery from a very slow
/// rate beats again at once. Plain sinus rhythm with a normal ECG is drawn exactly as before this generator existed.
/// Deterministic for a given seed.
/// </summary>
public sealed class RhythmGenerator(int seed = 1)
{
    private readonly Random _random = new(seed);
    private Beat _beat = Beat.Sinus(1);
    private Beat _previous = Beat.Sinus(1);
    private double _beatTime;
    private double _time;
    private long _count;
    private bool _started;

    /// <summary>Seconds since the current beat started, and its length (for the pulse traces).</summary>
    public double BeatTime => _beatTime;
    public double BeatSeconds => _beat.Length;

    /// <summary>True when the current beat gives a pulse (false for a dropped beat or a rhythm without output).</summary>
    public bool Perfusing => _beat.Perfusing && _beat.Conducted;

    /// <summary>
    /// Advances by <paramref name="dt"/> seconds at <paramref name="heartRate"/> and returns the ECG in mV for both leads.
    /// </summary>
    public (double II, double V1) Next(double dt, int heartRate, CardiacRhythm rhythm, EcgMorphology morphology)
    {
        _time += dt;
        var info = CardiacRhythms.Info(rhythm);
        var rate = BeatSecondsFor(heartRate);
        if (!_started)
        {
            _started = true;
            _beat = NewBeat(rate, rhythm, info) with { Length = rate };
            _previous = _beat;
        }

        _beatTime += dt;
        var limit = Math.Min(_beat.Length, rate);
        if (_beatTime >= limit)
        {
            _beatTime = limit == _beat.Length ? _beatTime - limit : 0;
            _previous = _beat;
            _beat = NewBeat(rate, rhythm, info);
            _count++;
        }

        switch (rhythm)
        {
            case CardiacRhythm.VentricularFibrillation:
                return (Fibrillation(_time), -0.8 * Fibrillation(_time + 0.13));
            case CardiacRhythm.Torsades:
                return (Torsades(_time), -0.8 * Torsades(_time));
            case CardiacRhythm.Asystole:
                return (0.02 * Math.Sin(0.7 * _time), 0.02 * Math.Sin(0.7 * _time + 1));
        }

        if ((rhythm is CardiacRhythm.Sinus or CardiacRhythm.PulselessElectricalActivity) && IsPlain(morphology))
        {
            var plain = PatientWaveforms.Ecg(_beatTime, _beat.Length);
            return (plain, Lead(EcgLead.V1, morphology));
        }
        return (Lead(EcgLead.II, morphology) + Baseline(rhythm, EcgLead.II), Lead(EcgLead.V1, morphology) + Baseline(rhythm, EcgLead.V1));
    }

    private double Lead(EcgLead lead, EcgMorphology m) =>
        PatientWaveforms.EcgComplex(_beatTime, _beat, m, lead) + PatientWaveforms.EcgComplex(_beatTime + _previous.Length, _previous, m, lead);

    private static bool IsPlain(EcgMorphology m) =>
        Math.Abs(m.StShiftMv) < 0.005 && m.TWaveInversion < 0.005 && m.Brugada < 0.005;

    private Beat NewBeat(double rate, CardiacRhythm rhythm, RhythmInfo info)
    {
        var b = Beat.Sinus(rate);
        b = rhythm switch
        {
            CardiacRhythm.AtrialFibrillation => b with { HasP = false, Length = rate * (0.6 + 0.8 * _random.NextDouble()) },
            CardiacRhythm.AtrialFlutter or CardiacRhythm.SupraventricularTachycardia => b with { HasP = false },
            CardiacRhythm.SinusWithPvcs when _count % 5 == 3 => b with { HasP = false, Ventricular = true, Length = rate * 1.4 },
            CardiacRhythm.FirstDegreeBlock => b with { Pr = 0.30 },
            CardiacRhythm.MobitzOne => (_count % 4) switch
            {
                3 => b with { Pr = 0.40, Conducted = false },
                var k => b with { Pr = PatientWaveforms.NormalPr + 0.08 * k },
            },
            CardiacRhythm.ThirdDegreeBlock or CardiacRhythm.VentricularTachycardia => b with { HasP = false, Ventricular = true },
            CardiacRhythm.PulselessElectricalActivity => b with { Perfusing = false },
            _ => b,
        };
        return info.HasPulse ? b : b with { Perfusing = false };
    }

    /// <summary>The waves between complexes: flutter waves, fibrillatory baseline, dissociated P waves.</summary>
    private double Baseline(CardiacRhythm rhythm, EcgLead lead) => rhythm switch
    {
        CardiacRhythm.AtrialFlutter => (lead == EcgLead.II ? -0.18 : 0.08) * (((_time * 5) % 1) - 0.5),
        CardiacRhythm.AtrialFibrillation => 0.05 * Math.Sin(2 * Math.PI * 6 * _time) + 0.03 * Math.Sin(2 * Math.PI * 8.5 * _time + 2),
        CardiacRhythm.ThirdDegreeBlock => (lead == EcgLead.II ? 0.15 : 0.08) * Gauss(_time % 0.8, 0.08, 0.022),
        _ => 0,
    };

    private static double Fibrillation(double t) =>
        0.35 * Math.Sin(2 * Math.PI * 5.1 * t + 0.4) * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 0.7 * t))
        + 0.2 * Math.Sin(2 * Math.PI * 7.3 * t + 1) + 0.1 * Math.Sin(2 * Math.PI * 9.1 * t + 2);

    private static double Torsades(double t) =>
        Math.Sin(2 * Math.PI * 3.6 * t) * (0.4 + 0.7 * Math.Abs(Math.Sin(Math.PI * t / 2.5)));

    private static double Gauss(double x, double centre, double width)
    {
        var z = (x - centre) / width;
        return Math.Exp(-0.5 * z * z);
    }

    /// <summary>Seconds per beat; infinite with no heart rate (a flat line).</summary>
    public static double BeatSecondsFor(int heartRate) => heartRate > 0 ? 60.0 / heartRate : double.PositiveInfinity;
}
