using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>
/// D193: the brain bleed's own GCS (Sim Rad contract v3) and the scenario's brain bleed type, side and GCS: a sedated or overdosed
/// patient's bleed keeps the size its haemorrhage implies, the scenario's type beats Sim Rad's age rule, and old scenarios are unchanged.
/// </summary>
public class SimMedBrainBleedTests
{
    private sealed class FakeSimRad : ISimImagingProvider
    {
        public List<SimImagingRequest> Requests { get; } = [];

        public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult<SimImagingResult?>(new("series"));
        }
    }

    private static void Run(PatientPhysiology p, double seconds)
    {
        var v = p.Current;
        for (var t = 0.0; t < seconds; t += 0.1) v = p.Step(v, 0.1);
    }

    /// <summary>A brain bleed for 30 s, then <paramref name="meanwhile"/>, then a CT head; the request Sim Rad gets.</summary>
    private static SimImagingRequest Scan(Action<PatientPhysiology> meanwhile, Scenario? scenario = null)
    {
        var simRad = new FakeSimRad();
        var p = new PatientPhysiology(SimPatient.Default, imaging: simRad);
        if (scenario is not null) p.StartScenario(scenario);
        p.StartComplication(ComplicationKind.IntracranialHaemorrhage);
        Run(p, 30);
        meanwhile(p);
        p.OrderImaging(ImagingStudies.Find("ct-head")!);
        Run(p, 181);
        return Assert.Single(simRad.Requests);
    }

    private static double Thickness(SimImagingRequest r) => SimRadCt.HeadBleedFor(r)!.ThicknessMm;

    [Fact]
    public void A_sedated_patient_keeps_the_bleed_size_its_haemorrhage_implies()
    {
        double plain = Thickness(Scan(_ => { }));
        SimImagingRequest sedated = Scan(p =>
        {
            p.GiveBolus(SimDrugs.Find("midazolam")!, 0.05);
            Run(p, 30);
            p.SetFinding("gcs", "3");
        });

        Assert.Equal(3, sedated.Neuro!.Gcs);
        Assert.Equal(9, sedated.Neuro.BleedGcs);
        Assert.Equal(plain, Thickness(sedated));
        Assert.True(Thickness(sedated with { Neuro = sedated.Neuro with { BleedGcs = null } }) > plain); // v2 would have grown it
    }

    [Fact]
    public void An_opioid_overdose_or_fitting_lowers_the_patient_s_GCS_but_not_the_bleed_s()
    {
        double plain = Thickness(Scan(_ => { }));
        foreach (var other in new[] { ComplicationKind.OpioidOverdose, ComplicationKind.StatusEpilepticus })
        {
            SimImagingRequest r = Scan(p =>
            {
                p.StartComplication(other);
                p.SetFinding("gcs", "3");
            });
            Assert.Equal(3, r.Neuro!.Gcs);
            Assert.Equal(9, r.Neuro.BleedGcs);
            Assert.Equal(plain, Thickness(r));
        }
    }

    [Fact]
    public void A_better_GCS_later_does_not_shrink_the_bleed()
    {
        SimImagingRequest worse = Scan(p => p.SetFinding("gcs", "5"));
        SimImagingRequest recovered = Scan(p => { p.SetFinding("gcs", "5"); p.SetFinding("gcs", "13"); });

        Assert.Equal(13, recovered.Neuro!.Gcs);
        Assert.Equal(5, recovered.Neuro.BleedGcs);
        Assert.Equal(Thickness(worse), Thickness(recovered));
    }

    [Fact]
    public void With_nothing_else_to_explain_it_the_instructor_s_GCS_is_the_bleed_s_and_sizes_it_as_before()
    {
        SimImagingRequest r = Scan(p => p.SetFinding("gcs", "5"));

        Assert.Equal(5, r.Neuro!.Gcs);
        Assert.Equal(5, r.Neuro.BleedGcs);
        Assert.Null(r.Neuro.BleedType);
        Assert.Null(r.Neuro.BleedSide);
        Assert.Equal(SimRadCt.HeadBleedFor(r with { Neuro = r.Neuro with { BleedGcs = null } }), SimRadCt.HeadBleedFor(r));
    }

    private static Scenario WithBleed(ScenarioBrainBleed bleed) => BuiltInScenarios.StrokeOnAnticoagulant with { BrainBleed = bleed };

    [Fact]
    public void The_scenario_s_type_side_and_GCS_reach_Sim_Rad_and_beat_the_age_rule()
    {
        // A 78-year-old with no head injury: Sim Rad's rule would paint a subdural on the blown pupil's (left) side.
        SimImagingRequest r = Scan(_ => { }, WithBleed(new(SimBrainBleedType.Epidural, SimBodySide.Right, 6)));

        Assert.Equal(78, r.Patient.AgeYears);
        Assert.Equal(SimBrainBleedType.Epidural, r.Neuro!.BleedType);
        Assert.Equal(SimBodySide.Right, r.Neuro.BleedSide);
        Assert.Equal(6, r.Neuro.BleedGcs);
        Assert.Equal(6, r.Neuro.Gcs);
        Assert.Equal(SimBodySide.Right, r.Neuro.BlownPupil);
        IntracranialBleed bleed = SimRadCt.HeadBleedFor(r)!;
        Assert.Equal(BleedKind.Epidural, bleed.Kind);
        Assert.Equal(BleedSide.Right, bleed.Side);
    }

    [Fact]
    public void A_scenario_left_on_Auto_sends_what_it_did_before()
    {
        SimImagingRequest auto = Scan(_ => { }, BuiltInScenarios.StrokeOnAnticoagulant);
        SimImagingRequest none = Scan(_ => { }, WithBleed(new()));

        Assert.Null(auto.Neuro!.BleedType);
        Assert.Null(auto.Neuro.BleedSide);
        Assert.Equal(none.Neuro, auto.Neuro);
        Assert.Equal(BleedKind.AcuteSubdural, SimRadCt.HeadBleedFor(auto)!.Kind);
    }

    [Fact]
    public void Without_a_brain_bleed_no_bleed_GCS_type_or_side_is_sent()
    {
        var simRad = new FakeSimRad();
        var p = new PatientPhysiology(SimPatient.Default, imaging: simRad);
        p.StartScenario(WithBleed(new(SimBrainBleedType.Epidural, SimBodySide.Right, 6)) with { Phases = [new("Calm", PhaseEntry.Nothing, [], [])] });
        p.OrderImaging(ImagingStudies.Find("ct-head")!);
        Run(p, 181);

        SimImagingNeuro neuro = Assert.Single(simRad.Requests).Neuro!;
        Assert.Equal(new SimImagingNeuro(15, null, null, null), neuro);
    }

    [Fact]
    public void Scenarios_store_the_brain_bleed_only_when_one_is_chosen_and_old_ones_read_as_Auto()
    {
        string old = SimMedJson.Write(BuiltInScenarios.StrokeOnAnticoagulant);
        Assert.DoesNotContain("brainBleed", old, StringComparison.Ordinal);
        Assert.Null(SimMedJson.Read<Scenario>(old).BrainBleed);

        var chosen = WithBleed(new(SimBrainBleedType.AcuteSubdural, null, 7));
        string json = SimMedJson.Write(chosen);
        Assert.Contains("\"brainBleed\":{\"type\":\"AcuteSubdural\",\"gcs\":7}", json, StringComparison.Ordinal);
        Assert.Equal(chosen.BrainBleed, SimMedJson.Read<Scenario>(json).BrainBleed);
        Assert.Equal(chosen.BrainBleed, SimMedJson.ReadFile(SimMedJson.WriteFile(chosen)).Scenario.BrainBleed);
    }

    [Fact]
    public void The_editor_offers_Auto_and_the_painted_kinds_and_builds_the_choice()
    {
        var editor = new ScenarioEditor(BuiltInScenarios.StrokeOnAnticoagulant, 0, true);
        Assert.Equal(new SimBrainBleedType?[]
        {
            null, SimBrainBleedType.AcuteSubdural, SimBrainBleedType.Epidural, SimBrainBleedType.Intraparenchymal, SimBrainBleedType.Contusion,
            SimBrainBleedType.Subarachnoid, SimBrainBleedType.Intraventricular,
        }, editor.BleedTypes.Select(c => c.Value));
        Assert.Null(editor.BleedType.Value);
        Assert.Null(editor.BleedSide.Value);
        Assert.Null(editor.BleedGcs);
        Assert.Null(editor.Build().BrainBleed);

        editor.BleedType = editor.BleedTypes.Single(c => c.Value == SimBrainBleedType.Epidural);
        editor.BleedSide = ScenarioEditor.BleedSides.Single(c => c.Value == SimBodySide.Right);
        editor.BleedGcs = 20;
        Assert.Equal(new ScenarioBrainBleed(SimBrainBleedType.Epidural, SimBodySide.Right, 15), editor.Build().BrainBleed);

        var reopened = new ScenarioEditor(editor.Build(), 0, true);
        Assert.Equal(SimBrainBleedType.Epidural, reopened.BleedType.Value);
        Assert.Equal(SimBodySide.Right, reopened.BleedSide.Value);
        Assert.Equal(15m, reopened.BleedGcs);

        // A kind the editor doesn't offer yet is kept, not lost.
        var later = new ScenarioEditor(WithBleed(new(SimBrainBleedType.Intraparenchymal)), 0, true);
        Assert.Equal(SimBrainBleedType.Intraparenchymal, later.BleedType.Value);
        Assert.Equal(SimBrainBleedType.Intraparenchymal, later.Build().BrainBleed!.Type);
    }
}
