using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>A unit a dose or an infusion rate is given in.</summary>
public enum DoseUnit
{
    MgPerKg,
    McgPerKg,
    Mg,
    Mcg,
    Ml,
    MgPerKgPerHour,
    McgPerKgPerMinute,
    MlPerHour,
}

/// <summary>Labels and conversions of <see cref="DoseUnit"/>.</summary>
public static class DoseUnits
{
    public static string Label(DoseUnit unit) => unit switch
    {
        DoseUnit.MgPerKg => "mg/kg",
        DoseUnit.McgPerKg => "mcg/kg",
        DoseUnit.Mg => "mg",
        DoseUnit.Mcg => "mcg",
        DoseUnit.Ml => "mL",
        DoseUnit.MgPerKgPerHour => "mg/kg/h",
        DoseUnit.McgPerKgPerMinute => "mcg/kg/min",
        DoseUnit.MlPerHour => "mL/h",
        _ => unit.ToString(),
    };

    /// <summary>True for a unit per kilogram of body weight.</summary>
    public static bool IsPerKg(DoseUnit unit) =>
        unit is DoseUnit.MgPerKg or DoseUnit.McgPerKg or DoseUnit.MgPerKgPerHour or DoseUnit.McgPerKgPerMinute;

    /// <summary>True for a rate (per hour or per minute) rather than a single dose.</summary>
    public static bool IsRate(DoseUnit unit) =>
        unit is DoseUnit.MgPerKgPerHour or DoseUnit.McgPerKgPerMinute or DoseUnit.MlPerHour;
}

/// <summary>
/// How much drug one millilitre of the prepared syringe or bag holds, in <see cref="Unit"/> (mg, mcg or mL; mL means the
/// fluid itself, 1 mL per mL).
/// </summary>
public sealed record DrugConcentration(double AmountPerMl, DoseUnit Unit)
{
    public static readonly DrugConcentration Fluid = new(1, DoseUnit.Ml);

    public override string ToString() =>
        Unit == DoseUnit.Ml ? "fluid" : $"{AmountPerMl:0.###} {DoseUnits.Label(Unit)}/mL";
}

/// <summary>Changes to the vitals (beats/min, mmHg, breaths/min, %, mmHg) a drug causes at its reference dose.</summary>
public sealed record VitalsEffect(
    double HeartRate = 0,
    double Systolic = 0,
    double Diastolic = 0,
    double RespiratoryRate = 0,
    double SpO2 = 0,
    double EtCo2 = 0)
{
    public static readonly VitalsEffect None = new();
}

/// <summary>
/// A drug in the Sim Med library. <see cref="Effect"/> is what <see cref="ReferenceBolus"/> (a usual adult dose) does at
/// its peak; other doses scale it (<see cref="Pharmacology.Response"/>). Onset and offset follow an effect-site model:
/// <see cref="HalfLifeSeconds"/> for the fall in plasma, <see cref="EffectSiteRatePerSecond"/> (ke0) for how quickly the
/// effect follows. Teaching values to be reviewed by the site's clinical educator, not dosing guidance.
/// </summary>
public sealed record SimDrug(
    string Key,
    string Name,
    string DrugClass,
    DoseUnit BolusUnit,
    double ReferenceBolus,
    DrugConcentration Concentration,
    double HalfLifeSeconds,
    double EffectSiteRatePerSecond,
    VitalsEffect Effect)
{
    /// <summary>The unit and usual rate of an infusion of this drug; null when it is not given as an infusion.</summary>
    public DoseUnit? InfusionUnit { get; init; }
    public double ReferenceInfusionRate { get; init; }

    /// <summary>False for drugs only given as an infusion (no bolus).</summary>
    public bool CanBolus { get; init; } = true;

    /// <summary>
    /// The effect-site intensity (1 = the reference dose at its peak) above which this drug can unmask a Brugada
    /// pattern in a patient with latent Brugada; null when it doesn't.
    /// </summary>
    public double? BrugadaThreshold { get; init; }

    /// <summary>The key of a drug this one reverses (naloxone → fentanyl); null when none.</summary>
    public string? Reverses { get; init; }

    /// <summary>True for a thrombolytic: every bleed runs faster while it is on board, and bleeding risks apply.</summary>
    public bool IsLytic { get; init; }

    /// <summary>Multiplier on every bleed while this drug acts (tranexamic acid 0.7); 1 = none.</summary>
    public double BleedingFactor { get; init; } = 1;

    /// <summary>The mL of this fluid that stay in the circulation per mL given (crystalloid about a quarter); 0 for drugs.</summary>
    public double VolumeFraction { get; init; }

    public bool CanInfuse => InfusionUnit is not null;

    public override string ToString() => Name;
}

/// <summary>The built-in Sim Med drug library. Teaching values, reviewed by a clinical educator before use in a course.</summary>
public static class SimDrugs
{
    private static SimDrug D(string key, string name, string cls, DoseUnit unit, double reference, DrugConcentration conc,
        double halfLife, double ke0, VitalsEffect effect) => new(key, name, cls, unit, reference, conc, halfLife, ke0, effect);

