using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>Recording a sim run (D152): a sample a second with the rhythm, events timed from the run's start, saving from Plan › Runs.</summary>
public class SimMedRunRecordingTests
{
    private static void Advance(SimMedViewModel vm, double seconds)
    {
        for (var t = 0.0; t < seconds - 1e-9; t += 0.25)
        {
            vm.Monitor.Advance(0.25);
            vm.Tick();
        }
    }

    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public void The_recorder_samples_once_a_second_and_times_events_from_the_start_of_the_run()
    {
        var p = new PatientPhysiology();
        for (var i = 0; i < 20; i++) p.Step(PatientPresets.NormalAdult.Vitals, 0.5);   // 10 s before the run
        var recorder = new SimRunRecorder(() => new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc));
        recorder.Start(p);
        p.Note("Before nothing");
        for (var i = 0; i < 20; i++) p.Step(PatientPresets.NormalAdult.Vitals, 0.25);  // 5 s
        recorder.Sample(p);
        p.SetRhythm(CardiacRhythm.AtrialFibrillation);
        for (var i = 0; i < 12; i++)
        {
            p.Step(PatientPresets.NormalAdult.Vitals, 0.25);
            recorder.Sample(p);
        }

        var run = recorder.Finish(p);
        Assert.InRange(run.Trend.Count, 3, 5);                        // the start, then one a second over 3 s
        Assert.Equal("AtrialFibrillation", run.Trend.Rhythm[^1]);
        Assert.Equal(0, run.Trend.T[0]);
        Assert.All(run.Events, e => Assert.InRange(e.Seconds, 0, 8.1));
        Assert.Contains(run.Events, e => e.Text == "Before nothing");
        Assert.InRange(run.DurationSeconds, 7.9, 8.1);
        Assert.Null(run.Scenario);
    }

    [Fact]
    public void A_scenario_started_during_the_run_is_its_snapshot_and_starts_a_new_run()
    {
        using var vm = Console();
        Advance(vm, 3);
        vm.SelectedScenario = BuiltInScenarios.MotorcycleCrash;
        vm.StartScenarioCommand.Execute(null);
        Advance(vm, 2);

        Assert.Contains("0:02", vm.RunStatusText);
        Assert.Equal(BuiltInScenarios.MotorcycleCrash.Name, vm.Physiology.Scenario!.Scenario.Name);
    }

    [Fact]
    public void Save_run_keeps_the_run_with_its_team_and_starts_a_new_one()
    {
        using var db = TestDatabase.Create();
        var nurse = new User { Username = "nurse", FirstName = "Nia", LastName = "Ortiz", AccessLevel = AccessLevels.Client };
        nurse.UserId = UserManager.AddUser(nurse, "secret123");
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            using var vm = Console();
            vm.SelectedScenario = BuiltInScenarios.MotorcycleCrash;
            vm.StartScenarioCommand.Execute(null);
            Advance(vm, 4);
            vm.RunTeamLabel = "Team B";
            vm.RunTrainees[0].Account = vm.Accounts.Single(a => a.Id == nurse.UserId);
            vm.RunTrainees[0].Role = "Airway";
            vm.AddTraineeCommand.Execute(null);
            vm.RunTrainees[1].Name = "Dr Kim";
            vm.RunTrainees[1].Role = "Lead";
            vm.RunNotes = "Tourniquet late";

            vm.SaveRunCommand.Execute(null);

            var row = Assert.Single(vm.SavedRuns);
            Assert.Equal(BuiltInScenarios.MotorcycleCrash.Name, row.Title);
            Assert.Contains("Airway: Nia Ortiz", row.Team);
            Assert.Contains("Lead: Dr Kim", row.Team);
            Assert.Empty(vm.RunNotes);
            Assert.Equal("Team B", vm.RunTeamLabel);
            var stored = SimMedStore.Run(row.Id)!;
            Assert.InRange(stored.Trend.Count, 4, 6);
            Assert.Equal("Tourniquet late", stored.Notes);
            Assert.Contains(stored.Events, e => e.Text.StartsWith("Scenario:", StringComparison.Ordinal));

            // The nurse, a client account linked as a trainee, sees the run under My sim runs.
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "nurse");
            using var hers = Console();
            Assert.Equal("My sim runs", hers.SavedRunsTitle);
            Assert.Single(hers.SavedRuns);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void Deleting_a_saved_run_asks_first()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            using var vm = Console();
            Advance(vm, 2);
            vm.SaveRunCommand.Execute(null);
            var row = Assert.Single(vm.SavedRuns);

            vm.DeleteRunCommand.Execute(row);
            Assert.Single(vm.SavedRuns);
            Assert.Contains("Click Delete again", vm.RunMessage);
            vm.DeleteRunCommand.Execute(row);
            Assert.Empty(vm.SavedRuns);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void Saving_without_anyone_signed_in_says_so()
    {
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = null;
        try
        {
            using var vm = Console();
            vm.SaveRunCommand.Execute(null);
            Assert.Equal(SimMedAccess.SignInMessage, vm.RunMessage);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }
}
