using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// An acute problem the simulated patient develops during a run (instructor console, Assess › "Complications"):
/// started by the instructor, a scenario phase, or a drug (succinylcholine in a susceptible patient, lytics).
/// </summary>
public enum ComplicationKind
{
    TensionPneumothorax, Anaphylaxis, SepticShock, InferiorStemi, IntracranialHaemorrhage, IschaemicStroke,
    Hypoglycaemia, Hyperkalaemia, OpioidOverdose, MassivePulmonaryEmbolism, StatusEpilepticus, Hypothermia,
    HeatStroke, MalignantHyperthermia, Laryngospasm, Haemothorax,
}

/// <summary>
/// What a complication does once fully developed (<see cref="Effect"/> on the vitals, <see cref="TemperatureChange"/>
/// in °C, <see cref="StShiftMv"/> on the ECG), how long it takes to develop, the action keys that treat it (a drug key or
/// an intervention key), whether treatment only partly reverses it, and the ABCDE findings it sets.
/// </summary>
public sealed record ComplicationInfo(
    ComplicationKind Kind,
    string Name,
    VitalsEffect Effect,
    double OnsetSeconds,
    IReadOnlyList<string> TreatedBy,
    IReadOnlyDictionary<string, string> Findings)
{
    public double TemperatureChange { get; init; }
    public double StShiftMv { get; init; }

    /// <summary>True when treatment leaves part of the effect for longer (sepsis on a pressor).</summary>
    public bool PartialRecovery { get; init; }

    public override string ToString() => Name;
}

public static class Complications
{
    private static ComplicationInfo X(ComplicationKind k, string name, VitalsEffect e, double onset, string[] treatedBy,
        params (string Key, string Value)[] findings) =>
        new(k, name, e, onset, treatedBy, findings.ToDictionary(f => f.Key, f => f.Value));

    public static readonly IReadOnlyList<ComplicationInfo> All =
    [
        X(ComplicationKind.TensionPneumothorax, "Tension pneumothorax (right)",
            new(HeartRate: 35, Systolic: -45, Diastolic: -25, RespiratoryRate: 14, SpO2: -14), 90, ["needle", "chesttube"],
            ("breath", "Absent right"), ("trachea", "Deviated left"), ("jvp", "Raised")),
        X(ComplicationKind.Anaphylaxis, "Anaphylaxis",
            new(HeartRate: 40, Systolic: -55, Diastolic: -35, RespiratoryRate: 12, SpO2: -10), 60, ["epinephrine"],
            ("airway", "Stridor"), ("breath", "Wheeze"), ("skin", "Urticaria")),
        X(ComplicationKind.SepticShock, "Septic shock",
            new(HeartRate: 35, Systolic: -40, Diastolic: -30, RespiratoryRate: 10), 300, ["norepinephrine"],
            ("skin", "Warm, flushed")) with { TemperatureChange = 2.2, PartialRecovery = true },
        X(ComplicationKind.InferiorStemi, "Inferior STEMI", new(HeartRate: -20, Systolic: -25, Diastolic: -12), 60, [])
            with { StShiftMv = 0.25 },
        X(ComplicationKind.IntracranialHaemorrhage, "Intracranial haemorrhage",
            new(HeartRate: -25, Systolic: 45, Diastolic: 20, RespiratoryRate: -4), 120, [],
            ("gcs", "9"), ("pupils", "Left blown")),
        X(ComplicationKind.IschaemicStroke, "Ischaemic stroke (left MCA)", new(Systolic: 30, Diastolic: 12), 30,
            ["alteplase", "tenecteplase"], ("gcs", "13"), ("motor", "Right weakness")),
        X(ComplicationKind.Hypoglycaemia, "Hypoglycaemia", new(HeartRate: 20), 30, ["dextrose"],
            ("gcs", "10"), ("glucose", "1.9 mmol/L"), ("skin", "Sweaty")),
        X(ComplicationKind.Hyperkalaemia, "Hyperkalaemia (K 7.4)", new(HeartRate: -30), 60, ["calcium"]),
        X(ComplicationKind.OpioidOverdose, "Opioid overdose", new(RespiratoryRate: -10, SpO2: -12, EtCo2: 20), 30,
            ["naloxone", "bvm", "intubate"], ("gcs", "7"), ("pupils", "Pinpoint"), ("airway", "Snoring")),
        X(ComplicationKind.MassivePulmonaryEmbolism, "Massive pulmonary embolism",
            new(HeartRate: 40, Systolic: -40, Diastolic: -20, RespiratoryRate: 14, SpO2: -15), 120, ["alteplase", "tenecteplase"],
            ("jvp", "Raised")),
        X(ComplicationKind.StatusEpilepticus, "Status epilepticus",
            new(HeartRate: 30, Systolic: 25, RespiratoryRate: 6, SpO2: -8), 10, ["midazolam"],
            ("gcs", "3"), ("pupils", "Equal, sluggish")) with { TemperatureChange = 0.8 },
        X(ComplicationKind.Hypothermia, "Hypothermia", new(HeartRate: -30, RespiratoryRate: -4), 600, ["warm", "bair"],
            ("skin", "Cold, mottled")) with { TemperatureChange = -6 },
        X(ComplicationKind.HeatStroke, "Heat stroke", new(HeartRate: 40, Systolic: -20), 300, ["ice", "cooling"],
            ("gcs", "11"), ("skin", "Hot, dry")) with { TemperatureChange = 4 },
        X(ComplicationKind.MalignantHyperthermia, "Malignant hyperthermia",
            new(HeartRate: 45, RespiratoryRate: 10, EtCo2: 35), 240, ["dantrolene"], ("skin", "Hot, rigid jaw"))
            with { TemperatureChange = 2.5 },
        X(ComplicationKind.Laryngospasm, "Laryngospasm", new(RespiratoryRate: -14, SpO2: -18, EtCo2: -30), 20,
            ["bvm", "succinylcholine"], ("airway", "Obstructed, stridor")),
        X(ComplicationKind.Haemothorax, "Haemothorax (left)", new(RespiratoryRate: 8, SpO2: -8), 120, ["chesttube"],
            ("breath", "Dull left base")),
    ];

    private static readonly Dictionary<ComplicationKind, ComplicationInfo> ByKind = All.ToDictionary(c => c.Kind);

    public static ComplicationInfo Info(ComplicationKind kind) => ByKind[kind];
}

/// <summary>A complication under way: when it started and, once treated or resolved, when.</summary>
public sealed class ActiveComplication(ComplicationKind kind, double startedAt)
{
    public ComplicationKind Kind { get; } = kind;
    public double StartedAt { get; } = startedAt;
    public double? ResolvedAt { get; internal set; }
    public ComplicationInfo Info => Complications.Info(Kind);
    public bool IsActive => ResolvedAt is null;

    /// <summary>How far the complication shows at <paramref name="now"/> (0 to 1): it develops over its onset and fades after treatment.</summary>
    public double Strength(double now)
    {
        var onset = Info.OnsetSeconds <= 0 ? 1 : Info.OnsetSeconds;
        var k = System.Math.Clamp((now - StartedAt) / onset, 0, 1);
        if (ResolvedAt is { } r) k *= System.Math.Max(0, 1 - (now - r) / (Info.PartialRecovery ? 240.0 : 90.0));
        return k;
    }
}
