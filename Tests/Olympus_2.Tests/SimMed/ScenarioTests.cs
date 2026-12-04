using Olympus_2.Models.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>Sim Med scenarios: phases, triggers, expected actions and the requests to the patient monitor.</summary>
public class ScenarioTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    private static void Run(PatientPhysiology p, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += 0.5) p.Step(Normal, 0.5);
    }

    [Fact]
    public void The_built_in_scenarios_have_no_problems()
    {
        foreach (var s in BuiltInScenarios.All) Assert.Empty(s.Problems());
    }

    [Fact]
    public void Problems_name_what_is_wrong()
    {
        var bad = BuiltInScenarios.MotorcycleCrash with
        {
            Name = " ",
            Phases = [new ScenarioPhase("", PhaseEntry.Nothing, [PhaseTrigger.After(0, 5), PhaseTrigger.When("", 0)], [])],
        };
        Assert.Equal(
        [
            "The scenario needs a name.", "Phase 1 needs a name.", "Phase 1 moves on to a phase that doesn't exist.",
            "Phase 1 has a timed trigger of no time.", "Phase 1 has a trigger with no action.",
        ], bad.Problems());
        Assert.Throws<ArgumentException>(() => new PatientPhysiology().StartScenario(bad));
    }

    [Fact]
    public void Starting_a_scenario_sets_the_patient_asks_for_its_vitals_and_enters_the_first_phase()
    {
        var p = new PatientPhysiology();
        var requests = new List<VitalsRequest>();
        p.VitalsRequested += (_, r) => requests.Add(r);
        p.StartScenario(BuiltInScenarios.MotorcycleCrash);
        Assert.Equal("Alex Moreno", p.Patient.Name);
        Assert.Equal(0, p.Scenario!.PhaseIndex);
        Assert.Equal(2, requests.Count);
        Assert.Equal(118, requests[1].Patch.HeartRate);
        Assert.Equal(0, requests[1].Seconds);
        Assert.Equal([BleedSite.LeftThigh, BleedSite.Liver], p.Bleeds.Select(b => b.Site)); // the thigh and the liver laceration's (D207)
        Assert.Equal(("Class III shock", 120.0), p.Scenario.NextTimedTrigger(p.Seconds));
    }

    [Fact]
    public void Without_a_tourniquet_the_patient_slides_from_phase_to_phase_and_expected_actions_are_missed()
    {
        var p = new PatientPhysiology();
        p.StartScenario(BuiltInScenarios.MotorcycleCrash);
        Run(p, 121);
        Assert.Equal(1, p.Scenario!.PhaseIndex);
        var arrival = p.Expectations().Where(e => e.Phase == 0).ToList();
        Assert.All(arrival, e => Assert.Equal(ExpectationState.Missed, e.State));
        Run(p, 181);
        Assert.Equal(3, p.Scenario.PhaseIndex);
        Run(p, 121);
        Assert.Equal(CardiacRhythm.PulselessElectricalActivity, p.Rhythm);
        Assert.Equal([0, 1, 3, 4], p.Scenario.Visits.Select(v => v.Phase));
    }

    [Fact]
    public void A_tourniquet_moves_the_scenario_to_haemostasis_and_counts_as_met()
    {
        var p = new PatientPhysiology();
        p.StartScenario(BuiltInScenarios.MotorcycleCrash);
        Run(p, 30);
        p.Perform(InterventionKind.IvAccess);
        Run(p, 30);
        p.ControlBleed(p.Bleeds[0].Id, BleedControl.Tourniquet);
        Assert.Equal(2, p.Scenario!.PhaseIndex);
        var results = p.Expectations();
        Assert.Equal(ExpectationState.Met, results.Single(e => e.ActionKey == "tourniquet").State);
        Assert.Equal(60, results.Single(e => e.ActionKey == "tourniquet").DoneAt!.Value, 6);
        Assert.Equal(ExpectationState.Met, results.Single(e => e.ActionKey == "iv").State);
        Assert.Equal(ExpectationState.Due, results.Single(e => e.ActionKey == "ct-trauma").State);
        Assert.Equal("CT trauma series", results.Single(e => e.ActionKey == "ct-trauma").ActionName);
        Assert.Contains(p.Events, e => e.Lane == SimEventLane.Phase && e.Text == "Phase 3: Haemostasis");
    }

    [Fact]
    public void An_expected_action_done_after_its_time_is_late()
    {
        var p = new PatientPhysiology();
        p.StartScenario(BuiltInScenarios.StrokeOnAnticoagulant);
        Run(p, 200);
        Assert.Equal(ExpectationState.Late, p.Expectations().Single(e => e.ActionKey == "glucose").State);
        p.Perform(InterventionKind.GlucoseCheck);
        var glucose = p.Expectations().Single(e => e.ActionKey == "glucose");
        Assert.Equal(ExpectationState.Late, glucose.State);
        Assert.Equal(200, glucose.DoneAt!.Value, 6);
    }

    [Fact]
    public void Giving_lytics_in_the_stroke_scenario_moves_on_and_bleeds_into_the_brain()
    {
        var p = new PatientPhysiology();
        p.StartScenario(BuiltInScenarios.StrokeOnAnticoagulant);
        Assert.Equal(CardiacRhythm.AtrialFibrillation, p.Rhythm);
        Assert.Equal("Right weakness", p.Findings["motor"]);
        p.GiveBolus(SimDrugs.Find("alteplase")!, 0.9);
        Assert.Equal(1, p.Scenario!.PhaseIndex);
        Assert.Contains(p.ComplicationsUnderWay, c => c.Kind == ComplicationKind.IntracranialHaemorrhage);
        Assert.Contains(p.ComplicationsUnderWay, c => c.Kind == ComplicationKind.IschaemicStroke && !c.IsActive);
    }

    [Fact]
    public void Every_action_key_has_a_name()
    {
        foreach (var (key, name) in SimActions.All())
        {
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.Equal(name, SimActions.Name(key));
        }
        Assert.Equal("Assessed pupils", SimActions.Name("assessed:pupils"));
        Assert.Equal("unknown", SimActions.Name("unknown"));
    }

    [Fact]
    public void A_vitals_patch_changes_only_what_it_names_and_keeps_the_cuff_with_the_line()
    {
        var v = new VitalsPatch(HeartRate: 130, Systolic: 90, Diastolic: 50).ApplyTo(Normal);
        Assert.Equal(Normal with { HeartRate = 130, ArtSystolic = 90, ArtDiastolic = 50, NibpSystolic = 90, NibpDiastolic = 50 }, v);
    }
}
