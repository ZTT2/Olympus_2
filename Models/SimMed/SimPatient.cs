using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>Sex of a simulated patient (as recorded on the simulated chart).</summary>
public enum PatientSex { Male, Female, Intersex }

/// <summary>
/// The simulated patient of a Sim Med session: demographics, presenting complaint, allergies and comorbidities. Weight
/// drives every weight-based dose; comorbidities change how the patient responds (<see cref="ResponseModifiers"/>).
/// Invented people only: never enter a real patient. Immutable; edit with <c>with</c>.
/// </summary>
public sealed record SimPatient(
    string Name,
    int AgeYears,
    PatientSex Sex,
    double WeightKg,
    double HeightCm,
    string Allergies,
    string PresentingComplaint,
    IReadOnlySet<Comorbidity> Comorbidities)
{
    public const double MinWeightKg = 0.5;
    public const double MaxWeightKg = 400;
    public const double MinHeightCm = 30;
    public const double MaxHeightCm = 250;
    public const int MaxAgeYears = 120;

    /// <summary>A healthy adult with no comorbidities.</summary>
    public static readonly SimPatient Default = new(
        "Sim Patient", 45, PatientSex.Male, 80, 175, "None known", "", new HashSet<Comorbidity>());

    /// <summary>Body mass index, kg/m².</summary>
    public double BodyMassIndex => WeightKg / Math.Pow(HeightCm / 100, 2);

    /// <summary>Saved (custom) comorbidities the patient has, carried whole so a scenario or run keeps them.</summary>
    public IReadOnlyList<CustomComorbidity> CustomComorbidities { get; init; } = [];

    /// <summary>How this patient's comorbidities, built-in and saved, scale drug effects.</summary>
    public ResponseModifiers Modifiers =>
        CustomComorbidities.Aggregate(ResponseModifiers.For(Comorbidities), (m, c) => m.Times(c.Modifiers));

    public bool Has(CustomComorbidity comorbidity) => CustomComorbidities.Any(c => c.Key == comorbidity.Key);

    /// <summary>The same patient with a saved comorbidity added or removed.</summary>
    public SimPatient With(CustomComorbidity comorbidity, bool present) => this with
    {
        CustomComorbidities = present
            ? [.. CustomComorbidities.Where(c => c.Key != comorbidity.Key), comorbidity]
            : CustomComorbidities.Where(c => c.Key != comorbidity.Key).ToList()
    };

    public bool Has(Comorbidity comorbidity) => Comorbidities.Contains(comorbidity);

    /// <summary>The same patient with <paramref name="comorbidity"/> added or removed.</summary>
    public SimPatient With(Comorbidity comorbidity, bool present)
    {
        var set = new HashSet<Comorbidity>(Comorbidities);
        if (present) set.Add(comorbidity);
        else set.Remove(comorbidity);
        return this with { Comorbidities = set };
    }

    /// <summary>The same patient with age, weight and height inside their ranges.</summary>
    public SimPatient Clamped() => this with
    {
        AgeYears = Math.Clamp(AgeYears, 0, MaxAgeYears),
        WeightKg = Math.Clamp(WeightKg, MinWeightKg, MaxWeightKg),
        HeightCm = Math.Clamp(HeightCm, MinHeightCm, MaxHeightCm),
    };

    /// <summary>
    /// Resting vitals that suit this patient: <paramref name="vitals"/> moved by the comorbidities (COPD: lower SpO2 and
    /// higher EtCO2; heart failure: higher CVP; hypovolaemia: faster, softer and a low CVP; beta-blocked: slower; and so on).
    /// </summary>
    public PatientVitals SuggestedBaseline(PatientVitals vitals)
    {
        var v = vitals;
        if (Has(Comorbidity.Copd)) v = v with { SpO2 = v.SpO2 - 5, EtCo2 = v.EtCo2 + 6, RespiratoryRate = v.RespiratoryRate + 4 };
        if (Has(Comorbidity.HeartFailureReducedEf)) v = v with { Cvp = v.Cvp + 6 };
        if (Has(Comorbidity.Hypovolaemia))
            v = v with
            {
                HeartRate = v.HeartRate + 25, ArtSystolic = v.ArtSystolic - 20, ArtDiastolic = v.ArtDiastolic - 10,
                NibpSystolic = v.NibpSystolic - 20, NibpDiastolic = v.NibpDiastolic - 10, Cvp = Math.Max(1, v.Cvp - 4),
            };
        if (Has(Comorbidity.BetaBlocked)) v = v with { HeartRate = v.HeartRate - 15 };
        if (Has(Comorbidity.Hypertension))
            v = v with { ArtSystolic = v.ArtSystolic + 25, ArtDiastolic = v.ArtDiastolic + 10, NibpSystolic = v.NibpSystolic + 25, NibpDiastolic = v.NibpDiastolic + 10 };
        if (Has(Comorbidity.PregnancyThirdTrimester)) v = v with { HeartRate = v.HeartRate + 15, RespiratoryRate = v.RespiratoryRate + 2 };
        if (Has(Comorbidity.InterstitialLungDisease)) v = v with { SpO2 = v.SpO2 - 4, RespiratoryRate = v.RespiratoryRate + 4 };
        if (Has(Comorbidity.Pacemaker)) v = v with { HeartRate = Math.Max(60, v.HeartRate) };
        return v.Clamped();
    }
}
