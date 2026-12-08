using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>
/// D207: internal injuries (a liver laceration with an AAST grade and its own internal bleed), how they feed the circulation and are
/// stopped, what the team finds (abdomen, FAST), how scenarios author them, and Sim Rad contract v4's injury list.
/// </summary>
public class SimMedInternalInjuryTests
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

    private static PatientPhysiology Engine(ISimImagingProvider? imaging = null) =>
        new(SimPatient.Default with { WeightKg = 80 }, imaging: imaging);

    private static void Run(PatientPhysiology p, double seconds)
    {
        var v = p.Current;
        for (var t = 0.0; t < seconds - 1e-9; t += 0.5) v = p.Step(v, 0.5);
    }

    [Fact]
    public void Grades_run_I_to_V_with_rising_default_bleeds()
    {
        var rates = Enumerable.Range(1, 5).Select(g => InternalInjuries.DefaultRate(InternalInjuryKind.LiverLaceration, g)).ToList();
        Assert.Equal(rates.OrderBy(r => r), rates);
        Assert.All(rates.Take(2), r => Assert.True(r < InternalInjuries.ActiveBleedMlPerMin)); // AAST 2018: active bleeding from III
        Assert.All(rates.Skip(2), r => Assert.True(r >= InternalInjuries.ActiveBleedMlPerMin));
        Assert.Equal(rates[4], InternalInjuries.DefaultRate(InternalInjuryKind.LiverLaceration, 9)); // clamped
        Assert.Equal("Liver laceration, AAST grade IV", InternalInjuries.Name(InternalInjuryKind.LiverLaceration, 4));
    }

    [Fact]
    public void An_injury_bleeds_inside_through_its_own_bleed_and_sets_the_abdomen()
    {
        var p = Engine();
        var injury = p.StartInjury(InternalInjuryKind.LiverLaceration, 4);

        Bleed bleed = Assert.Single(p.Bleeds);
        Assert.Same(bleed, injury.Bleed);
        Assert.Equal(BleedSite.Liver, bleed.Site);
        Assert.Null(bleed.Valve); // the blood stays inside: no valve of the blood rig
        Assert.Equal(40, bleed.RateMlPerMin);
        Assert.Equal("Tender right upper quadrant", p.Findings["abdomen"]);
        Assert.Equal("None found", p.Findings["wounds"]);
        Assert.Contains(p.Events, e => e.Text == "Injury: Liver laceration, AAST grade IV");
        Assert.Equal(12, p.StartInjury(InternalInjuryKind.LiverLaceration, 2, 12).Bleed.RateMlPerMin); // the author's rate wins
    }

    [Fact]
    public void Its_blood_loss_feeds_the_circulation_like_any_bleed()
    {
        var p = Engine();
        p.StartInjury(InternalInjuryKind.LiverLaceration, 5);
        Run(p, 15 * 60);

        Assert.Equal(p.BloodLossMl, p.Injuries[0].Bleed.LostMl, 6);
        Assert.Equal(p.BloodLossMl, p.HaemoperitoneumMl, 6);
        Assert.InRange(p.BloodLossMl, 1400, 1600); // 100 mL/min for 15 min
        Assert.True(p.Current.HeartRate > PatientPresets.NormalAdult.Vitals.HeartRate + 20);
        Assert.True(p.Current.ArtSystolic < PatientPresets.NormalAdult.Vitals.ArtSystolic);
    }

    [Fact]
    public void Laparotomy_or_embolisation_stops_it_and_a_tourniquet_does_not_fit()
    {
        foreach (var control in new[] { BleedControl.Laparotomy, BleedControl.Embolisation })
        {
            var p = Engine();
            var bleed = p.StartInjury(InternalInjuryKind.LiverLaceration, 4).Bleed;
            Assert.False(p.ControlBleed(bleed.Id, BleedControl.Tourniquet));
            Assert.False(p.ControlBleed(bleed.Id, BleedControl.DirectPressure));
            Assert.True(p.ControlBleed(bleed.Id, control));
            Assert.Equal(0, p.EffectiveRate(bleed));
            Assert.Equal(control == BleedControl.Laparotomy ? "laparotomy" : "embolise", BleedSites.Key(control));
        }
        Assert.False(BleedSites.Fits(BleedControl.Laparotomy, BleedSite.LeftThigh));
        Assert.True(BleedSites.Fits(BleedControl.Embolisation, BleedSite.Pelvis));
        Assert.DoesNotContain(BleedSite.Liver, BleedSites.Startable);
    }

    [Fact]
    public void Tranexamic_acid_slows_it_as_it_slows_every_bleed()
    {
        var p = Engine();
        var bleed = p.StartInjury(InternalInjuryKind.LiverLaceration, 4).Bleed;
        var before = p.EffectiveRate(bleed);
        var txa = SimDrugs.Find("txa")!;
        p.GiveBolus(txa, txa.ReferenceBolus);
        Run(p, 60);
        Assert.True(p.EffectiveRate(bleed) < before);
    }

    [Fact]
    public void A_FAST_finds_free_fluid_once_enough_blood_is_in_the_belly()
    {
        var p = Engine(new PendingSimImaging());
        p.StartInjury(InternalInjuryKind.LiverLaceration, 4);
        var early = p.OrderImaging(ImagingStudies.Find("fast")!);
        Run(p, 181); // 40 mL/min for 3 min: 120 mL, under the 250 mL a FAST sees
        Assert.Equal(ImagingOrderStatus.NoImagesYet, early.Status);
        Assert.StartsWith("FAST negative", early.Findings);

        Run(p, 120);
        var later = p.OrderImaging(ImagingStudies.Find("fast")!);
        Run(p, 181); // 8 min: 320 mL
        Assert.StartsWith("FAST positive: free fluid in Morison's pouch", later.Findings);
        Assert.Contains(p.Events, e => e.Text == later.Findings);
        Assert.Null(p.OrderImaging(ImagingStudies.Find("cxr")!).Findings);
    }

    [Fact]
    public void The_abdomen_distends_with_a_large_haemoperitoneum_unless_the_instructor_set_it()
    {
        var p = Engine();
        p.StartInjury(InternalInjuryKind.LiverLaceration, 5);
        Run(p, 16 * 60);
        Assert.Equal("Distended, tender", p.Findings["abdomen"]);

        var q = Engine();
        q.StartInjury(InternalInjuryKind.LiverLaceration, 5);
        q.SetFinding("abdomen", "Soft, non-tender");
        Run(q, 16 * 60);
        Assert.Equal("Soft, non-tender", q.Findings["abdomen"]);
    }

    [Fact]
    public void Contract_v4_carries_each_injury_with_its_grade_age_blood_lost_and_bleeding()
    {
        var simRad = new FakeSimRad();
        var p = Engine(simRad);
        Run(p, 10);
        var liver = p.StartInjury(InternalInjuryKind.LiverLaceration, 4);
        Run(p, 60);
        p.OrderImaging(ImagingStudies.Find("ct-abdomen")!);
        Run(p, 181);
        p.ControlBleed(liver.Bleed.Id, BleedControl.Embolisation);
        p.OrderImaging(ImagingStudies.Find("ct-abdomen")!);
        Run(p, 181);

        Assert.True(SimImagingContract.Version >= 4); // v5 (D237) adds interventions; the injuries are unchanged
        Assert.Equal(2, simRad.Requests.Count);
        var first = Assert.Single(simRad.Requests[0].Injuries!);
        Assert.Equal(SimImagingContract.Version, simRad.Requests[0].Version);
        Assert.Equal(InternalInjuryKind.LiverLaceration, first.Kind);
        Assert.Equal(SimOrgan.Liver, first.Organ);
        Assert.Null(first.Side);
        Assert.Equal(4, first.Grade);
        Assert.InRange(first.SecondsSinceOnset, 239, 241);
        Assert.InRange(first.BloodLostMl, 155, 165); // the haemoperitoneum: 40 mL/min for 4 min
        Assert.True(first.ActivelyBleeding);

        var after = Assert.Single(simRad.Requests[1].Injuries!);
        Assert.False(after.ActivelyBleeding);
        Assert.True(after.BloodLostMl > first.BloodLostMl);
        Assert.Equal(liver.Bleed.LostMl, after.BloodLostMl, 6); // stopped by embolisation: no more blood in the belly
        Assert.Contains(simRad.Requests[1].Bleeds, b => b.Site == BleedSite.Liver && b.Control == BleedControl.Embolisation);
    }

    [Fact]
    public void A_run_without_injuries_sends_an_empty_list_and_an_older_request_none()
    {
        var simRad = new FakeSimRad();
        var p = Engine(simRad);
        p.OrderImaging(ImagingStudies.Find("ct-head")!);
        Run(p, 181);
        var r = Assert.Single(simRad.Requests);
        Assert.Empty(r.Injuries!);
        Assert.Null((r with { Version = 3, Injuries = null }).Injuries);
    }

    private sealed class EchoModality : ISimRadModality
    {
        public SimImagingRequest? Got { get; private set; }
        public string Modality => "CT";

        public Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
        {
            Got = job.Request;
            return Task.FromResult<SimImagingResult?>(new(job.OutputFolder));
        }
    }

    [Fact]
    public async Task Sim_Rad_accepts_a_v4_request_and_refuses_a_newer_one()
    {
        var ct = new EchoModality();
        var simRad = new SimRadImaging(Path.Combine(Path.GetTempPath(), "olympus-unused"), [ct]);
        var p = Engine(simRad);
        p.StartInjury(InternalInjuryKind.LiverLaceration, 3);
        var order = p.OrderImaging(ImagingStudies.Find("ct-abdomen")!);
        // Simulated time until the order is on the table and sent; then wait for Sim Rad's task itself (it runs on the
        // thread pool, so under a loaded full-suite run it can finish well after any fixed number of short delays), and
        // one more step takes the images.
        for (var i = 0; i < 400 && order.Making is null; i++) Run(p, 0.5);
        Assert.NotNull(order.Making);
        await order.Making!.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Run(p, 0.5);

        Assert.Equal(ImagingOrderStatus.ImagesReady, order.Status);
        Assert.Equal(SimImagingContract.Version, ct.Got!.Version);
        Assert.Equal(3, Assert.Single(ct.Got.Injuries!).Grade);
        Assert.Null(await simRad.MakeImagesAsync(ct.Got with { Version = SimImagingContract.Version + 1 }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Scenarios_start_injuries_in_a_phase_and_old_scenarios_load_without_them()
    {
        var crash = BuiltInScenarios.MotorcycleCrash;
        Assert.Equal(new InjuryStart(InternalInjuryKind.LiverLaceration, 3), Assert.Single(crash.Phases[0].OnEntry.Injuries!));
        var p = Engine();
        p.StartScenario(crash);
        var injury = Assert.Single(p.Injuries);
        Assert.Equal(3, injury.Grade);
        Assert.Equal(10, injury.Bleed.RateMlPerMin);

        string json = SimMedJson.Write(crash);
        Assert.Contains("\"injuries\":[{\"kind\":\"LiverLaceration\",\"grade\":3}]", json, StringComparison.Ordinal);
        Assert.Equal(crash.Phases[0].OnEntry.Injuries, SimMedJson.Read<Scenario>(json).Phases[0].OnEntry.Injuries);
        string old = SimMedJson.Write(BuiltInScenarios.StrokeOnAnticoagulant);
        Assert.DoesNotContain("injuries", old, StringComparison.Ordinal);
        Assert.All(SimMedJson.Read<Scenario>(old).Phases, ph => Assert.Null(ph.OnEntry.Injuries));

        var bad = crash with { Phases = [crash.Phases[0] with { OnEntry = new PhaseEntry(Injuries: [new(InternalInjuryKind.LiverLaceration, 7, -1)]) }] };
        Assert.Equal(["Phase 1 has an injury graded outside I to V.", "Phase 1 has an injury with a negative bleed rate."],
            bad.Problems().Where(x => x.Contains("injury", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_editor_adds_an_injury_with_the_grade_s_rate_as_its_placeholder_and_builds_it()
    {
        var editor = new ScenarioEditor(BuiltInScenarios.StrokeOnAnticoagulant, 0, true);
        var phase = editor.Phases[1];
        phase.AddInjuryCommand.Execute(null);
        var row = Assert.Single(phase.Injuries);
        Assert.Equal(3, row.Grade.Value);
        Assert.Null(row.Rate);
        Assert.Equal("Auto: 10", row.RatePlaceholder);
        row.Grade = InjuryEditor.Grades.Single(g => g.Value == 5);
        Assert.Equal("Auto: 100", row.RatePlaceholder);
        Assert.Equal(new InjuryStart(InternalInjuryKind.LiverLaceration, 5), Assert.Single(editor.Build().Phases[1].OnEntry.Injuries!));

        row.Rate = 25;
        var reopened = new ScenarioEditor(editor.Build(), 0, true);
        var back = Assert.Single(reopened.Phases[1].Injuries);
        Assert.Equal(5, back.Grade.Value);
        Assert.Equal(25m, back.Rate);
        Assert.DoesNotContain(BleedSite.Liver, phase.Sites);

        back.RemoveCommand.Execute(null);
        Assert.Null(reopened.Build().Phases[1].OnEntry.Injuries);
    }
}
