using Olympus_2.Models.SimMed;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>SMD-07: Prepare's scenario list has a filter bar (search, Built-in, Mine) and row-end actions.</summary>
public class SimMedScenarioListTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public void Keeps_matches_words_and_the_Built_in_and_Mine_chips()
    {
        var builtIn = new ScenarioItem(BuiltInScenarios.MotorcycleCrash, null, false, false);
        var mine = new ScenarioItem(BuiltInScenarios.StrokeOnAnticoagulant, new SavedScenario { OwnerUserId = 7 }, true, true);

        Assert.True(SimMedViewModel.Keeps(builtIn, [], false, false, 7));
        Assert.True(SimMedViewModel.Keeps(builtIn, [], true, false, 7));
        Assert.False(SimMedViewModel.Keeps(mine, [], true, false, 7));
        Assert.True(SimMedViewModel.Keeps(mine, [], false, true, 7));
        Assert.False(SimMedViewModel.Keeps(mine, [], false, true, 8));
        Assert.True(SimMedViewModel.Keeps(mine, [], true, true, 7));
        Assert.False(SimMedViewModel.Keeps(builtIn, ["no-such-word"], false, false, 7));
    }

    [Fact]
    public void The_filter_narrows_the_shown_list_and_a_row_action_chooses_its_row()
    {
        using var db = TestDatabase.Create();
        using var vm = Console();
        Assert.Equal(vm.ScenarioItems.Count, vm.ShownScenarios.Count);

        vm.ScenarioFilters.SearchText = BuiltInScenarios.StrokeOnAnticoagulant.Name;
        vm.ScenarioFilters.CommitSearch();
        var shown = Assert.Single(vm.ShownScenarios);
        Assert.Same(BuiltInScenarios.StrokeOnAnticoagulant, shown.Scenario);

        vm.EditScenarioRowCommand.Execute(shown);          // built in: edits a copy
        Assert.Same(shown, vm.SelectedScenarioItem);
        Assert.Equal(PrepareMode.Editor, vm.PrepareMode);
    }
}
