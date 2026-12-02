using System;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// Synthetic waveforms for the Sim Med patient monitor. Cardiac traces take the time since the beat started and the
/// beat's length (both in seconds); breathing traces take the phase of the breath (0 to 1). Shapes are for teaching,
/// not physiological models.
/// </summary>
public static partial class PatientWaveforms
{
    /// <summary>Time from the start of a beat to the R wave, in seconds.</summary>
    public const double RWaveTime = 0.20;

    /// <summary>Delay from the R wave to the arterial upstroke, and to the pleth upstroke (pulse transit), in seconds.</summary>
    public const double ArterialDelay = 0.10;
    public const double PlethDelay = 0.22;

    /// <summary>Fraction of a breath spent breathing in.</summary>
    public const double InspiratoryFraction = 0.4;

    /// <summary>
    /// ECG lead II in mV: P, QRS and T waves. QRS and PR are fixed; T moves with the beat length (QT ∝ √RR). Waves
    /// that run past the end of a beat carry into the next (at fast rates T meets the next P), so the trace never steps.
    /// </summary>
    public static double Ecg(double secondsIntoBeat, double beatSeconds)
    {
        if (!double.IsFinite(beatSeconds) || beatSeconds <= 0) return 0;
        return Periodic(EcgBeat, secondsIntoBeat, beatSeconds);
    }

    private static double EcgBeat(double t, double beatSeconds)
    {
        var tWave = RWaveTime + 0.30 * Math.Sqrt(beatSeconds);
        return 0.15 * Gauss(t, RWaveTime - 0.12, 0.022)
               - 0.12 * Gauss(t, RWaveTime - 0.022, 0.008)
               + 1.20 * Gauss(t, RWaveTime, 0.010)
               - 0.30 * Gauss(t, RWaveTime + 0.022, 0.009)
               + 0.30 * Gauss(t, tWave, 0.045);
    }

    /// <summary>
    /// One arterial pulse, 0 at the start and end of the beat and exactly 1 at its systolic peak: upstroke, fall to
    /// the dicrotic notch, a small dicrotic wave, then diastolic run-off. Narrower when beats are short.
    /// </summary>
    public static double Pulse(double secondsIntoPulse, double beatSeconds)
    {
        if (!double.IsFinite(beatSeconds) || beatSeconds <= 0) return 0;
        var x = secondsIntoPulse;
        if (x <= 0 || x >= beatSeconds) return 0;
        var k = Math.Min(1, beatSeconds / 0.8);
        var rise = 0.10 * k;
        var notch = 0.30 * k;
        var wave = 0.07 * k;
        if (x < rise) return 0.5 - 0.5 * Math.Cos(Math.PI * x / rise);
        if (x < notch) return 1 - 0.55 * Math.Pow((x - rise) / (notch - rise), 0.8);
        if (x < notch + wave) return 0.45 + 0.08 * Math.Sin(Math.PI * (x - notch) / wave);
        var runOff = Math.Max(beatSeconds - (notch + wave), 1e-3);
        return 0.45 * Math.Pow(Math.Max(0, 1 - (x - notch - wave) / runOff), 1.3);
    }

    /// <summary>Arterial pressure in mmHg: diastolic at rest, systolic at the peak.</summary>
    public static double Arterial(double secondsIntoBeat, double beatSeconds, int systolic, int diastolic)
    {
        var shape = Pulse(Delayed(secondsIntoBeat, ArterialDelay, beatSeconds), beatSeconds);
        return diastolic + (systolic - diastolic) * shape;
    }

    /// <summary>Plethysmograph, 0 to 1 (relative amplitude).</summary>
    public static double Pleth(double secondsIntoBeat, double beatSeconds) =>
        Pulse(Delayed(secondsIntoBeat, PlethDelay, beatSeconds), beatSeconds);

    /// <summary>Central venous pressure in mmHg: a, c and v waves around <paramref name="mean"/>.</summary>
    public static double CentralVenous(double secondsIntoBeat, double beatSeconds, int mean)
    {
        if (!double.IsFinite(beatSeconds) || beatSeconds <= 0) return mean;
        return mean - 1.4 + Periodic(CvpBeat, secondsIntoBeat, beatSeconds);
    }

    private static double CvpBeat(double t, double beatSeconds)
    {
        var k = Math.Min(1, beatSeconds / 0.8);
        return 2.6 * Gauss(t, RWaveTime - 0.06, 0.035)
                   + 1.2 * Gauss(t, RWaveTime + 0.06, 0.025)
                   + 2.0 * Gauss(t, RWaveTime + 0.40 * k, 0.06);
    }

    /// <summary>One beat's shape plus the tails of the beats before and after it.</summary>
    private static double Periodic(Func<double, double, double> beat, double t, double beatSeconds) =>
        beat(t, beatSeconds) + beat(t + beatSeconds, beatSeconds) + beat(t - beatSeconds, beatSeconds);

    /// <summary>Respiratory (impedance) trace, 0 to 1: rises while breathing in, falls while breathing out.</summary>
    public static double Respiration(double breathPhase)
    {
        var p = Wrap(breathPhase);
        return p < InspiratoryFraction
            ? 0.5 - 0.5 * Math.Cos(Math.PI * p / InspiratoryFraction)
            : 0.5 + 0.5 * Math.Cos(Math.PI * (p - InspiratoryFraction) / (1 - InspiratoryFraction));
    }

    /// <summary>
    /// Capnogram in mmHg: near zero while breathing in, a sharp rise as breathing out starts, a plateau that slopes up
    /// to <paramref name="endTidal"/> at its end, then a sharp fall.
    /// </summary>
    public static double Capnogram(double breathPhase, int endTidal)
    {
        var p = Wrap(breathPhase);
        const double riseEnd = InspiratoryFraction + 0.07;
        const double plateauEnd = 0.94;
        if (p < InspiratoryFraction) return 0;
        if (p < riseEnd) return endTidal * 0.88 * Smooth((p - InspiratoryFraction) / (riseEnd - InspiratoryFraction));
        if (p < plateauEnd) return endTidal * (0.88 + 0.12 * (p - riseEnd) / (plateauEnd - riseEnd));
        return endTidal * (1 - Smooth((p - plateauEnd) / (1 - plateauEnd)));
    }

    private static double Delayed(double t, double delay, double beatSeconds)
    {
        if (!double.IsFinite(beatSeconds) || beatSeconds <= 0) return 0;
        var x = t - RWaveTime - delay;
        x %= beatSeconds;
        return x < 0 ? x + beatSeconds : x;
    }

    private static double Gauss(double x, double centre, double width)
    {
        var z = (x - centre) / width;
        return Math.Exp(-0.5 * z * z);
    }

    private static double Smooth(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * (3 - 2 * u);
    }

    private static double Wrap(double phase)
    {
        var p = phase % 1;
        return p < 0 ? p + 1 : p;
    }
}
