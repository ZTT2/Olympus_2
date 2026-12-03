using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>Prepare (D152): the scenario editor, saving, copying and deleting scenarios, and the saved drug and comorbidity library.</summary>
public class SimMedPrepareTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    private static T As<T>(string username, Func<T> act)
    {
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == username);
        try
        {
            return act();
        }
        finally
        {
            GlobalConfig.currentUser = previous;
            SimDrugs.UseCustom([]);
            Comorbidities.UseCustom([]);
        }
    }

    [Fact]
    public void The_editor_gives_back_every_built_in_scenario_unchanged()
    {
        foreach (var scenario in BuiltInScenarios.All)
        {
            var editor = new ScenarioEditor(scenario, 0, true);
            Assert.Equal(SimMedJson.Write(scenario), SimMedJson.Write(editor.Build()));
            Assert.False(editor.HasProblems);
        }
    }

    [Fact]
    public void Removing_or_moving_a_phase_keeps_the_triggers_pointing_at_the_right_phases()
    {
        var editor = new ScenarioEditor(BuiltInScenarios.MotorcycleCrash, 0, true);
        var names = editor.Phases.Select(p => p.Name).ToList();
        var last = editor.Phases[^1];

        editor.Phases[0].MoveDownCommand.Execute(null);
        var built = editor.Build();
        foreach (var (phase, i) in BuiltInScenarios.MotorcycleCrash.Phases.Select((p, i) => (p, i)))
        {
            var moved = built.Phases.Single(p => p.Name == phase.Name);
            Assert.Equal(phase.Triggers.Select(t => names[t.GoTo]), moved.Triggers.Select(t => built.Phases[t.GoTo].Name));
        }

        last.RemoveCommand.Execute(null);
        Assert.Empty(editor.Build().Problems());
        Assert.DoesNotContain(editor.Build().Phases.SelectMany(p => p.Triggers), t => t.GoTo >= editor.Phases.Count);
    }

    [Fact]
    public void A_new_scenario_is_edited_saved_and_started_as_a_linked_run()
    {
        using var db = TestDatabase.Create();
        As("Admin", () =>
        {
            using var vm = Console();
            vm.NewScenarioCommand.Execute(null);
            Assert.True(vm.IsEditorMode);
            var e = vm.Editor!;
            e.Name = "Sepsis in the elderly";
            e.Age = 82;
            e.Comorbidities.First(c => c.Kind == Comorbidity.Copd).IsOn = true;
            e.SuggestBaselineCommand.Execute(null);
            e.AddPhaseCommand.Execute(null);
            e.Phases[0].AddTriggerCommand.Execute(null);
            e.Phases[0].Triggers[0].Target = e.PhaseTargets[1];
            e.Phases[1].Name = "Septic shock";
            e.Phases[1].Systolic = 78;
            e.Phases[1].AddExpectedCommand.Execute(null);
            Assert.False(e.HasProblems, e.ProblemText);

            vm.SaveScenarioCommand.Execute(null);

            Assert.True(vm.IsViewerMode);
            Assert.Equal("Sepsis in the elderly", vm.SelectedScenarioItem!.Name);
            var saved = SimMedStore.Scenario(vm.SelectedScenarioItem.Saved!.Id)!.Scenario;
            Assert.Equal(82, saved.Patient.AgeYears);
            Assert.True(saved.Patient.Has(Comorbidity.Copd));
            Assert.True(saved.Baseline.SpO2 < PatientPresets.NormalAdult.Vitals.SpO2);
            Assert.Equal(78, saved.Phases[1].OnEntry.Vitals!.Systolic);
            Assert.Equal(1, saved.Phases[0].Triggers[0].GoTo);

            vm.StartScenarioCommand.Execute(null);
            vm.Monitor.Advance(1);
            vm.Tick();
            vm.SaveRunCommand.Execute(null);
            Assert.Equal(vm.SelectedScenarioItem.Saved!.Id, SimMedStore.Runs().Single().ScenarioId);
            return 0;
        });
    }

    [Fact]
    public void A_scenario_with_problems_is_not_saved()
    {
        using var db = TestDatabase.Create();
        As("Admin", () =>
        {
            using var vm = Console();
            vm.NewScenarioCommand.Execute(null);
            vm.Editor!.Name = " ";
            vm.SaveScenarioCommand.Execute(null);
            Assert.True(vm.IsEditorMode);
            Assert.Equal("The scenario needs a name.", vm.PrepareMessage);
            Assert.Empty(SimMedStore.Scenarios());
            return 0;
        });
    }

    [Fact]
    public void A_built_in_scenario_or_someone_elses_opens_as_a_copy_and_deleting_asks_first()
    {
        using var db = TestDatabase.Create();
        var nurse = new User { Username = "nurse", FirstName = "Nia", AccessLevel = AccessLevels.Client };
        UserManager.AddUser(nurse, "secret123");
        var staffId = As("Admin", () => SimMedStore.Save(new SavedScenario { Scenario = BuiltInScenarios.StrokeOnAnticoagulant with { Name = "Staff stroke" } }));

        As("nurse", () =>
        {
            using var vm = Console();
            vm.SelectedScenarioItem = vm.ScenarioItems.First(i => i.Saved is null);
            Assert.False(vm.CanEditSelected);
            vm.EditScenarioCommand.Execute(null);
            Assert.Equal(0, vm.Editor!.SavedId);
            Assert.StartsWith("Copy of ", vm.Editor.Name);
            vm.CancelEditCommand.Execute(null);

            vm.SelectedScenarioItem = vm.ScenarioItems.Single(i => i.Saved?.Id == staffId);
            Assert.False(vm.CanEditSelected);
            Assert.False(vm.CanDeleteSelected);
            vm.CopyScenarioCommand.Execute(null);
            vm.SaveScenarioCommand.Execute(null);
            var mine = vm.ScenarioItems.Single(i => i.Name == "Copy of Staff stroke");
            Assert.True(mine.CanEdit && mine.CanDelete);

            vm.SelectedScenarioItem = mine;
            vm.DeleteScenarioCommand.Execute(null);
            Assert.Contains("Click Delete again", vm.PrepareMessage);
            Assert.Contains(vm.ScenarioItems, i => i.Name == "Copy of Staff stroke");
            vm.DeleteScenarioCommand.Execute(null);
            Assert.DoesNotContain(vm.ScenarioItems, i => i.Name == "Copy of Staff stroke");
            return 0;
        });
    }

    [Fact]
    public void A_saved_drug_joins_the_drug_lists_and_a_saved_comorbidity_the_editor()
    {
        using var db = TestDatabase.Create();
        As("Admin", () =>
        {
            using var vm = Console();
            vm.OpenLibraryCommand.Execute(null);
            Assert.True(vm.IsLibraryMode);

            vm.NewDrugCommand.Execute(null);
            var d = vm.DrugEditor!;
            d.Name = "Esmolol";
            d.DrugClass = "Beta-blocker";
            d.HeartRate = -20;
            d.CanInfuse = true;
            d.ReferenceRate = 50;
            vm.SaveLibraryEntryCommand.Execute(null);

            Assert.Contains(vm.Drugs, x => x.Name == "Esmolol");
            Assert.Contains(vm.Pumps[0].Drugs, x => x.Name == "Esmolol");
            Assert.Contains(vm.LibraryRows, r => r.Name == "Esmolol");
            Assert.NotNull(vm.Physiology);
            Assert.Equal(-20, SimDrugs.Custom.Single().Effect.HeartRate);

            vm.NewComorbidityCommand.Execute(null);
            vm.ComorbidityEditor!.Name = "Frailty";
            vm.ComorbidityEditor.PressureFall = 1.5m;
            vm.SaveLibraryEntryCommand.Execute(null);
            vm.NewScenarioCommand.Execute(null);
            var chip = vm.Editor!.Comorbidities.Single(c => c.Name == "Frailty");
            chip.IsOn = true;
            Assert.Equal(1.5, vm.Editor.Patient().Modifiers.PressureFall, 3);

            // It can be switched on live too, under Assess › Comorbidities › Saved.
            var live = vm.ComorbidityGroups.Single(g => g.Name == ComorbidityChip.SavedGroup).Items.Single();
            live.IsOn = true;
            Assert.Contains(vm.Physiology.Patient.CustomComorbidities, c => c.Name == "Frailty");
            return 0;
        });
    }

    [Fact]
    public void A_drug_without_a_reference_dose_says_what_is_missing()
    {
        var editor = new DrugEditor(new SavedDrug { Drug = SimDrugs.Ketamine with { Key = "" } }, true) { ReferenceBolus = 0 };
        Assert.True(editor.HasProblem);
        Assert.Equal("Enter the reference dose.", editor.Problem);
    }
}
