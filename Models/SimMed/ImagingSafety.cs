using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>A safety question the team must answer before a study (SMD.11): its key and what it asks.</summary>
public sealed record ScreeningCheck(string Key, string Name);

/// <summary>
/// Imaging safety for the sim patient (pure): the effective dose each study gives and the running tally with its ALARA prompt
/// (SMD.10), and the screening the team must do before CT with contrast or MR (SMD.11). Doses are typical adult teaching
/// values (published typical effective doses, rounded), not this patient's dose.
/// </summary>
public static class ImagingSafety
{
    public const string ScreenPrefix = "screen:";

    /// <summary>The total effective dose of a run above which the tally warns (mSv).</summary>
    public const double HighTotalMsv = 20;

    public static readonly ScreeningCheck ContrastAllergy = new("allergy", "Contrast allergy");
    public static readonly ScreeningCheck Kidneys = new("egfr", "Kidney function (eGFR)");
    public static readonly ScreeningCheck Pregnancy = new("pregnancy", "Pregnancy");
    public static readonly ScreeningCheck Metal = new("metal", "Metal, implants and devices (MR safety)");

    private static readonly Dictionary<string, double> Doses = new()
    {
        ["ct-head"] = 2.0,
        ["cta-head-neck"] = 5.0,
        ["ct-trauma"] = 20.0,
        ["ctpa"] = 7.0,
        ["ct-abdomen"] = 10.0,
        ["ct-abdomen-nc"] = 8.0,
        ["cxr"] = 0.02,
        ["cxr-pa-lat"] = 0.1,
        ["pelvis-xr"] = 0.6,
    };

    /// <summary>The typical effective dose of a study in mSv; 0 for MR and ultrasound (and studies not in the table).</summary>
    public static double EffectiveDoseMsv(ImagingStudy study) => Doses.GetValueOrDefault(study.Key);

    /// <summary>"2.0 mSv", "0.02 mSv" or "no ionising radiation".</summary>
    public static string DoseText(double msv) => msv <= 0 ? "no ionising radiation"
        : msv < 0.1 ? msv.ToString("0.00", CultureInfo.CurrentCulture) + " mSv" : msv.ToString("0.0", CultureInfo.CurrentCulture) + " mSv";

    /// <summary>The patient's imaging dose so far: each ordered study with its dose, and the total.</summary>
    public static (IReadOnlyList<(string Study, double Msv)> Lines, double TotalMsv) Tally(IEnumerable<ImagingStudy> ordered)
    {
        var lines = ordered.Select(s => (s.Name, EffectiveDoseMsv(s))).ToList();
        return (lines, lines.Sum(l => l.Item2));
    }

    /// <summary>
    /// The gentle ALARA prompt for a new order given what was ordered before it: a repeat CT, or a total past
    /// <see cref="HighTotalMsv"/>; null when there is nothing to say.
    /// </summary>
    public static string? AlaraPrompt(ImagingStudy study, IReadOnlyCollection<ImagingStudy> before)
    {
        var dose = EffectiveDoseMsv(study);
        if (dose <= 0) return null;
        var total = before.Sum(EffectiveDoseMsv) + dose;
        var cts = before.Count(s => s.Modality == "CT") + (study.Modality == "CT" ? 1 : 0);
        var totalText = DoseText(total);
        if (study.Modality == "CT" && cts >= 2)
            return $"ALARA: CT number {cts} for this patient, total {totalText}. Would the answer change what the team does?";
        if (total >= HighTotalMsv) return $"ALARA: the patient's imaging dose is {totalText}. Is every study needed?";
        return null;
    }

    /// <summary>
    /// What the team must ask before a study: contrast allergy and kidney function before contrast, pregnancy for a female
    /// patient 12 to 55 before contrast, CT or MR, and metal before MR. Empty for the other studies.
    /// </summary>
    public static IReadOnlyList<ScreeningCheck> Required(ImagingStudy study, SimPatient patient)
    {
        var checks = new List<ScreeningCheck>();
        var mr = study.Modality == "MR";
        if (!study.WithContrast && !mr) return checks;
        if (study.WithContrast) checks.AddRange([ContrastAllergy, Kidneys]);
        if (patient.Sex != PatientSex.Male && patient.AgeYears is >= 12 and <= 55) checks.Add(Pregnancy);
        if (mr) checks.Add(Metal);
        return checks;
    }

    /// <summary>The action key of a screening answer.</summary>
    public static string Key(ScreeningCheck check) => ScreenPrefix + check.Key;

    /// <summary>
    /// The screening expectations of a run's events: for every order of a study that needs screening, each check is Met when the
    /// team answered it before the order (logged with its key at or before the order), else Missed. Phase −1, "Imaging safety".
    /// </summary>
    public static IReadOnlyList<ExpectationResult> Expectations(IReadOnlyList<SimEvent> events, SimPatient patient)
    {
        var results = new List<ExpectationResult>();
        foreach (var order in events.Where(e => e.ActionKey is { } k && ImagingStudies.Find(k) is not null && e.Text.StartsWith("Imaging ordered", System.StringComparison.Ordinal)))
        {
            var study = ImagingStudies.Find(order.ActionKey!)!;
            foreach (var check in Required(study, patient))
            {
                var done = events.Where(e => e.ActionKey == Key(check) && e.Seconds <= order.Seconds).Select(e => (double?)e.Seconds).LastOrDefault();
                results.Add(new ExpectationResult(-1, "Imaging safety", Key(check), $"{check.Name} asked before {study.Name}", order.Seconds,
                    done is null ? ExpectationState.Missed : ExpectationState.Met, done));
            }
        }
        return results;
    }
}
