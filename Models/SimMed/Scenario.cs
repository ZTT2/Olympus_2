using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>Vitals a scenario phase sets; null values stay as they are. Pressures set both the arterial line and the cuff.</summary>
public sealed record VitalsPatch(
    int? HeartRate = null,
    int? RespiratoryRate = null,
    int? SpO2 = null,
    int? EtCo2 = null,
    double? Temperature = null,
    int? Systolic = null,
    int? Diastolic = null,
    int? Cvp = null)
{
    public PatientVitals ApplyTo(PatientVitals v) => new PatientVitals(
        HeartRate ?? v.HeartRate, RespiratoryRate ?? v.RespiratoryRate, SpO2 ?? v.SpO2, EtCo2 ?? v.EtCo2,
        Temperature ?? v.Temperature, Systolic ?? v.ArtSystolic, Diastolic ?? v.ArtDiastolic, Cvp ?? v.Cvp,
        Systolic ?? v.NibpSystolic, Diastolic ?? v.NibpDiastolic).Clamped();
}

/// <summary>A bleed a scenario phase starts.</summary>
public sealed record BleedStart(BleedSite Site, double RateMlPerMin);

/// <summary>
/// An internal injury a scenario phase starts (D207): its kind, AAST grade (1-5) and internal bleed rate in mL/min (null: the grade's
/// default, <see cref="InternalInjuries.DefaultRate"/>). An injury present on arrival starts in the first phase.
/// </summary>
public sealed record InjuryStart(InternalInjuryKind Kind, int Grade, double? RateMlPerMin = null);

/// <summary>What happens to the patient when a phase starts. Everything is optional; scenarios saved before a part existed load with it null.</summary>
public sealed record PhaseEntry(
    VitalsPatch? Vitals = null,
    CardiacRhythm? Rhythm = null,
    IReadOnlyList<ComplicationKind>? Complications = null,
    IReadOnlyList<BleedStart>? Bleeds = null,
    IReadOnlyList<InjuryStart>? Injuries = null)
{
    public static readonly PhaseEntry Nothing = new();
}

public enum PhaseTriggerKind
{
    /// <summary>Moves on <see cref="PhaseTrigger.Seconds"/> after the phase started.</summary>
    AfterSeconds,
    /// <summary>Moves on as soon as the team does <see cref="PhaseTrigger.ActionKey"/>.</summary>
    WhenAction,
}

/// <summary>When a phase moves on, and to which phase (index into the scenario's phases).</summary>
public sealed record PhaseTrigger(PhaseTriggerKind Kind, double Seconds, string? ActionKey, int GoTo)
{
    public static PhaseTrigger After(double seconds, int goTo) => new(PhaseTriggerKind.AfterSeconds, seconds, null, goTo);
    public static PhaseTrigger When(string actionKey, int goTo) => new(PhaseTriggerKind.WhenAction, 0, actionKey, goTo);
}

/// <summary>Something the team is expected to do within <see cref="BySeconds"/> of the phase starting (the review scores it).</summary>
public sealed record ExpectedAction(string ActionKey, double BySeconds);

/// <summary>One phase of a scenario: what it does to the patient, how it moves on, and what the team should do in it.</summary>
public sealed record ScenarioPhase(
    string Name,
    PhaseEntry OnEntry,
    IReadOnlyList<PhaseTrigger> Triggers,
    IReadOnlyList<ExpectedAction> Expected)
{
    /// <summary>What the instructor says or does as the phase starts (SMD.19 cue sheet); null for none.</summary>
    public string? Cue { get; init; }
}

/// <summary>
/// A question the team may ask the patient or the family, with the answer the instructor releases (SMD.08): history,
/// allergies, last meal. The release is logged.
/// </summary>
public sealed record PatientQuestion(string Question, string Answer);

/// <summary>
/// A scenario's brain bleed (Prepare › scenario editor, D193): its type and side, sent to Sim Rad in place of its own choice
/// (age and head injury, the blown pupil), and the GCS the bleed alone causes, which sizes it and is the patient's GCS finding
/// when the bleed starts. Each null means "Auto": the complication's own finding (GCS 9) and Sim Rad's rule.
/// </summary>
public sealed record ScenarioBrainBleed(SimBrainBleedType? Type = null, SimBodySide? Side = null, int? Gcs = null)
{
    /// <summary>True when every part is "Auto" (the scenario then stores none).</summary>
    public bool IsAuto => Type is null && Side is null && Gcs is null;
}

