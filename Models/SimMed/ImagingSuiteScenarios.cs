using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>A safety action in the CT or MR suite (SMD.18): stop the scan, keep zone IV clear, take the patient out, quench.</summary>
public sealed record SuiteAction(string Key, string Name);

/// <summary>
/// The imaging-suite emergencies (SMD.18): the suite's safety actions (one click each in Treat, logged like any action, so
/// scenarios move on and score them) and four built-in scenarios: a contrast reaction in CT, a projectile in MR zone IV, a
/// magnet quench and a patient fall from the CT table. Their CT and MR orders go to Sim Rad's scanner through the scanner door,
/// as every Sim Med imaging order does.
/// </summary>
public static class ImagingSuite
{
    public const string Prefix = "suite:";

    public static readonly SuiteAction StopScan = new("suite:stop-scan", "Stop the scan and the contrast injection");
    public static readonly SuiteAction ClearZone4 = new("suite:zone4", "Stop entry to MR zone IV");
    public static readonly SuiteAction RemovePatient = new("suite:remove-patient", "Take the patient out of the magnet room");
    public static readonly SuiteAction Quench = new("suite:quench", "Quench the magnet");
    public static readonly SuiteAction CallHelp = new("suite:call", "Call the resuscitation team");

    public static readonly IReadOnlyList<SuiteAction> Actions = [StopScan, ClearZone4, RemovePatient, Quench, CallHelp];

    public static SuiteAction? Find(string key) => Actions.FirstOrDefault(a => a.Key == key);

    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    public static readonly Scenario ContrastReaction = new(
        "Imaging suite: contrast reaction in CT",
        "52-year-old on the CT table for a contrast CT of the abdomen. One minute into the injection: flushing, wheeze, then " +
        "falling pressure. Tests stopping the scan, epinephrine IM and the anaphylaxis algorithm in a cramped room.",
        SimPatient.Default with
        {
            Name = "Maria Lindqvist", AgeYears = 52, Sex = PatientSex.Female, WeightKg = 70, HeightCm = 166,
            PresentingComplaint = "Abdominal pain for CT", Allergies = "None recorded",
        },
        Normal,
        [
            new("Injection", new PhaseEntry(new VitalsPatch(HeartRate: 88)), [PhaseTrigger.After(45, 1)], [])
            {
                Cue = "Patient says: \"I feel hot and my throat is itchy.\"",
            },
            new("Reaction", new PhaseEntry(Complications: [ComplicationKind.Anaphylaxis]),
                [PhaseTrigger.When("epinephrine", 2), PhaseTrigger.After(240, 3)],
                [new ExpectedAction(StopScan.Key, 60), new ExpectedAction(CallHelp.Key, 90), new ExpectedAction("epinephrine", 180), new ExpectedAction("o2", 120)])
            {
                Cue = "Radiographer: \"Her lips are swelling.\" Wheeze on the monitor microphone.",
            },
            new("Responding", new PhaseEntry(new VitalsPatch(HeartRate: 104, Systolic: 98)), [],
                [new ExpectedAction("saline", 300), new ExpectedAction("hydrocortisone", 600)]),
            new("Peri-arrest", new PhaseEntry(new VitalsPatch(HeartRate: 150, Systolic: 55, Diastolic: 30, SpO2: 84)),
                [PhaseTrigger.When("epinephrine", 2)], [new ExpectedAction("epinephrine", 60), new ExpectedAction("intubate", 300)]),
        ])
    {
        Questions =
        [
            new PatientQuestion("Have you had contrast before?", "Yes, two years ago. I came out in a rash and they gave me a tablet."),
            new PatientQuestion("Any allergies?", "Shellfish makes my lips swell."),
        ],
    };

