using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// A long-standing condition of a simulated patient that changes how the patient responds to drugs, bleeding and stress
/// (instructor console, "Comorbidities"). Teaching behaviour, not a clinical model.
/// </summary>
public enum Comorbidity
{
    // Cardiac
    CoronaryArteryDisease, PreviousMyocardialInfarction, HeartFailureReducedEf, HeartFailurePreservedEf,
    ChronicAtrialFibrillation, AorticStenosis, HypertrophicCardiomyopathy, LatentBrugada, LongQt, PreExcitation,
    Pacemaker, Hypertension,
    // Respiratory
    Copd, Asthma, ObstructiveSleepApnoea, PulmonaryHypertension, InterstitialLungDisease,
    // Endocrine
    Type1Diabetes, Type2Diabetes, AdrenalInsufficiency, Hypothyroidism, Hyperthyroidism, Obesity,
    // Renal and hepatic
    ChronicKidneyDisease, Dialysis, Cirrhosis, HepaticImpairment, RenalImpairment,
    // Haematology
    Warfarin, DirectOralAnticoagulant, Antiplatelet, Haemophilia, Thrombocytopenia, SickleCell, Anaemia,
    // Neuro
    PreviousStroke, Epilepsy, MyastheniaGravis, Dementia,
    // Medicines and other
    BetaBlocked, OpioidTolerant, AlcoholUseDisorder, PregnancyThirdTrimester, FrailElderly,
    MalignantHyperthermiaSusceptible, PseudocholinesteraseDeficiency, Hypovolaemia,
}

/// <summary>
/// Multipliers a comorbidity puts on the patient's responses; 1 = no change. Several comorbidities multiply together.
/// </summary>
public sealed record ResponseModifiers(
    double HeartRateRise = 1,
    double PressureFall = 1,
    double RespiratoryDepression = 1,
    double HalfLife = 1,
    double Bleeding = 1,
    double Shock = 1,
    double ApnoeaDesaturation = 1)
{
    public static readonly ResponseModifiers None = new();

    public ResponseModifiers Times(ResponseModifiers o) => new(
        HeartRateRise * o.HeartRateRise, PressureFall * o.PressureFall, RespiratoryDepression * o.RespiratoryDepression,
        HalfLife * o.HalfLife, Bleeding * o.Bleeding, Shock * o.Shock, ApnoeaDesaturation * o.ApnoeaDesaturation);

    /// <summary>The combined modifiers of a set of comorbidities.</summary>
    public static ResponseModifiers For(IEnumerable<Comorbidity> comorbidities) =>
        comorbidities.Aggregate(None, (m, c) => m.Times(Comorbidities.Info(c).Modifiers));
}

/// <summary>
/// A comorbidity someone saved (<c>SimMedComorbidities</c>): like a built-in one but with its own key (starting
/// <see cref="Comorbidities.CustomPrefix"/>) and only response modifiers, no special-case behaviour in the engine.
/// </summary>
public sealed record CustomComorbidity(string Key, string Group, string Name, string ShortName, string Effect, ResponseModifiers Modifiers)
{
    public override string ToString() => Name;
}

/// <summary>A comorbidity's label, short label, group (body system), what it does, and its response modifiers.</summary>
public sealed record ComorbidityInfo(
    Comorbidity Kind, string Group, string Name, string ShortName, string Effect, ResponseModifiers Modifiers);

/// <summary>The Sim Med comorbidity library, grouped by body system.</summary>
public static class Comorbidities
{
    private static ComorbidityInfo C(Comorbidity k, string g, string name, string shortName, string effect,
        ResponseModifiers? m = null) => new(k, g, name, shortName, effect, m ?? ResponseModifiers.None);

    /// <summary>Key prefix of a saved (custom) comorbidity.</summary>
    public const string CustomPrefix = "custom-";

    private static IReadOnlyList<CustomComorbidity> _custom = [];

    /// <summary>The saved comorbidities the console offers beside the built-ins; set by <see cref="UseCustom"/>.</summary>
    public static IReadOnlyList<CustomComorbidity> Custom => _custom;

    /// <summary>Replaces the saved comorbidities the library offers (keys must start with <see cref="CustomPrefix"/>).</summary>
    public static void UseCustom(IEnumerable<CustomComorbidity> items) =>
        _custom = items.Where(c => c.Key.StartsWith(CustomPrefix, StringComparison.Ordinal)).DistinctBy(c => c.Key).ToList();

    public static CustomComorbidity? FindCustom(string key) => _custom.FirstOrDefault(c => c.Key == key);

    private const string Cardiac = "Cardiac", Resp = "Respiratory", Endo = "Endocrine", RenHep = "Renal and hepatic",
        Haem = "Haematology", Neuro = "Neuro", Meds = "Medicines and other";

