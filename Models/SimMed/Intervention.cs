using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>The ABCDE letter an intervention, an ABCDE finding or an event belongs to.</summary>
public enum AbcdeLetter { A, B, C, D, E }

/// <summary>A treatment other than a drug (instructor console, Treat › "Interventions").</summary>
public enum InterventionKind
{
    Suction, OralAirway, BagValveMask, Intubation, SurgicalAirway,
    Oxygen, Cpap, NeedleDecompression, ChestTube, Ventilator,
    IvAccess, IoAccess, Transfusion, Cpr, Defibrillation, Cardioversion, Pacing, PelvicBinder,
    CervicalCollar, GlucoseCheck, HeadUp,
    WarmBlankets, ForcedAirWarmer, IcePacks, EvaporativeCooling, Splint, Exposure,
    // D247: what Sim Rad draws on a chest film when it was done (no effect on the physiology); at the end so stored values keep their numbers
    CentralLine, DefibPads, EcgElectrodes,
}

/// <summary>
/// An intervention's ABCDE letter, label, action key (what scenarios and expected actions refer to) and whether it keeps
/// running until stopped (oxygen, CPR, warming) or is done once (intubation, a shock).
/// </summary>
public sealed record InterventionInfo(InterventionKind Kind, AbcdeLetter Letter, string Name, string Key, bool Ongoing);

public static class Interventions
{
    private static InterventionInfo I(InterventionKind k, AbcdeLetter l, string name, string key, bool ongoing = false) =>
        new(k, l, name, key, ongoing);

    public static readonly IReadOnlyList<InterventionInfo> All =
    [
        I(InterventionKind.Suction, AbcdeLetter.A, "Suction airway", "suction"),
        I(InterventionKind.OralAirway, AbcdeLetter.A, "Oral airway", "opa"),
        I(InterventionKind.BagValveMask, AbcdeLetter.A, "Bag-valve-mask", "bvm", true),
        I(InterventionKind.Intubation, AbcdeLetter.A, "Intubate", "intubate"),
        I(InterventionKind.SurgicalAirway, AbcdeLetter.A, "Surgical airway", "cric"),
        I(InterventionKind.Oxygen, AbcdeLetter.B, "Oxygen, non-rebreather", "o2", true),
        I(InterventionKind.Cpap, AbcdeLetter.B, "CPAP", "cpap", true),
        I(InterventionKind.NeedleDecompression, AbcdeLetter.B, "Needle decompression", "needle"),
        I(InterventionKind.ChestTube, AbcdeLetter.B, "Chest tube", "chesttube"),
        I(InterventionKind.Ventilator, AbcdeLetter.B, "Ventilator", "vent", true),
        I(InterventionKind.IvAccess, AbcdeLetter.C, "IV access", "iv"),
        I(InterventionKind.IoAccess, AbcdeLetter.C, "IO access", "io"),
        I(InterventionKind.Transfusion, AbcdeLetter.C, "Transfuse O-negative unit", "blood"),
        I(InterventionKind.Cpr, AbcdeLetter.C, "CPR", "cpr", true),
        I(InterventionKind.Defibrillation, AbcdeLetter.C, "Defibrillate", "defib"),
        I(InterventionKind.Cardioversion, AbcdeLetter.C, "Synchronised cardioversion", "cardiovert"),
        I(InterventionKind.Pacing, AbcdeLetter.C, "Transcutaneous pacing", "pace", true),
        I(InterventionKind.PelvicBinder, AbcdeLetter.C, "Pelvic binder", "binder"),
        I(InterventionKind.CentralLine, AbcdeLetter.C, "Central line (right IJ)", "cvc"),
        I(InterventionKind.DefibPads, AbcdeLetter.C, "Defib pads on", "pads"),
        I(InterventionKind.EcgElectrodes, AbcdeLetter.C, "ECG electrodes on", "ecg"),
        I(InterventionKind.CervicalCollar, AbcdeLetter.D, "C-collar", "collar"),
        I(InterventionKind.GlucoseCheck, AbcdeLetter.D, "Point-of-care glucose", "glucose"),
        I(InterventionKind.HeadUp, AbcdeLetter.D, "Head up 30°", "headup", true),
        I(InterventionKind.WarmBlankets, AbcdeLetter.E, "Warm blankets", "warm", true),
        I(InterventionKind.ForcedAirWarmer, AbcdeLetter.E, "Forced-air warmer", "bair", true),
        I(InterventionKind.IcePacks, AbcdeLetter.E, "Ice packs", "ice", true),
        I(InterventionKind.EvaporativeCooling, AbcdeLetter.E, "Evaporative cooling", "cooling", true),
        I(InterventionKind.Splint, AbcdeLetter.E, "Splint limb", "splint"),
        I(InterventionKind.Exposure, AbcdeLetter.E, "Expose and log-roll", "expose"),
    ];

    private static readonly Dictionary<InterventionKind, InterventionInfo> ByKind = All.ToDictionary(i => i.Kind);

    public static InterventionInfo Info(InterventionKind kind) => ByKind[kind];

    public static InterventionInfo? FindByKey(string key) => All.FirstOrDefault(i => i.Key == key);
}