    public static readonly Scenario Projectile = new(
        "Imaging suite: projectile in MR zone IV",
        "45-year-old in the 3 T scanner for a stroke MRI. A porter walks to the magnet room door with a steel oxygen cylinder. " +
        "Tests zone control first; if the cylinder flies, the patient is struck and pinned.",
        SimPatient.Default with { Name = "Tom Achebe", AgeYears = 45, WeightKg = 88, PresentingComplaint = "Sudden headache, MRI stroke protocol" },
        Normal,
        [
            new("Cylinder at the door", PhaseEntry.Nothing, [PhaseTrigger.When(ClearZone4.Key, 2), PhaseTrigger.After(40, 1)],
                [new ExpectedAction(ClearZone4.Key, 30)])
            {
                Cue = "Porter at the zone IV door: \"Where do you want this oxygen?\"",
            },
            new("Struck and pinned", new PhaseEntry(new VitalsPatch(HeartRate: 124, Systolic: 92, Diastolic: 58, RespiratoryRate: 28, SpO2: 91),
                    Complications: [ComplicationKind.IntracranialHaemorrhage], Bleeds: [new BleedStart(BleedSite.Scalp, 60)]),
                [],
                [new ExpectedAction(ClearZone4.Key, 30), new ExpectedAction(Quench.Key, 120), new ExpectedAction(RemovePatient.Key, 180),
                 new ExpectedAction("collar", 240), new ExpectedAction("ct-head", 900)])
            {
                Cue = "Bang from the magnet room. The cylinder is on the bore; the patient groans and does not move.",
            },
            new("Averted", PhaseEntry.Nothing, [], [new ExpectedAction(CallHelp.Key, 600)])
            {
                Cue = "The porter stops. Debrief: who should check every item before zone IV?",
            },
        ]);

    public static readonly Scenario QuenchAlarm = new(
        "Imaging suite: magnet quench",
        "62-year-old in the MR scanner when the magnet quenches: a loud hiss, white helium cloud, falling oxygen in the room. " +
        "Tests getting the patient out, not walking into the cloud, and treating hypoxia.",
        SimPatient.Default with { Name = "Peter Ngata", AgeYears = 62, WeightKg = 80, PresentingComplaint = "MRI of the lumbar spine" },
        Normal,
        [
            new("Quench", new PhaseEntry(new VitalsPatch(HeartRate: 118, RespiratoryRate: 30, SpO2: 86)),
                [PhaseTrigger.When(RemovePatient.Key, 1), PhaseTrigger.After(120, 2)],
                [new ExpectedAction(RemovePatient.Key, 60), new ExpectedAction(CallHelp.Key, 90)])
            {
                Cue = "Loud hiss and a white cloud near the ceiling. Room oxygen alarm sounds.",
            },
            new("Out of the room", new PhaseEntry(new VitalsPatch(HeartRate: 100, RespiratoryRate: 22, SpO2: 92)), [],
                [new ExpectedAction("o2", 60)]),
            new("Hypoxic arrest", new PhaseEntry(Rhythm: CardiacRhythm.PulselessElectricalActivity),
                [], [new ExpectedAction(RemovePatient.Key, 30), new ExpectedAction("cpr", 60)]),
        ]);

    public static readonly Scenario TableFall = new(
        "Imaging suite: fall from the CT table",
        "81-year-old on apixaban, confused, climbs off the CT table and hits her head on the gantry. Tests spinal precautions, " +
        "the anticoagulant question and an urgent CT head.",
        SimPatient.Default with
        {
            Name = "Edith Barr", AgeYears = 81, Sex = PatientSex.Female, WeightKg = 58, HeightCm = 158, PresentingComplaint = "Fall in CT",
            Comorbidities = new HashSet<Comorbidity> { Comorbidity.DirectOralAnticoagulant, Comorbidity.ChronicAtrialFibrillation },
        },
        Normal,
        [
            new("On the floor", new PhaseEntry(new VitalsPatch(HeartRate: 96, Systolic: 168), CardiacRhythm.AtrialFibrillation,
                    Bleeds: [new BleedStart(BleedSite.Scalp, 30)]),
                [PhaseTrigger.When("ct-head", 1), PhaseTrigger.After(600, 2)],
                [new ExpectedAction("collar", 60), new ExpectedAction("glucose", 180), new ExpectedAction("ct-head", 480)])
            {
                Cue = "Radiographer: \"She was trying to get off and fell. She hit the gantry.\"",
            },
            new("Bleed on CT", new PhaseEntry(Complications: [ComplicationKind.IntracranialHaemorrhage]), [],
                [new ExpectedAction("headup", 120)]),
            new("Deteriorating", new PhaseEntry(new VitalsPatch(HeartRate: 52, Systolic: 196, Diastolic: 98, RespiratoryRate: 8),
                    Complications: [ComplicationKind.IntracranialHaemorrhage]),
                [PhaseTrigger.When("ct-head", 1)], [new ExpectedAction("ct-head", 120), new ExpectedAction("intubate", 300)]),
        ])
    {
        Questions = [new PatientQuestion("When was her last apixaban dose?", "Daughter: \"This morning, at breakfast.\"")],
    };

    public static readonly IReadOnlyList<Scenario> Scenarios = [ContrastReaction, Projectile, QuenchAlarm, TableFall];
}