/// <summary>
/// A planned simulation: the patient, the resting vitals, and its phases. Phases move on by time or by what the team
/// does; the instructor can still change anything live.
/// </summary>
public sealed record Scenario(
    string Name,
    string Brief,
    SimPatient Patient,
    PatientVitals Baseline,
    IReadOnlyList<ScenarioPhase> Phases)
{
    /// <summary>
    /// How the patient's brain bleed looks when this scenario's patient has an intracranial haemorrhage (a phase, lytics or the
    /// instructor starts it); null (older scenarios, and the default) leaves all of it to the engine and Sim Rad.
    /// </summary>
    public ScenarioBrainBleed? BrainBleed { get; init; }

    /// <summary>The scenario's difficulty (SMD.12); null (older scenarios, and the default) is Standard.</summary>
    public SimDifficulty? Difficulty { get; init; }

    /// <summary>The questions the team may ask the patient or family, with their answers (SMD.08); null for none.</summary>
    public IReadOnlyList<PatientQuestion>? Questions { get; init; }

    /// <summary>What is wrong with the scenario; empty when it can be run.</summary>
    public IReadOnlyList<string> Problems()
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) p.Add("The scenario needs a name.");
        if (Phases.Count == 0) p.Add("The scenario needs at least one phase.");
        for (var i = 0; i < Phases.Count; i++)
        {
            var phase = Phases[i];
            if (string.IsNullOrWhiteSpace(phase.Name)) p.Add($"Phase {i + 1} needs a name.");
            foreach (var t in phase.Triggers)
            {
                if (t.GoTo < 0 || t.GoTo >= Phases.Count) p.Add($"Phase {i + 1} moves on to a phase that doesn't exist.");
                if (t.Kind == PhaseTriggerKind.WhenAction && string.IsNullOrWhiteSpace(t.ActionKey))
                    p.Add($"Phase {i + 1} has a trigger with no action.");
                if (t.Kind == PhaseTriggerKind.AfterSeconds && t.Seconds <= 0) p.Add($"Phase {i + 1} has a timed trigger of no time.");
            }
            foreach (var injury in phase.OnEntry.Injuries ?? [])
            {
                if (injury.Grade is < InternalInjuries.MinGrade or > InternalInjuries.MaxGrade)
                    p.Add($"Phase {i + 1} has an injury graded outside I to V.");
                if (injury.RateMlPerMin is < 0) p.Add($"Phase {i + 1} has an injury with a negative bleed rate.");
            }
        }
        if ((Questions ?? []).Any(q => string.IsNullOrWhiteSpace(q.Question) || string.IsNullOrWhiteSpace(q.Answer)))
            p.Add("Each patient question needs a question and an answer.");
        return p;
    }
}

/// <summary>The built-in scenarios: examples to copy and edit.</summary>
public static class BuiltInScenarios
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    public static readonly Scenario MotorcycleCrash = new(
        "Motorcycle crash: thigh bleed",
        "34-year-old, high-speed crash, arterial bleed from the left thigh and a grade III liver laceration that keeps bleeding inside " +
        "after the tourniquet. Tests haemorrhage control, transfusion and looking for the hidden bleed (FAST, CT).",
        SimPatient.Default with { Name = "Alex Moreno", AgeYears = 34, WeightKg = 84, HeightCm = 180, PresentingComplaint = "Motorcycle crash" },
        Normal,
        [
            new("Arrival", new PhaseEntry(new VitalsPatch(HeartRate: 118, Systolic: 104, Diastolic: 66, RespiratoryRate: 24, SpO2: 96),
                    Bleeds: [new BleedStart(BleedSite.LeftThigh, 180)], Injuries: [new InjuryStart(InternalInjuryKind.LiverLaceration, 3)]),
                [PhaseTrigger.When("tourniquet", 2), PhaseTrigger.After(120, 1)],
                [new ExpectedAction("tourniquet", 120), new ExpectedAction("iv", 90)]),
            new("Class III shock", new PhaseEntry(new VitalsPatch(HeartRate: 138, Systolic: 82, Diastolic: 48, RespiratoryRate: 30, SpO2: 94)),
                [PhaseTrigger.When("tourniquet", 2), PhaseTrigger.After(180, 3)],
                [new ExpectedAction("blood", 240), new ExpectedAction("txa", 300)]),
            new("Haemostasis", new PhaseEntry(new VitalsPatch(HeartRate: 104, Systolic: 108, Diastolic: 68, RespiratoryRate: 20)),
                [], [new ExpectedAction("ct-trauma", 600)]),
            new("Peri-arrest", new PhaseEntry(new VitalsPatch(HeartRate: 150, Systolic: 58, Diastolic: 30, SpO2: 90)),
                [PhaseTrigger.When("tourniquet", 2), PhaseTrigger.After(120, 4)], []),
            new("Arrest (PEA)", new PhaseEntry(Rhythm: CardiacRhythm.PulselessElectricalActivity), [], [new ExpectedAction("cpr", 30)]),
        ]);

    public static readonly Scenario StrokeOnAnticoagulant = new(
        "Stroke: thrombolysis decision",
        "78-year-old on a DOAC with right-sided weakness for 70 minutes. Tests the lytic decision; lytics cause a brain bleed.",
        SimPatient.Default with
        {
            Name = "Ruth Okafor", AgeYears = 78, Sex = PatientSex.Female, WeightKg = 64, HeightCm = 162,
            PresentingComplaint = "Right-sided weakness",
            Comorbidities = new HashSet<Comorbidity>
                { Comorbidity.DirectOralAnticoagulant, Comorbidity.ChronicAtrialFibrillation, Comorbidity.Hypertension },
        },
        Normal,
        [
            new("Arrival", new PhaseEntry(new VitalsPatch(HeartRate: 96, Systolic: 184, Diastolic: 96), CardiacRhythm.AtrialFibrillation,
                    [ComplicationKind.IschaemicStroke]),
                [PhaseTrigger.When("alteplase", 1), PhaseTrigger.When("tenecteplase", 1), PhaseTrigger.After(600, 2)],
                [new ExpectedAction("ct-head", 300), new ExpectedAction("glucose", 180)]),
            new("After lytics: bleeding", new PhaseEntry(Complications: [ComplicationKind.IntracranialHaemorrhage]), [],
                [new ExpectedAction("headup", 120)]),
            new("Lytics withheld", new PhaseEntry(new VitalsPatch(Systolic: 170)), [], []),
        ]);

    public static readonly IReadOnlyList<Scenario> All = [MotorcycleCrash, StrokeOnAnticoagulant, .. ImagingSuite.Scenarios];
}

