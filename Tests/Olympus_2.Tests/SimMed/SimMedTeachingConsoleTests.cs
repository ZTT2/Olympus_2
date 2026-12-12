using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>The SMD ideas on the console: time out, alarms, labs, 12-lead, screening, questions, handover, roster.</summary>
public class SimMedTeachingConsoleTests
{
    [Fact]
    public void A_time_out_freezes_the_monitor_and_logs_the_pause_and_the_note()
    {
        var now = new DateTime(2026, 12, 11, 9, 0, 0);
        using var vm = new SimMedViewModel(() => now);
        vm.ToggleTimeOutCommand.Execute(null);
        Assert.True(vm.IsTimeOut);
        Assert.Equal(0, vm.Monitor.Advance(1));
        vm.TeachingNote = "Why fluids first?";
        vm.AddTeachingNoteCommand.Execute(null);
        now = now.AddSeconds(75);
        vm.ToggleTimeOutCommand.Execute(null);
        Assert.False(vm.IsTimeOut);
        var texts = vm.Physiology.Events.Select(e => e.Text).ToList();
        Assert.Contains(texts, t => t.StartsWith("Time out", StringComparison.Ordinal));
        Assert.Contains(texts, t => t.Contains("Why fluids first?", StringComparison.Ordinal));
        Assert.Contains(texts, t => t.Contains("01:15", StringComparison.Ordinal));
    }

    [Fact]
    public void An_ordered_lab_is_due_then_back_with_a_result_on_the_log()
    {
        using var vm = new SimMedViewModel();
        var lactate = LabTests.Find("lab:lactate")!;
        vm.OrderLabCommand.Execute(lactate);
        var row = Assert.Single(vm.LabOrders);
        Assert.False(row.IsBack);
        for (var t = 0.0; t <= lactate.TurnaroundSeconds + 1; t += 1) vm.Physiology.Step(vm.Monitor.Target, 1);
        Assert.True(row.IsBack);
        Assert.Contains(vm.Physiology.Events, e => e.Text.StartsWith("Result Lactate", StringComparison.Ordinal));
    }

    [Fact]
    public void A_twelve_lead_is_logged_with_its_reading_and_the_teams_reading_as_a_decision()
    {
        using var vm = new SimMedViewModel();
        vm.TakeTwelveLeadCommand.Execute(null);
        Assert.True(vm.HasTwelveLead);
        Assert.Contains(vm.Physiology.Events, e => e.ActionKey == SimActions.TwelveLeadKey);
        vm.TwelveLeadReading = "Sinus, normal";
        vm.LogTwelveLeadReadingCommand.Execute(null);
        Assert.Contains(vm.Physiology.Events, e => e.Kind == SimEventKind.TeamDecision && e.Text.Contains("Sinus, normal", StringComparison.Ordinal));
    }

    [Fact]
    public void Ordering_contrast_ct_without_screening_logs_a_warning_and_a_missed_expectation()
    {
        using var vm = new SimMedViewModel();
        vm.SelectedStudy = ImagingStudies.Find("ctpa")!;
        Assert.True(vm.NeedsScreening);
        vm.Screening.First().IsDone = true;
        vm.OrderStudyCommand.Execute(null);
        Assert.Contains(vm.Physiology.Events, e => e.Kind == SimEventKind.Warning && e.Text.StartsWith("Not screened", StringComparison.Ordinal));
        Assert.Contains(vm.Physiology.Events, e => e.ActionKey == ImagingSafety.Key(ImagingSafety.ContrastAllergy));
    }

    [Fact]
    public void Released_answers_are_logged_once()
    {
        using var vm = new SimMedViewModel();
        vm.SelectedScenario = ImagingSuite.ContrastReaction;
        vm.StartScenarioCommand.Execute(null);
        var q = vm.PatientQuestions.First();
        q.ReleaseCommand.Execute(null);
        Assert.True(q.IsReleased);
        Assert.False(q.ReleaseCommand.CanExecute(null));
        Assert.Single(vm.Physiology.Events, e => e.Text.Contains(q.Answer, StringComparison.Ordinal));
    }

    [Fact]
    public void The_handover_check_is_logged_with_its_summary()
    {
        using var vm = new SimMedViewModel();
        vm.HandoverSituation = "Heart rate 80, BP 120/80, sats 98, breathing 14";
        vm.CheckHandoverCommand.Execute(null);
        Assert.StartsWith("4 of 4 covered", vm.HandoverSummary, StringComparison.Ordinal);
        Assert.Contains(vm.Physiology.Events, e => e.Text.StartsWith("Handover (SBAR)", StringComparison.Ordinal));
    }

    [Fact]
    public void Rotating_roles_moves_each_role_to_the_next_trainee()
    {
        using var vm = new SimMedViewModel();
        vm.RunTrainees[0].Name = "Ann";
        vm.RunTrainees[0].Role = SimMedViewModel.TraineeRoles[0];
        vm.AddTraineeCommand.Execute(null);
        vm.RunTrainees[1].Name = "Ben";
        vm.RunTrainees[1].Role = SimMedViewModel.TraineeRoles[1];
        vm.RotateRolesCommand.Execute(null);
        Assert.Equal(SimMedViewModel.TraineeRoles[1], vm.RunTrainees[0].Role);
        Assert.Equal(SimMedViewModel.TraineeRoles[0], vm.RunTrainees[1].Role);
        Assert.Contains("Rotation 2", vm.RotationText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_low_saturation_raises_the_alarm_on_the_monitor_and_the_log()
    {
        using var vm = new SimMedViewModel { SelectedTransition = VitalsTransition.Instant };
        vm.SpO2 = 80;
        vm.ApplyCommand.Execute(null);
        vm.Monitor.Advance(0.1);
        vm.Tick();
        Assert.True(vm.HasAlarm);
        Assert.Equal(AlarmTier.Crisis, vm.Monitor.AlarmTier);
        Assert.Contains(vm.Physiology.Events, e => e.Text.StartsWith("Alarm: SpO2", StringComparison.Ordinal));
    }
}
