using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>Review of a saved run (D151): expectations scored from stored events, the CSV, the PDF debrief, and scenario files.</summary>
public class SimMedReviewTests
{
    private static readonly VitalsSnapshot V = new(110, 100, 60, 96, 22);

    /// <summary>The motorcycle scenario run: tourniquet at 90 s (by 2:00: met), no IV access (missed when the phase moved on).</summary>
    private static SimRunRecord Run()
    {
        var trend = new SimTrend();
        var vitals = PatientPresets.NormalAdult.Vitals;
        for (var t = 0; t <= 200; t++) trend.Add(t, vitals with { SpO2 = 99 - t / 50 }, t < 150 ? CardiacRhythm.Sinus : CardiacRhythm.AtrialFibrillation);
        return new SimRunRecord
        {
            Scenario = BuiltInScenarios.MotorcycleCrash, ScenarioName = BuiltInScenarios.MotorcycleCrash.Name, Patient = BuiltInScenarios.MotorcycleCrash.Patient,
            Events =
            [
                new SimEvent(0, "Scenario: " + BuiltInScenarios.MotorcycleCrash.Name, SimEventKind.Note, SimEventLane.Phase, V),
                new SimEvent(0, "Phase 1: " + BuiltInScenarios.MotorcycleCrash.Phases[0].Name, SimEventKind.Note, SimEventLane.Phase, V),
                new SimEvent(40, "Assessed wounds: Left thigh laceration", SimEventKind.Assessed, SimEventLane.E, V, "assessed:wounds"),
                new SimEvent(90, "Tourniquet on the left thigh", SimEventKind.Note, SimEventLane.Bleeding, V, "tourniquet"),
                new SimEvent(91, "Phase 3: " + BuiltInScenarios.MotorcycleCrash.Phases[2].Name, SimEventKind.Note, SimEventLane.Phase, V),
                new SimEvent(120, "Decision: call the trauma surgeon, \"now\"", SimEventKind.TeamDecision, SimEventLane.Decisions, V),
            ],
            Trend = trend, TeamLabel = "Team B", Notes = "Tourniquet quick; IV access never placed.",
            Trainees = [new SimRunTrainee(null, "Dr Kim", "Lead")],
            StartedAt = new DateTime(2026, 12, 2, 18, 15, 0, DateTimeKind.Utc), EndedAt = new DateTime(2026, 12, 2, 18, 18, 20, DateTimeKind.Utc),
            DurationSeconds = 200
        };
    }

    [Fact]
    public void A_saved_run_is_scored_from_its_events()
    {
        var results = SimRunReview.Expectations(Run());
        Assert.Equal(ExpectationState.Met, results.Single(r => r.ActionKey == "tourniquet").State);
        Assert.Equal(ExpectationState.Missed, results.Single(r => r.Phase == 0 && r.ActionKey != "tourniquet").State);
        Assert.All(results, r => Assert.Contains(r.Phase, new[] { 0, 2 }));
        Assert.Equal(2, SimRunReview.TeamEvents(Run()).Count(e => e.Kind != SimEventKind.Note));   // the assessment and the decision
        Assert.Contains("SpO2 95–99 %", SimRunReview.VitalsRange(Run()));
        Assert.Empty(SimRunReview.Expectations(new SimRunRecord()));
    }

    [Fact]
    public void The_csv_has_every_event_and_every_trend_sample_in_time_order()
    {
        var run = Run();
        var csv = CsvWriter.Build(SimRunReview.CsvHeaders, SimRunReview.CsvRows(run));
        var lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + run.Events.Count + run.Trend.Count, lines.Length);
        Assert.StartsWith("Row,Seconds,Time,Text", lines[0]);
        Assert.Contains(lines, l => l.Contains("\"Decision: call the trauma surgeon, \"\"now\"\"\""));
        Assert.EndsWith("Atrial fibrillation", SimRunReview.VitalsRange(run)[^1]);
        Assert.Contains(lines, l => l.StartsWith("Trend,200,03:20,") && l.EndsWith(",AtrialFibrillation"));
        Assert.EndsWith(".csv", SimRunReview.FileName(run, "csv"));
    }

    [Fact]
    public void The_debrief_is_a_pdf()
    {
        var pdf = SimMedDebriefService.GeneratePdf(Run(), ReportLetterhead.None);
        Assert.True(pdf.Length > 2000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void A_saved_run_opens_in_review_and_its_notes_can_be_changed()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            SimMedStore.Save(Run());
            var time = new DateTime(2026, 12, 2, 12, 0, 0);
            using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
            vm.ReviewRunCommand.Execute(vm.SavedRuns.Single());

            Assert.True(vm.IsReviewView && vm.IsReviewingSavedRun);
            Assert.Contains(vm.ReviewExpectations, r => r.State == ExpectationState.Met);
            Assert.Contains(vm.ReviewTeamEvents, e => e.Text.StartsWith("Decision"));
            vm.Tick();
            Assert.Contains(vm.ReviewTeamEvents, e => e.Text.StartsWith("Decision"));   // the live run doesn't overwrite it

            vm.ReviewNotes = "Practise IV access under pressure.";
            vm.SaveReviewedRunCommand.Execute(null);
            Assert.Equal("Practise IV access under pressure.", SimMedStore.Run(vm.SavedRuns.Single().Id)!.Notes);

            vm.BackToLiveRunCommand.Execute(null);
            Assert.False(vm.IsReviewingSavedRun);
            Assert.DoesNotContain(vm.ReviewTeamEvents, e => e.Text.StartsWith("Decision"));
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void Importing_a_scenario_file_saves_the_scenario_and_the_drugs_it_carries()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var drug = SimDrugs.Ketamine with { Key = "custom-abc123", Name = "Esketamine" };
            SimDrugs.UseCustom([drug]);
            var scenario = BuiltInScenarios.MotorcycleCrash with
            {
                Name = "Shared crash",
                Phases = [.. BuiltInScenarios.MotorcycleCrash.Phases.Select((p, i) => i == 0 ? p with { Expected = [.. p.Expected, new ExpectedAction(drug.Key, 60)] } : p)]
            };
            var text = SimMedJson.WriteFile(scenario);
            SimDrugs.UseCustom([]);

            var time = new DateTime(2026, 12, 2, 12, 0, 0);
            using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
            vm.ImportScenarioText(text);

            Assert.Equal("Imported \"Shared crash\".", vm.PrepareMessage);
            Assert.Equal("Shared crash", vm.SelectedScenarioItem!.Name);
            Assert.Equal("Esketamine", SimMedStore.Drugs().Single(d => d.Drug.Key == "custom-abc123").Drug.Name);
            Assert.Equal("Esketamine", SimActions.Name("custom-abc123"));

            vm.ImportScenarioText("not json");
            Assert.Equal("This file isn't an Olympus scenario.", vm.PrepareMessage);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
            SimDrugs.UseCustom([]);
            Comorbidities.UseCustom([]);
        }
    }
}
