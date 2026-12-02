using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>The heart rhythm of a simulated patient.</summary>
public enum CardiacRhythm
{
    Sinus,
    AtrialFibrillation,
    AtrialFlutter,
    SupraventricularTachycardia,
    SinusWithPvcs,
    FirstDegreeBlock,
    MobitzOne,
    ThirdDegreeBlock,
    VentricularTachycardia,
    Torsades,
    VentricularFibrillation,
    PulselessElectricalActivity,
    Asystole,
}

/// <summary>
/// A rhythm's label, whether it gives a pulse, and the heart rate it forces (null = the patient's own rate; a factor
/// scales the patient's rate, as dropped beats do).
/// </summary>
public sealed record RhythmInfo(CardiacRhythm Rhythm, string Name, bool HasPulse, int? FixedRate = null, double RateFactor = 1)
{
    /// <summary>True for a rhythm a defibrillator or cardioversion can convert.</summary>
    public bool IsShockable => Rhythm is CardiacRhythm.VentricularFibrillation or CardiacRhythm.VentricularTachycardia
        or CardiacRhythm.Torsades;

    public override string ToString() => Name;
}

public static class CardiacRhythms
{
    public static readonly IReadOnlyList<RhythmInfo> All =
    [
        new(CardiacRhythm.Sinus, "Sinus", true),
        new(CardiacRhythm.AtrialFibrillation, "Atrial fibrillation", true, RateFactor: 1.2),
        new(CardiacRhythm.AtrialFlutter, "Atrial flutter 2:1", true, 150),
        new(CardiacRhythm.SupraventricularTachycardia, "SVT", true, 185),
        new(CardiacRhythm.SinusWithPvcs, "Sinus with PVCs", true),
        new(CardiacRhythm.FirstDegreeBlock, "First-degree AV block", true),
        new(CardiacRhythm.MobitzOne, "Mobitz I", true, RateFactor: 0.8),
        new(CardiacRhythm.ThirdDegreeBlock, "Third-degree AV block", true, 36),
        new(CardiacRhythm.VentricularTachycardia, "VT with a pulse", true, 170),
        new(CardiacRhythm.Torsades, "Torsades", false, 220),
        new(CardiacRhythm.VentricularFibrillation, "VF", false, 0),
        new(CardiacRhythm.PulselessElectricalActivity, "PEA", false),
        new(CardiacRhythm.Asystole, "Asystole", false, 0),
    ];

    private static readonly Dictionary<CardiacRhythm, RhythmInfo> ByRhythm = All.ToDictionary(r => r.Rhythm);

    public static RhythmInfo Info(CardiacRhythm rhythm) => ByRhythm[rhythm];
}

/// <summary>
/// How the ECG differs from a plain sinus complex: ST shift in lead II (mV, negative = depression), how far the T wave is
/// inverted (0 to 1) and how strongly a Brugada type 1 pattern shows in V1 (0 to 1). Derived from the patient's state.
/// </summary>
public sealed record EcgMorphology(double StShiftMv, double TWaveInversion, double Brugada)
{
    public static readonly EcgMorphology Normal = new(0, 0, 0);

    /// <summary>The changes the monitor shows, in words ("ST depression 1.8 mm in II"); empty when normal.</summary>
    public IReadOnlyList<string> Findings()
    {
        var f = new List<string>();
        if (StShiftMv <= -0.04) f.Add($"ST depression {-StShiftMv * 10:0.0} mm in II");
        if (StShiftMv >= 0.04) f.Add($"ST elevation {StShiftMv * 10:0.0} mm in II");
        if (TWaveInversion > 0.2) f.Add("T-wave inversion");
        if (Brugada > 0.3) f.Add("Coved ST elevation in V1 (Brugada type 1)");
        return f;
    }
}
