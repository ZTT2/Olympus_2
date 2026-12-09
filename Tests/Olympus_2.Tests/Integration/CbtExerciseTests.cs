using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.SimMed;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.Integration;

/// <summary>CBT-10: an Exercise item links a Sim Rad study or a Sim Med scenario; Start Exercise opens it.</summary>
public class CbtExerciseTests
{
    [Fact]
    public void The_link_reads_its_target_and_the_row_words()
    {
        Assert.Equal((CbtExerciseTarget.SimRad, "1.2.3"), CbtExercise.Parse(CbtExercise.SimRad("1.2.3")));
        Assert.Equal((CbtExerciseTarget.SimMed, "Chest trauma"), CbtExercise.Parse("simmed: Chest trauma"));
        Assert.Null(CbtExercise.Parse("https://example.org"));
        Assert.Null(CbtExercise.Parse("simrad:"));
        Assert.Equal("Sim Med exercise", CbtExercise.Pill(CbtExercise.SimMed("X")));
        Assert.Equal("Sim Rad exercise", CbtExercise.Pill(CbtExercise.SimRad("1")));

        var row = new CbtItemViewModel(new CbtNode(1, CbtLibraries.Physics, null, CbtKinds.Exercise, "Find the strength", "Brief",
            Url: CbtExercise.SimRad("1.2.3")));
        Assert.True(row.IsExercise);
        Assert.Equal("Sim Rad exercise", row.KindPill);
        Assert.StartsWith("Start Exercise", row.TileAction);
    }

    [Fact]
    public void An_exercise_needs_a_target_and_keeps_it()
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() =>
            CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Exercise, "Run it", Url: "https://example.org")));

        var id = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Exercise, "Run it", "Brief",
            Url: CbtExercise.SimMed(BuiltInScenarios.MotorcycleCrash.Name)));
        Assert.Equal(CbtExercise.SimMed(BuiltInScenarios.MotorcycleCrash.Name), CbtLibrary.Get(id)!.Url);
    }

    [Fact]
    public void Study_choices_name_the_state_and_author()
    {
        var study = new SimulatedStudy { Uid = "1.2.3", Name = "ACR 464", State = SimulatedStudyState.Complete, CreatedBy = "Zack" };
        var choice = Assert.Single(CbtItemEditorViewModel.StudyChoicesOf([study, new SimulatedStudy { Uid = "" }]));
        Assert.Equal("1.2.3", choice.Key);
        Assert.Equal("ACR 464 (Complete, Zack)", choice.Label);
    }

    [Fact]
    public void Start_exercise_on_a_scenario_opens_Prepare_with_it_chosen()
    {
        using var db = TestDatabase.Create();
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));

        vm.ShowScenario(BuiltInScenarios.All[1].Name.ToUpperInvariant());
        Assert.Equal(SimMedWorkspace.Prepare, vm.Workspace);
        Assert.Same(BuiltInScenarios.All[1], vm.SelectedScenario);

        vm.ShowScenario("No such scenario");
        Assert.Contains("not on this computer", vm.PrepareMessage);
        Assert.Same(BuiltInScenarios.All[1], vm.SelectedScenario);
    }
}
