using System;

namespace Olympus_2.Models.SimMed;

public static partial class PatientWaveforms
{
    /// <summary>The PR interval of a normal beat, seconds (P peak to R peak is this less 0.04 s).</summary>
    public const double NormalPr = 0.16;

    /// <summary>
    /// One beat's ECG in <paramref name="lead"/> at <paramref name="t"/> seconds after the beat started, in mV, with the
    /// patient's morphology: ST shift and T inversion in II, a Brugada type 1 (coved) pattern in V1. A ventricular beat
    /// is wide with a discordant T; a dropped beat is a P wave alone. 0 outside the beat's reach.
    /// </summary>
    internal static double EcgComplex(double t, Beat beat, EcgMorphology m, EcgLead lead)
    {
        if (t < 0 || !double.IsFinite(beat.Length) || t > 2.5) return 0;
        var r = 0.08 + beat.Pr - 0.04;
        var y = beat.HasP ? (lead == EcgLead.II ? 0.15 : 0.08) * Gauss(t, 0.08, 0.022) : 0;
        if (!beat.Conducted) return y;
        if (beat.Ventricular)
        {
            var s = lead == EcgLead.II ? 1 : -1.1;
            return y + s * Gauss(t, r, 0.04) - 0.4 * s * Gauss(t, r + 0.12, 0.05) - 0.35 * s * Gauss(t, r + 0.32, 0.08);
        }
        var tWave = r + 0.30 * Math.Sqrt(Math.Min(beat.Length, 1.5));
        if (lead == EcgLead.II)
        {
            y += -0.12 * Gauss(t, r - 0.022, 0.008) + 1.20 * Gauss(t, r, 0.010) - 0.30 * Gauss(t, r + 0.022, 0.009);
            y += m.StShiftMv * Plateau(t, r + 0.04, tWave);
            y += 0.30 * (1 - 1.6 * m.TWaveInversion) * Gauss(t, tWave, 0.045);
            return y;
        }
        var b = m.Brugada;
        y += 0.25 * Gauss(t, r - 0.01, 0.010) - 0.90 * Gauss(t, r + 0.02, 0.014);
        y += b * (0.45 * Gauss(t, r + 0.05, 0.03) + 0.34 * Math.Max(0, 1 - Math.Abs(t - (r + 0.14)) / 0.12));
        y += (0.10 * (1 - b) - 0.25 * b) * Gauss(t, tWave, 0.05);
        return y;
    }

    /// <summary>1 between <paramref name="from"/> and <paramref name="to"/>, ramping in over 30 ms and out over 80 ms.</summary>
    private static double Plateau(double t, double from, double to)
    {
        if (t < from) return 0;
        var rise = Math.Min(1, (t - from) / 0.03);
        return t < to ? rise : Math.Max(0, 1 - (t - to) / 0.08);
    }

    /// <summary>Chest compressions on the ECG and arterial line: about 110 a minute, 0 to 1.</summary>
    public static double Compression(double seconds)
    {
        var p = seconds * 110 / 60 % 1;
        return p < 0.45 ? Math.Sin(Math.PI * p / 0.45) : 0;
    }
}
