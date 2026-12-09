using Avalonia.Styling;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>
/// The console header and run workspace of the UI/UX unification (SMD-01, 02, 05, 06, 08, 10): one Primary that follows the run,
/// the workspace keys, the event log that appends, the dark console while live, staged vitals and the monitor's state pill.
/// </summary>
public class SimMedHeaderTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public void The_primary_follows_the_run_from_start_to_end_and_save_to_debrief()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            using var vm = Console();
            Assert.Equal("Start Scenario", vm.RunPrimaryText);
            Assert.Equal(SimMedViewModel.Lead, vm.HeaderLead);

            vm.SelectedScenario = BuiltInScenarios.MotorcycleCrash;
            vm.RunPrimaryCommand.Execute(null);
            Assert.Equal(SimMedRunStage.Running, vm.RunStage);
            Assert.Equal("End and Save Run", vm.RunPrimaryText);
            Assert.True(vm.HoldsIdleLock);
            Assert.StartsWith(BuiltInScenarios.MotorcycleCrash.Name + " · Phase 1", vm.HeaderLead);

            vm.RunPrimaryCommand.Execute(null);
            Assert.Equal(SimMedRunStage.Saved, vm.RunStage);
            Assert.Equal("Debrief", vm.RunPrimaryText);
            Assert.False(vm.HoldsIdleLock);
            Assert.Equal(SimMedViewModel.Lead, vm.HeaderLead);
            var saved = Assert.Single(vm.SavedRuns);

            vm.RunPrimaryCommand.Execute(null);
            Assert.Equal(SimMedWorkspace.Plan, vm.Workspace);
            Assert.Equal(SimMedPlanView.Review, vm.PlanView);
            Assert.Equal(saved.Id, vm.ReviewedRun!.Id);
            Assert.Equal(SimMedRunStage.Idle, vm.RunStage);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void End_and_save_without_anyone_signed_in_keeps_the_run_going()
    {
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = null;
        try
        {
            using var vm = Console();
            vm.StartScenarioCommand.Execute(null);
            vm.EndAndSaveRunCommand.Execute(null);
            Assert.Equal(SimMedRunStage.Running, vm.RunStage);
            Assert.Equal(SimMedAccess.SignInMessage, vm.RunMessage);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void Ctrl_1_to_6_show_the_workspaces_and_esc_closes_only_an_open_bay()
    {
        using var vm = Console();
        vm.ShowWorkspaceCommand.Execute("0");
        Assert.Equal(SimMedWorkspace.Prepare, vm.Workspace);
        vm.ShowWorkspaceCommand.Execute("5");
        Assert.Equal(SimMedWorkspace.Plan, vm.Workspace);
        vm.ShowWorkspaceCommand.Execute("9");
        Assert.Equal(SimMedWorkspace.Plan, vm.Workspace);

        Assert.False(vm.CloseBayCommand.CanExecute(null));
        vm.ToggleBayCommand.Execute(null);
        Assert.True(vm.CloseBayCommand.CanExecute(null));
        vm.CloseBayCommand.Execute(null);
        Assert.False(vm.IsBayOpen);
    }

    [Fact]
    public void The_sim_med_keys_are_listed_and_mean_one_thing()
    {
        var keys = KeyboardShortcuts.All.Where(s => s.Area == KeyboardShortcuts.SimMed).SelectMany(s => s.Keys).ToList();
        Assert.Contains("Ctrl+6", keys);
        Assert.Contains(SimMedViewModel.RunPrimaryKey, keys);
        Assert.Contains("Ctrl+L", keys);
        Assert.Empty(KeyMap.Conflicts(KeyboardShortcuts.Map));
    }

    [Fact]
    public void New_events_go_in_at_the_top_and_the_log_keeps_the_whole_run()
    {
        using var vm = Console();
        for (var i = 0; i < 250; i++) vm.Physiology.Note($"Note {i}");
        vm.Tick();
        Assert.True(vm.EventLog.Count >= 250);
        var oldest = vm.EventLog[^1];

        vm.Physiology.Note("Latest");
        vm.Tick();
        Assert.Equal("Latest", vm.EventLog[0].Text);
        Assert.Equal("Note", vm.EventLog[0].LaneText);
        Assert.Same(oldest, vm.EventLog[^1]);   // appended, not rebuilt
    }

    [Fact]
    public void Event_rows_name_their_lane_in_a_pill()
    {
        var vitals = VitalsSnapshot.Of(PatientPresets.NormalAdult.Vitals);
        Assert.Equal("Drug", EventRow.Of(new SimEvent(1, "Adrenaline", SimEventKind.Note, SimEventLane.Drugs, vitals)).LaneText);
        Assert.Equal("Assessed", EventRow.Of(new SimEvent(1, "Pupils", SimEventKind.Assessed, SimEventLane.D, vitals)).LaneText);
        var danger = EventRow.Of(new SimEvent(1, "VF", SimEventKind.Danger, SimEventLane.Phase, vitals));
        Assert.Equal("Phase", danger.LaneText);
        Assert.Equal("Bad", danger.LaneTone);
    }

    [Fact]
    public void Staged_vitals_name_the_changed_fields_and_what_the_monitor_has_now()
    {
        using var vm = Console();
        Assert.False(vm.HasStaged);
        vm.HeartRate = 128;
        vm.SpO2 = 88;
        Assert.True(vm.HasStaged);
        Assert.Equal("2 changes not on the monitor", vm.StagedText);
        Assert.True(vm.HeartRateStage.IsChanged);
        Assert.Equal("now 80", vm.HeartRateStage.NowText);
        Assert.False(vm.CvpStage.IsChanged);

        vm.ApplyCommand.Execute(null);
        Assert.False(vm.HasStaged);
        Assert.False(vm.HeartRateStage.IsChanged);
        Assert.Equal("over 30 s", vm.SendOverText);
    }

    [Fact]
    public void The_console_turns_dark_only_while_a_run_is_live()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            using var vm = Console();
            Assert.True(UiScaleService.Settings.SimMedDarkWhileLive);   // on by default
            Assert.Equal(ThemeVariant.Default, vm.ConsoleTheme);
            vm.StartScenarioCommand.Execute(null);
            Assert.Equal(ThemeVariant.Dark, vm.ConsoleTheme);
            vm.EndAndSaveRunCommand.Execute(null);
            Assert.Equal(ThemeVariant.Default, vm.ConsoleTheme);
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void Plans_review_of_the_live_run_follows_only_while_plan_is_on_screen()
    {
        using var vm = Console();
        vm.ShowWorkspaceCommand.Execute("1");   // Run
        vm.RecordDecisionCommand.Execute(vm.DecisionChoices[0]);
        vm.Tick();
        Assert.Empty(vm.ReviewTeamEvents);

        vm.ShowWorkspaceCommand.Execute("5");   // Plan catches up when it shows
        Assert.Contains(vm.ReviewTeamEvents, e => e.Kind == SimEventKind.TeamDecision);
    }

    [Fact]
    public void The_scenario_sheet_knows_when_the_scenario_was_changed()
    {
        var editor = new ScenarioEditor(BuiltInScenarios.MotorcycleCrash, 0, true);
        Assert.False(editor.IsDirty);   // building the editor is no change
        editor.Name = "Motorcycle crash, night shift";
        Assert.True(editor.IsDirty);
    }

    [Fact]
    public void The_monitor_pill_says_whether_the_students_see_it()
    {
        using var vm = Console();
        Assert.Equal(("Monitor closed", "Bad"), (vm.MonitorPillText, vm.MonitorPillTone));
        vm.IsMonitorOpen = true;
        Assert.Equal(("Monitor in a window", "Info"), (vm.MonitorPillText, vm.MonitorPillTone));
        vm.IsMonitorFullScreen = true;
        Assert.Equal(("Monitor full screen", "Ok"), (vm.MonitorPillText, vm.MonitorPillTone));
    }
}