    public static readonly IReadOnlyList<ComorbidityInfo> All =
    [
        C(Comorbidity.CoronaryArteryDisease, Cardiac, "Coronary artery disease", "CAD",
            "Demand ischaemia when heart rate, pressure or hypoxia climb: ST depression, then T-wave inversion."),
        C(Comorbidity.PreviousMyocardialInfarction, Cardiac, "Previous MI", "Old MI",
            "Less reserve: pressure falls further under stress.", new(PressureFall: 1.2)),
        C(Comorbidity.HeartFailureReducedEf, Cardiac, "Heart failure, reduced EF", "HFrEF",
            "Larger drop in pressure with sedatives and induction; fluid raises CVP and lowers SpO2.", new(PressureFall: 1.6)),
        C(Comorbidity.HeartFailurePreservedEf, Cardiac, "Heart failure, preserved EF", "HFpEF",
            "Tachycardia poorly tolerated; sensitive to fluid.", new(PressureFall: 1.2)),
        C(Comorbidity.ChronicAtrialFibrillation, Cardiac, "Chronic atrial fibrillation", "AF",
            "Irregular baseline rhythm; usually anticoagulated."),
        C(Comorbidity.AorticStenosis, Cardiac, "Severe aortic stenosis", "AS",
            "Vasodilators and induction agents can crash the pressure.", new(PressureFall: 1.8)),
        C(Comorbidity.HypertrophicCardiomyopathy, Cardiac, "Hypertrophic cardiomyopathy", "HCM",
            "Tachycardia and low volume worsen outflow obstruction.", new(PressureFall: 1.4)),
        C(Comorbidity.LatentBrugada, Cardiac, "Latent Brugada", "Brugada",
            "High-dose ketamine or fever can unmask a type 1 (coved) pattern in V1."),
        C(Comorbidity.LongQt, Cardiac, "Long QT", "Long QT",
            "QT-prolonging drugs such as amiodarone can trigger torsades."),
        C(Comorbidity.PreExcitation, Cardiac, "Pre-excitation (WPW)", "WPW",
            "Adenosine in pre-excited AF can degrade to VF."),
        C(Comorbidity.Pacemaker, Cardiac, "Pacemaker", "Paced", "Heart rate does not fall below 60."),
        C(Comorbidity.Hypertension, Cardiac, "Hypertension", "HTN", "Higher resting pressure; bigger swings.",
            new(PressureFall: 1.1)),

        C(Comorbidity.Copd, Resp, "COPD", "COPD",
            "Lower resting SpO2 and higher EtCO2; respiratory depressants hit harder.", new(RespiratoryDepression: 1.5)),
        C(Comorbidity.Asthma, Resp, "Asthma", "Asthma", "Bronchospasm when the airway is irritated.",
            new(RespiratoryDepression: 1.2)),
        C(Comorbidity.ObstructiveSleepApnoea, Resp, "Obstructive sleep apnoea", "OSA",
            "Obstructs early with sedation.", new(RespiratoryDepression: 1.4)),
        C(Comorbidity.PulmonaryHypertension, Resp, "Pulmonary hypertension", "Pulm HTN",
            "Hypoxia can tip the right ventricle into failure.", new(PressureFall: 1.3)),
        C(Comorbidity.InterstitialLungDisease, Resp, "Interstitial lung disease", "ILD",
            "Desaturates fast with little reserve.", new(RespiratoryDepression: 1.3, ApnoeaDesaturation: 1.5)),

        C(Comorbidity.Type1Diabetes, Endo, "Type 1 diabetes", "T1DM", "Prone to DKA and hypoglycaemia."),
        C(Comorbidity.Type2Diabetes, Endo, "Type 2 diabetes", "T2DM", "Silent ischaemia; kidney involvement."),
        C(Comorbidity.AdrenalInsufficiency, Endo, "Adrenal insufficiency", "Adrenal",
            "Hypotension under stress that responds poorly until steroids.", new(PressureFall: 1.5, Shock: 1.3)),
        C(Comorbidity.Hypothyroidism, Endo, "Hypothyroidism", "Hypothyroid", "Slow heart rate; slow drug clearance.",
            new(HalfLife: 1.3)),
        C(Comorbidity.Hyperthyroidism, Endo, "Hyperthyroidism", "Thyrotoxic", "Exaggerated tachycardia under stress.",
            new(HeartRateRise: 1.3)),
        C(Comorbidity.Obesity, Endo, "Obesity (BMI over 40)", "Obese",
            "Desaturates fast after apnoea; difficult airway.", new(ApnoeaDesaturation: 1.8)),

        C(Comorbidity.ChronicKidneyDisease, RenHep, "Chronic kidney disease", "CKD",
            "Slower drug clearance; hyperkalaemia risk.", new(HalfLife: 1.3)),
        C(Comorbidity.Dialysis, RenHep, "On dialysis", "Dialysis", "Slow clearance; hyperkalaemia; succinylcholine risky.",
            new(HalfLife: 1.5)),
        C(Comorbidity.Cirrhosis, RenHep, "Cirrhosis", "Cirrhosis", "Slow clearance and a coagulopathy.",
            new(HalfLife: 1.8, Bleeding: 1.5)),
        C(Comorbidity.HepaticImpairment, RenHep, "Hepatic impairment", "Hepatic", "Slower drug clearance: effects last longer.",
            new(HalfLife: 1.8)),
        C(Comorbidity.RenalImpairment, RenHep, "Renal impairment", "Renal", "Slower clearance of renally cleared drugs.",
            new(HalfLife: 1.3)),

        C(Comorbidity.Warfarin, Haem, "On warfarin", "Warfarin", "Bleeds harder and longer; lytics dangerous.",
            new(Bleeding: 2)),
        C(Comorbidity.DirectOralAnticoagulant, Haem, "On a DOAC", "DOAC", "Bleeds harder; lytics contraindicated.",
            new(Bleeding: 1.8)),
        C(Comorbidity.Antiplatelet, Haem, "On antiplatelets", "Antiplatelet", "Mildly increased bleeding.", new(Bleeding: 1.3)),
        C(Comorbidity.Haemophilia, Haem, "Haemophilia", "Haemophilia", "Compression alone controls bleeding poorly.",
            new(Bleeding: 3)),
        C(Comorbidity.Thrombocytopenia, Haem, "Thrombocytopenia", "Low platelets", "Oozes from every site after lytics.",
            new(Bleeding: 2)),
        C(Comorbidity.SickleCell, Haem, "Sickle cell disease", "Sickle", "Hypoxia and cold trigger crises."),
        C(Comorbidity.Anaemia, Haem, "Anaemia", "Anaemia", "Less reserve: shock shows earlier.", new(Shock: 1.4)),

        C(Comorbidity.PreviousStroke, Neuro, "Previous stroke", "Old stroke", "Higher risk of bleeding in the brain with lytics."),
        C(Comorbidity.Epilepsy, Neuro, "Epilepsy", "Epilepsy", "Seizes with hypoglycaemia or withdrawal."),
        C(Comorbidity.MyastheniaGravis, Neuro, "Myasthenia gravis", "Myasthenia",
            "Very sensitive to rocuronium; resistant to succinylcholine.", new(RespiratoryDepression: 1.4)),
        C(Comorbidity.Dementia, Neuro, "Dementia", "Dementia", "Baseline GCS 14; delirium."),

        C(Comorbidity.BetaBlocked, Meds, "On a beta blocker", "Beta-blocked",
            "Heart-rate rise from sympathomimetic drugs is blunted.", new(HeartRateRise: 0.45)),
        C(Comorbidity.OpioidTolerant, Meds, "Chronic opioid use", "Opioid tolerant",
            "Needs more analgesia; less respiratory depression.", new(RespiratoryDepression: 0.6)),
        C(Comorbidity.AlcoholUseDisorder, Meds, "Alcohol use disorder", "Alcohol", "Withdrawal, coagulopathy, hypoglycaemia.",
            new(Bleeding: 1.2)),
        C(Comorbidity.PregnancyThirdTrimester, Meds, "Pregnancy, third trimester", "Pregnant",
            "Higher heart rate, faster desaturation, aortocaval compression.", new(ApnoeaDesaturation: 1.6)),
        C(Comorbidity.FrailElderly, Meds, "Frail elderly", "Frail", "Exaggerated response to every sedative.",
            new(PressureFall: 1.4, RespiratoryDepression: 1.3, HalfLife: 1.3)),
        C(Comorbidity.MalignantHyperthermiaSusceptible, Meds, "Malignant hyperthermia susceptible", "MH risk",
            "Succinylcholine triggers malignant hyperthermia: EtCO2, heart rate and temperature climb until dantrolene."),
        C(Comorbidity.PseudocholinesteraseDeficiency, Meds, "Pseudocholinesterase deficiency", "Pseudo-ChE",
            "Succinylcholine paralysis lasts far longer."),
        C(Comorbidity.Hypovolaemia, Meds, "Hypovolaemia", "Hypovolaemic", "Larger drop in pressure with induction.",
            new(PressureFall: 1.6, Shock: 1.2)),
    ];

    private static readonly Dictionary<Comorbidity, ComorbidityInfo> ByKind = All.ToDictionary(c => c.Kind);

    public static ComorbidityInfo Info(Comorbidity kind) => ByKind[kind];

    /// <summary>The body-system groups in library order.</summary>
    public static IReadOnlyList<string> Groups { get; } = All.Select(c => c.Group).Distinct().ToList();
}