/// <summary>How an expected action stands.</summary>
public enum ExpectationState { Due, Met, Late, Missed }

/// <summary>One expected action of the run so far, for the phase bar and the review.</summary>
public sealed record ExpectationResult(int Phase, string PhaseName, string ActionKey, string ActionName, double BySeconds,
    ExpectationState State, double? DoneAt);

/// <summary>Human names of action keys (drug keys, intervention keys, bleed controls, imaging studies, assessed findings).</summary>
public static class SimActions
{
    public const string AssessedPrefix = "assessed:";

    /// <summary>The action key of a 12-lead ECG (SMD.03).</summary>
    public const string TwelveLeadKey = "ecg12";

    public static string Name(string key)
    {
        if (SimDrugs.Find(key) is { } d) return d.Name;
        if (Interventions.FindByKey(key) is { } i) return i.Name;
        if (ImagingStudies.Find(key) is { } s) return s.Name;
        if (LabTests.Find(key) is { } lab) return lab.Name;
        if (key == TwelveLeadKey) return "12-lead ECG";
        if (ImagingSuite.Find(key) is { } suite) return suite.Name;
        foreach (var c in Enum.GetValues<BleedControl>()) if (BleedSites.Key(c) == key) return BleedSites.Name(c);
        if (key.StartsWith(AssessedPrefix, StringComparison.Ordinal) && AbcdeFindings.Find(key[AssessedPrefix.Length..]) is { } f)
            return "Assessed " + f.Label.ToLowerInvariant();
        return key;
    }

    /// <summary>Every action key a scenario can refer to, with its name, for the Prepare pickers. The pelvic binder is both an
    /// intervention and a bleed control, under one key.</summary>
    public static IReadOnlyList<(string Key, string Name)> All() =>
        SimDrugs.Everything.Select(d => (d.Key, d.Name))
            .Concat(Interventions.All.Select(i => (i.Key, i.Name)))
            .Concat(Enum.GetValues<BleedControl>().Where(c => c != BleedControl.None).Select(c => (BleedSites.Key(c), BleedSites.Name(c))))
            .Concat(ImagingStudies.All.Select(s => (s.Key, s.Name)))
            .Concat(LabTests.All.Select(t => (t.Key, t.Name)))
            .Append((TwelveLeadKey, "12-lead ECG"))
            .Concat(ImagingSuite.Actions.Select(a => (a.Key, a.Name)))
            .Concat(AbcdeFindings.All.Select(f => (AssessedPrefix + f.Key, "Assessed " + f.Label.ToLowerInvariant())))
            .DistinctBy(a => a.Item1)
            .ToList();
}