    private static DrugConcentration Mg(double perMl) => new(perMl, DoseUnit.Mg);
    private static DrugConcentration Mcg(double perMl) => new(perMl, DoseUnit.Mcg);

    public static readonly SimDrug Ketamine = D("ketamine", "Ketamine", "Induction", DoseUnit.MgPerKg, 1.0, Mg(10), 600, 0.12,
            new VitalsEffect(HeartRate: 18, Systolic: 12, Diastolic: 7, RespiratoryRate: -2))
        with { InfusionUnit = DoseUnit.MgPerKgPerHour, ReferenceInfusionRate = 1.0, BrugadaThreshold = 1.8 };

    public static readonly SimDrug Fentanyl = D("fentanyl", "Fentanyl", "Analgesia", DoseUnit.McgPerKg, 1.5, Mcg(50), 900, 0.1,
            new VitalsEffect(HeartRate: -8, Systolic: -10, Diastolic: -6, RespiratoryRate: -6, SpO2: -3, EtCo2: 6))
        with { InfusionUnit = DoseUnit.McgPerKgPerMinute, ReferenceInfusionRate = 0.02 };

    public static readonly IReadOnlyList<SimDrug> All =
    [
        Ketamine,
        D("propofol", "Propofol", "Induction", DoseUnit.MgPerKg, 1.5, Mg(10), 300, 0.2,
                new VitalsEffect(HeartRate: -6, Systolic: -28, Diastolic: -16, RespiratoryRate: -9, SpO2: -4))
            with { InfusionUnit = DoseUnit.McgPerKgPerMinute, ReferenceInfusionRate = 50 },
        D("etomidate", "Etomidate", "Induction", DoseUnit.MgPerKg, 0.3, Mg(2), 300, 0.2,
            new VitalsEffect(Systolic: -4, Diastolic: -2, RespiratoryRate: -6, SpO2: -2)),
        Fentanyl,
        D("midazolam", "Midazolam", "Sedation", DoseUnit.MgPerKg, 0.05, Mg(1), 1200, 0.08,
            new VitalsEffect(HeartRate: 2, Systolic: -10, Diastolic: -6, RespiratoryRate: -4, SpO2: -2, EtCo2: 4)),
        D("rocuronium", "Rocuronium", "Paralytic", DoseUnit.MgPerKg, 1.2, Mg(10), 1500, 0.15,
            new VitalsEffect(RespiratoryRate: -30, SpO2: -6)),
        D("epinephrine", "Epinephrine", "Pressor", DoseUnit.Mcg, 20, Mcg(10), 120, 0.4,
                new VitalsEffect(HeartRate: 25, Systolic: 35, Diastolic: 15))
            with { InfusionUnit = DoseUnit.McgPerKgPerMinute, ReferenceInfusionRate = 0.05 },
        D("norepinephrine", "Norepinephrine", "Pressor", DoseUnit.Mcg, 8, Mcg(16), 120, 0.4,
                new VitalsEffect(HeartRate: 4, Systolic: 30, Diastolic: 18))
            with { InfusionUnit = DoseUnit.McgPerKgPerMinute, ReferenceInfusionRate = 0.1, CanBolus = false },
        D("adenosine", "Adenosine", "Antiarrhythmic", DoseUnit.Mg, 6, Mg(3), 10, 1.5,
            new VitalsEffect(HeartRate: -40, Systolic: -8, Diastolic: -6)),
        D("amiodarone", "Amiodarone", "Antiarrhythmic", DoseUnit.Mg, 150, Mg(50), 2400, 0.05,
            new VitalsEffect(HeartRate: -12, Systolic: -10, Diastolic: -6)),
        D("atropine", "Atropine", "Anticholinergic", DoseUnit.Mg, 1, Mg(0.1), 900, 0.3,
            new VitalsEffect(HeartRate: 30, Systolic: 6, Diastolic: 3)),
        D("naloxone", "Naloxone", "Reversal", DoseUnit.Mg, 0.4, Mg(0.4), 1800, 0.5, VitalsEffect.None) with { Reverses = "fentanyl" },
        D("succinylcholine", "Succinylcholine", "Paralytic", DoseUnit.MgPerKg, 1.5, Mg(20), 240, 0.4,
            new VitalsEffect(HeartRate: -4, RespiratoryRate: -30, SpO2: -6)),
        D("dantrolene", "Dantrolene", "Antidote", DoseUnit.MgPerKg, 2.5, Mg(0.33), 3600, 0.2, VitalsEffect.None),
        D("alteplase", "Alteplase", "Lytic", DoseUnit.MgPerKg, 0.9, Mg(1), 300, 0.3, VitalsEffect.None) with { IsLytic = true },
        D("tenecteplase", "Tenecteplase", "Lytic", DoseUnit.MgPerKg, 0.25, Mg(5), 1200, 0.3, VitalsEffect.None) with { IsLytic = true },
        D("txa", "Tranexamic acid", "Haemostatic", DoseUnit.Mg, 1000, Mg(100), 7200, 0.2, VitalsEffect.None) with { BleedingFactor = 0.7 },
        D("calcium", "Calcium gluconate", "Electrolyte", DoseUnit.Mg, 3000, Mg(100), 1200, 0.3, new VitalsEffect(Systolic: 4)),
        D("dextrose", "Dextrose 50%", "Electrolyte", DoseUnit.Ml, 50, DrugConcentration.Fluid, 900, 0.5, VitalsEffect.None),
        D("hydrocortisone", "Hydrocortisone", "Steroid", DoseUnit.Mg, 100, Mg(50), 5400, 0.05, new VitalsEffect(Systolic: 6, Diastolic: 3)),
        D("saline", "Saline 0.9%", "Fluid", DoseUnit.Ml, 500, DrugConcentration.Fluid, 1800, 0.2,
                new VitalsEffect(HeartRate: -4, Systolic: 8, Diastolic: 4))
            with { InfusionUnit = DoseUnit.MlPerHour, ReferenceInfusionRate = 500, VolumeFraction = 0.25 },
    ];

