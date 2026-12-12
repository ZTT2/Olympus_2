using Olympus_2.Models.SimMed;
using Olympus_2.Services;

namespace Olympus_2.Tests.SimMed;

/// <summary>The SMD ideas' pure parts: alarms, difficulty, phase map, imaging safety, labs, 12-lead, handover, cue sheet, JSON.</summary>
public class SimMedTeachingToolsTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;
    private static readonly VitalsSnapshot Snap = VitalsSnapshot.Of(PatientPresets.NormalAdult.Vitals);
    private static readonly RhythmInfo Sinus = CardiacRhythms.Info(CardiacRhythm.Sinus);

    // ------------------------------------------------------------------ alarms (SMD.01)

    [Fact]
    public void Normal_vitals_raise_no_alarm()
    {
        Assert.Empty(MonitorAlarms.Check(Normal, Sinus, MonitorAlarms.Defaults));
    }

    [Fact]
    public void A_low_saturation_warns_and_a_far_lower_one_is_a_crisis()
    {
        var warn = MonitorAlarms.Check(Normal with { SpO2 = 88 }, Sinus, MonitorAlarms.Defaults);
        Assert.Equal(AlarmTier.Warning, Assert.Single(warn).Tier);
        var crisis = MonitorAlarms.Check(Normal with { SpO2 = 80 }, Sinus, MonitorAlarms.Defaults);
        Assert.Equal(AlarmTier.Crisis, Assert.Single(crisis).Tier);
        Assert.Contains("SpO2", crisis[0].Text);
    }

    [Fact]
    public void A_pulseless_rhythm_is_a_crisis_alarm_first()
    {
        var alarms = MonitorAlarms.Check(Normal, CardiacRhythms.Info(CardiacRhythm.VentricularFibrillation), MonitorAlarms.Defaults);
        Assert.Equal(AlarmTier.Crisis, alarms[0].Tier);
    }

    [Fact]
    public void Alarm_limits_with_low_above_high_are_a_problem()
    {
        Assert.NotEmpty(MonitorAlarms.Problems([new AlarmLimit(AlarmVital.HeartRate, 130, 120)]));
        Assert.Empty(MonitorAlarms.Problems(MonitorAlarms.Defaults));
    }

    [Fact]
    public void Each_alarm_tier_has_a_tone()
    {
        Assert.NotEmpty(SimMedAlarmSound.Samples(AlarmTier.Warning));
        Assert.True(SimMedAlarmSound.Samples(AlarmTier.Crisis).Length > SimMedAlarmSound.Samples(AlarmTier.Warning).Length);
    }

    // ------------------------------------------------------------------ difficulty (SMD.12)

    [Fact]
    public void Hard_makes_timed_triggers_come_sooner_and_gentle_later()
    {
        var scenario = BuiltInScenarios.MotorcycleCrash;
        var hard = new PatientPhysiology(scenario.Patient);
        hard.StartScenario(scenario, SimDifficulty.Hard);
        var gentle = new PatientPhysiology(scenario.Patient);
        gentle.StartScenario(scenario, SimDifficulty.Gentle);
        var trigger = PhaseTrigger.After(120, 1);
        Assert.True(hard.Scenario!.TriggerSeconds(trigger) < 120);
        Assert.True(gentle.Scenario!.TriggerSeconds(trigger) > 120);
        Assert.Equal(SimDifficulty.Hard, hard.Difficulty);
    }

    [Fact]
    public void Difficulty_scales_drug_strength_the_other_way()
    {
        Assert.True(SimDifficulties.DrugStrength(SimDifficulty.Gentle) > 1);
        Assert.True(SimDifficulties.DrugStrength(SimDifficulty.Hard) < 1);
        Assert.Equal(1, SimDifficulties.Deterioration(SimDifficulty.Standard));
    }

    // ------------------------------------------------------------------ phase map (SMD.09)

    [Fact]
    public void The_phase_map_has_a_node_per_phase_and_an_edge_per_trigger()
    {
        var scenario = BuiltInScenarios.MotorcycleCrash;
        var map = PhaseMap.Of(scenario);
        Assert.Equal(scenario.Phases.Count, map.Nodes.Count);
        Assert.Equal(scenario.Phases.Sum(p => p.Triggers.Count), map.Edges.Count);
        Assert.Equal(0, map.Nodes.Single(n => n.Phase == 0).Column);
    }

    [Fact]
    public void The_phase_map_warns_about_an_unreachable_phase()
    {
        var s = BuiltInScenarios.MotorcycleCrash;
        var phases = new List<ScenarioPhase>
        {
            new("One", new PhaseEntry(), [], []),
            new("Orphan", new PhaseEntry(), [], []),
        };
        var map = PhaseMap.Of(s with { Phases = phases });
        Assert.False(map.Nodes.Single(n => n.Phase == 1).IsReachable);
        Assert.Contains(map.Warnings(), w => w.Contains("Orphan"));
    }

    // ------------------------------------------------------------------ imaging safety (SMD.10, SMD.11)

    [Fact]
    public void A_ct_with_contrast_needs_allergy_and_kidney_checks_and_pregnancy_for_a_young_woman()
    {
        var ctpa = ImagingStudies.Find("ctpa")!;
        var man = SimPatient.Default with { Sex = PatientSex.Male, AgeYears = 40 };
        var woman = SimPatient.Default with { Sex = PatientSex.Female, AgeYears = 30 };
        Assert.Equal([ImagingSafety.ContrastAllergy, ImagingSafety.Kidneys], ImagingSafety.Required(ctpa, man));
        Assert.Contains(ImagingSafety.Pregnancy, ImagingSafety.Required(ctpa, woman));
        Assert.Contains(ImagingSafety.Metal, ImagingSafety.Required(ImagingStudies.Find("mri-stroke")!, man));
    }

    [Fact]
    public void A_skipped_screening_scores_missed_and_an_asked_one_met()
    {
        var man = SimPatient.Default with { Sex = PatientSex.Male, AgeYears = 40 };
        var events = new List<SimEvent>
        {
            new(10, "Screened before CT pulmonary angiogram: Contrast allergy", SimEventKind.Assessed, SimEventLane.E, Snap, "screen:allergy"),
            new(11, "Imaging ordered: CT pulmonary angiogram", SimEventKind.Note, SimEventLane.E, Snap, "ctpa"),
        };
        var results = ImagingSafety.Expectations(events, man);
        Assert.Equal(2, results.Count);
        Assert.Contains(results, r => r.ActionKey == "screen:allergy" && r.State == ExpectationState.Met);
        Assert.Contains(results, r => r.ActionKey == "screen:egfr" && r.State == ExpectationState.Missed);
    }

    [Fact]
    public void A_repeat_ct_brings_the_alara_prompt_and_the_tally_adds_up()
    {
        var head = ImagingStudies.Find("ct-head")!;
        Assert.Null(ImagingSafety.AlaraPrompt(head, []));
        Assert.NotNull(ImagingSafety.AlaraPrompt(head, [head]));
        var (lines, total) = ImagingSafety.Tally([head, head]);
        Assert.Equal(2, lines.Count);
        Assert.Equal(2 * ImagingSafety.EffectiveDoseMsv(head), total, 3);
    }

    // ------------------------------------------------------------------ labs (SMD.02)

    [Fact]
    public void Every_lab_gives_a_result_for_a_normal_patient()
    {
        var p = new PatientPhysiology();
        foreach (var lab in LabTests.All) Assert.False(string.IsNullOrWhiteSpace(LabTests.Result(lab, p)));
        Assert.Equal("Troponin", SimActions.Name("lab:troponin").Split(' ')[0]);
    }

    [Fact]
    public void A_scheduled_lab_result_arrives_after_its_turnaround()
    {
        var p = new PatientPhysiology();
        var abg = LabTests.Find("lab:abg")!;
        string? result = null;
        p.Schedule(abg.TurnaroundSeconds, "Result", q => result = LabTests.Result(abg, q), log: false);
        for (var t = 0.0; t < abg.TurnaroundSeconds - 1; t += 0.5) p.Step(Normal, 0.5);
        Assert.Null(result);
        for (var t = 0.0; t < 2; t += 0.5) p.Step(Normal, 0.5);
        Assert.NotNull(result);
    }

    // ------------------------------------------------------------------ 12-lead (SMD.03)

    [Fact]
    public void The_twelve_lead_has_twelve_leads_and_reads_an_inferior_stemi()
    {
        var m = EcgMorphology.Normal with { StShiftMv = 0.25 };
        var ecg = TwelveLeadEcg.Record(CardiacRhythm.Sinus, 110, m, inferiorInfarct: true);
        Assert.Equal(12, ecg.Leads.Count);
        Assert.All(ecg.Leads, l => Assert.Equal((int)(TwelveLeadEcg.Seconds * TwelveLeadEcg.SampleRate), l.Samples.Count));
        Assert.Contains("inferior STEMI", ecg.Interpretation);
        Assert.StartsWith("Sinus tachycardia", ecg.Interpretation);
        // Inferior leads go up where aVL goes down.
        Assert.True(ecg.Leads.Single(l => l.Name == "III").Samples.Max() > ecg.Leads.Single(l => l.Name == "aVL").Samples.Max());
    }

    [Fact]
    public void A_normal_twelve_lead_reads_no_acute_change()
    {
        var ecg = TwelveLeadEcg.Record(CardiacRhythm.Sinus, 75, EcgMorphology.Normal, false);
        Assert.Equal("Sinus rhythm, 75/min. No acute ST changes.", ecg.Interpretation);
    }

    // ------------------------------------------------------------------ handover (SMD.07)

    [Fact]
    public void The_handover_check_finds_what_is_missing()
    {
        var events = new List<SimEvent> { new(5, "Tourniquet", SimEventKind.Note, SimEventLane.C, Snap, "tourniquet") };
        var sbar = new SbarHandover("Crash, heart rate 130, BP 80/50", "Thigh bleed", "Shock", "Theatre");
        var items = HandoverCheck.Check(sbar, events, ["Arterial blood gas"]);
        Assert.True(items.Single(i => i.Name == "Heart rate").Mentioned);
        Assert.True(items.Single(i => i.Name == "Blood pressure").Mentioned);
        Assert.False(items.Single(i => i.Name == "Oxygen saturation").Mentioned);
        Assert.False(items.Single(i => i.Group == "Treatment").Mentioned);
        Assert.False(items.Single(i => i.Group == "Pending").Mentioned);
        Assert.Contains("not mentioned", HandoverCheck.Summary(items));
    }

    // ------------------------------------------------------------------ cue sheet and scenario JSON (SMD.08, SMD.19)

    [Fact]
    public void The_cue_sheet_lists_each_phase_with_its_cue_and_usual_doses()
    {
        var s = BuiltInScenarios.MotorcycleCrash;
        var phases = s.Phases.Select((p, i) => i == 0 ? p with { Cue = "Patient screams about the leg" } : p).ToList();
        var lines = SimMedCueSheetService.PhaseLines(s with { Phases = phases }, 0);
        Assert.Contains(lines, l => l.Text == "Patient screams about the leg");
        Assert.Contains(lines, l => l.Label == "Expected");
    }

    [Fact]
    public void A_bolus_drug_shows_its_usual_dose_on_the_cue_sheet()
    {
        var bolus = SimDrugs.All.First(d => d.ReferenceBolus > 0);
        Assert.Contains("usual dose", SimMedCueSheetService.Dose(bolus.Key, SimPatient.Default));
        Assert.Equal(string.Empty, SimMedCueSheetService.Dose("tourniquet", SimPatient.Default));
    }

    [Fact]
    public void Questions_cues_and_difficulty_survive_the_json_and_old_json_still_loads()
    {
        var s = BuiltInScenarios.MotorcycleCrash with
        {
            Difficulty = SimDifficulty.Hard,
            Questions = [new PatientQuestion("Allergies?", "Penicillin")],
            Phases = BuiltInScenarios.MotorcycleCrash.Phases.Select(p => p with { Cue = "Say ouch" }).ToList(),
        };
        var back = SimMedJson.Read<Scenario>(SimMedJson.Write(s));
        Assert.Equal(SimDifficulty.Hard, back.Difficulty);
        Assert.Equal("Penicillin", Assert.Single(back.Questions!).Answer);
        Assert.All(back.Phases, p => Assert.Equal("Say ouch", p.Cue));
        var plain = SimMedJson.Write(BuiltInScenarios.MotorcycleCrash);
        Assert.DoesNotContain("difficulty", plain);
        Assert.DoesNotContain("questions", plain);
        Assert.DoesNotContain("cue", plain);
        var bad = BuiltInScenarios.MotorcycleCrash with { Questions = [new PatientQuestion(" ", "x")] };
        Assert.Contains(bad.Problems(), p => p.Contains("question", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ imaging suite scenarios (SMD.18)

    [Fact]
    public void The_imaging_suite_scenarios_are_built_in_valid_and_their_actions_named()
    {
        foreach (var s in ImagingSuite.Scenarios)
        {
            Assert.Contains(s, BuiltInScenarios.All);
            Assert.Empty(s.Problems());
        }
        Assert.Equal("Quench the magnet", SimActions.Name(ImagingSuite.Quench.Key));
        Assert.Contains(SimActions.All(), a => a.Key == ImagingSuite.ClearZone4.Key);
    }

    [Fact]
    public void Clearing_zone_four_in_time_averts_the_projectile()
    {
        var s = ImagingSuite.Projectile;
        var p = new PatientPhysiology(s.Patient);
        p.StartScenario(s);
        p.Record(ImagingSuite.ClearZone4.Name, actionKey: ImagingSuite.ClearZone4.Key);
        for (var t = 0.0; t < 2; t += 0.5) p.Step(Normal, 0.5);
        Assert.Equal("Averted", s.Phases[p.Scenario!.PhaseIndex].Name);
    }

    // ------------------------------------------------------------------ compare and profile (SMD.05, SMD.06)

    private static SimRunRecord RunOf(string trainee, string role, params (double At, string Key)[] actions)
    {
        var s = BuiltInScenarios.MotorcycleCrash;
        return new SimRunRecord
        {
            Scenario = s, ScenarioName = s.Name, Patient = s.Patient, DurationSeconds = 600,
            Trainees = [new SimRunTrainee(null, trainee, role)],
            Events = [new SimEvent(0, "Phase 1: " + s.Phases[0].Name, SimEventKind.Note, SimEventLane.Phase, Snap),
                      .. actions.Select(a => new SimEvent(a.At, a.Key, SimEventKind.Note, SimEventLane.C, Snap, a.Key))],
        };
    }

    [Fact]
    public void Comparing_two_runs_puts_each_expectation_side_by_side()
    {
        var a = RunOf("Sam", "Leader", (60, "tourniquet"), (80, "iv"));
        var b = RunOf("Kim", "Airway");
        var (items, fields) = SimRunAnalysis.Compare([a, b]);
        Assert.Equal(2, items.Count);
        var tourniquet = fields.First(f => f.Key.EndsWith(":tourniquet", StringComparison.Ordinal));
        Assert.StartsWith("Met", items[0].Values[tourniquet.Key]);
        Assert.NotEqual(items[0].Values[tourniquet.Key], items[1].Values.GetValueOrDefault(tourniquet.Key));
    }

    [Fact]
    public void The_replay_shows_the_trend_sample_and_events_up_to_the_moment()
    {
        var run = RunOf("Sam", "Leader", (60, "tourniquet"), (120, "iv"));
        run.Trend.Add(0, Normal, CardiacRhythm.Sinus);
        run.Trend.Add(90, Normal with { HeartRate = 130 }, CardiacRhythm.SupraventricularTachycardia);
        var frame = SimRunReplay.At(run, 100)!;
        Assert.Equal(130, frame.HeartRate);
        Assert.Equal(2, frame.RecentEvents.Count);
        Assert.Equal(80, SimRunReplay.At(run, 30)!.HeartRate);
        Assert.Equal(600, SimRunReplay.Length(run));
        Assert.Null(SimRunReplay.At(RunOf("x", "y"), 10));
    }

    [Fact]
    public void A_trainee_profile_counts_runs_roles_and_repeated_misses()
    {
        var runs = new[] { RunOf("Sam", "Leader"), RunOf("sam ", "Airway"), RunOf("Kim", "Leader") };
        var sam = SimRunAnalysis.Trainees(runs).Single(t => t.Name.Trim().Equals("sam", StringComparison.OrdinalIgnoreCase));
        var profile = SimRunAnalysis.Profile(sam.Key, runs);
        Assert.Equal(2, profile.RunCount);
        Assert.Equal(2, profile.Roles.Count);
        Assert.NotEmpty(profile.RecurringMissed);
    }
}
