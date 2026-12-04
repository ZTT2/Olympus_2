using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// An injury inside the body that a scenario gives the patient (D207): today a liver laceration. Stored by name in scenarios and sent
/// to Sim Rad by name (contract v4), so new kinds (spleen, kidney) go at the end.
/// </summary>
public enum InternalInjuryKind { LiverLaceration }

/// <summary>The solid organ an internal injury is in (Sim Rad contract v4). Sent by name, so new organs go at the end.</summary>
public enum SimOrgan { Liver }

/// <summary>
/// What an internal injury kind is: its name, organ and side (null for a midline or single organ), the bleed site its bleeding runs
/// through, whether that blood collects in the peritoneum (the haemoperitoneum FAST and CT see; a kidney's would not), the abdomen
/// finding it sets when it starts, and its default internal bleed rate by AAST grade (mL/min, grades I to V).
/// </summary>
public sealed record InternalInjuryInfo(
    InternalInjuryKind Kind,
    string Name,
    SimOrgan Organ,
    SimBodySide? Side,
    BleedSite Site,
    bool Intraperitoneal,
    string AbdomenFinding,
    IReadOnlyList<double> RateByGrade)
{
    public override string ToString() => Name;
}

public static class InternalInjuries
{
    /// <summary>The AAST organ injury scale runs from grade I to grade V.</summary>
    public const int MinGrade = 1, MaxGrade = 5;

    /// <summary>
    /// The flow above which an injury counts as actively bleeding (Sim Rad contract v4; a contrast blush on CT), mL/min. Stand-in:
    /// it puts the default grades I-II below it and III-V above it, as the AAST 2018 liver scale has active bleeding from grade III.
    /// </summary>
    public const double ActiveBleedMlPerMin = 2;

    /// <summary>
    /// The haemoperitoneum above which a FAST shows free fluid, mL. Stand-in after Branney et al., J Trauma 1995;39:375 (ultrasound
    /// found free intraperitoneal fluid from about 200 mL, 619 mL on average).
    /// </summary>
    public const double FastPositiveMl = 250;

    /// <summary>The haemoperitoneum above which the abdomen is distended, mL (stand-in, teaching value).</summary>
    public const double DistendedMl = 1500;

    /// <summary>
    /// Every kind. Liver grades follow the AAST organ injury scale, 2018 revision (Kozar et al., J Trauma Acute Care Surg
    /// 2018;85:1119): I-II small haematoma or laceration, III deeper or with active bleeding contained in the liver, IV-V lobar
    /// disruption with active bleeding into the peritoneum (V also juxtahepatic venous injury). The rates are stand-in teaching values
    /// chosen so that grades I-II hardly move a resting adult, III shows in about an hour, and IV-V bring class II shock (15 % of the
    /// blood volume) within about 10-25 minutes untreated; the scale itself gives no rates.
    /// </summary>
    public static readonly IReadOnlyList<InternalInjuryInfo> All =
    [
        new(InternalInjuryKind.LiverLaceration, "Liver laceration", SimOrgan.Liver, null, BleedSite.Liver, true,
            "Tender right upper quadrant", [0.5, 1.5, 10, 40, 100]),
    ];

    private static readonly Dictionary<InternalInjuryKind, InternalInjuryInfo> ByKind = All.ToDictionary(i => i.Kind);

    public static InternalInjuryInfo Info(InternalInjuryKind kind) => ByKind[kind];

    public static int ClampGrade(int grade) => Math.Clamp(grade, MinGrade, MaxGrade);

    /// <summary>The default internal bleed rate of <paramref name="kind"/> at <paramref name="grade"/> (clamped to I-V), mL/min.</summary>
    public static double DefaultRate(InternalInjuryKind kind, int grade) => Info(kind).RateByGrade[ClampGrade(grade) - MinGrade];

    /// <summary>The grade as a Roman numeral, I to V.</summary>
    public static string GradeName(int grade) => ClampGrade(grade) switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => "V" };

    /// <summary>"Liver laceration, AAST grade IV".</summary>
    public static string Name(InternalInjuryKind kind, int grade) => $"{Info(kind).Name}, AAST grade {GradeName(grade)}";
}

/// <summary>
/// An internal injury under way: its kind and AAST grade, when it started, and the bleed its bleeding runs through (rates, controls
/// such as laparotomy or embolisation, and blood loss work as for every bleed).
/// </summary>
public sealed class InternalInjury(int id, InternalInjuryKind kind, int grade, double startedAt, Bleed bleed)
{
    public int Id { get; } = id;
    public InternalInjuryKind Kind { get; } = kind;
    public int Grade { get; } = InternalInjuries.ClampGrade(grade);
    public double StartedAt { get; } = startedAt;
    public Bleed Bleed { get; } = bleed;
    public InternalInjuryInfo Info => InternalInjuries.Info(Kind);
    public string Name => InternalInjuries.Name(Kind, Grade);
}