    /// <summary>Key prefix of a saved (custom) drug, so its key never collides with a built-in one.</summary>
    public const string CustomPrefix = "custom-";

    private static IReadOnlyList<SimDrug> _custom = [];

    /// <summary>The saved drugs (<c>SimMedDrugs</c>) the console offers beside the built-ins; set by <see cref="UseCustom"/>.</summary>
    public static IReadOnlyList<SimDrug> Custom => _custom;

    /// <summary>The built-in drugs, then the saved ones.</summary>
    public static IReadOnlyList<SimDrug> Everything => _custom.Count == 0 ? All : [.. All, .. _custom];

    /// <summary>Replaces the saved drugs the library offers (keys must start with <see cref="CustomPrefix"/>; others are skipped).</summary>
    public static void UseCustom(IEnumerable<SimDrug> drugs) =>
        _custom = drugs.Where(d => d.Key.StartsWith(CustomPrefix, StringComparison.Ordinal)).DistinctBy(d => d.Key).ToList();

    public static SimDrug? Find(string key) => Everything.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.Ordinal));
}

/// <summary>Dose and pump arithmetic for the Sim Med console (pure).</summary>
public static class DoseMath
{
    /// <summary>The dose a patient gets, in mg, mcg or mL (the unit without "/kg"): 3.5 mg/kg for 92 kg → 322 mg.</summary>
    public static double Total(double amount, DoseUnit unit, double weightKg) =>
        DoseUnits.IsPerKg(unit) ? amount * weightKg : amount;

    /// <summary>The volume of the prepared drug that holds the dose, in mL; null when the units don't match.</summary>
    public static double? Millilitres(SimDrug drug, double amount, DoseUnit unit, double weightKg)
    {
        var total = Total(amount, unit, weightKg);
        var c = drug.Concentration;
        return BaseOf(unit) == c.Unit && c.AmountPerMl > 0 ? total / c.AmountPerMl : null;
    }

    /// <summary>
    /// The pump rate in mL/h for an infusion of <paramref name="rate"/> in <paramref name="unit"/> (what a valve
    /// controller is told). Null when the drug's concentration doesn't match the unit.
    /// </summary>
    public static double? PumpMlPerHour(SimDrug drug, double rate, DoseUnit unit, double weightKg)
    {
        var perHour = unit switch
        {
            DoseUnit.MgPerKgPerHour => rate * weightKg,
            DoseUnit.McgPerKgPerMinute => rate * weightKg * 60,
            DoseUnit.MlPerHour => rate,
            _ => double.NaN,
        };
        if (double.IsNaN(perHour)) return null;
        var c = drug.Concentration;
        return BaseOf(unit) == c.Unit && c.AmountPerMl > 0 ? perHour / c.AmountPerMl : null;
    }

    /// <summary>The drug's dose as a multiple of its reference dose (1 = usual).</summary>
    public static double OfReference(SimDrug drug, double amount, DoseUnit unit, double weightKg)
    {
        if (drug.ReferenceBolus <= 0) return 0;
        if (unit == drug.BolusUnit) return amount / drug.ReferenceBolus;
        var given = Total(amount, unit, weightKg);
        var reference = Total(drug.ReferenceBolus, drug.BolusUnit, weightKg);
        return BaseOf(unit) == BaseOf(drug.BolusUnit) && reference > 0 ? given / reference : 0;
    }

    private static DoseUnit BaseOf(DoseUnit unit) => unit switch
    {
        DoseUnit.MgPerKg or DoseUnit.Mg or DoseUnit.MgPerKgPerHour => DoseUnit.Mg,
        DoseUnit.McgPerKg or DoseUnit.Mcg or DoseUnit.McgPerKgPerMinute => DoseUnit.Mcg,
        _ => DoseUnit.Ml,
    };
}
