using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Limit Replay (B4.07) and Time Machine (B4.12) dialogs' view models.</summary>
public class ResultsOverTimeViewModelTests
{
    [Fact]
    public async Task Limit_replay_picks_a_suite_version_or_a_requirement_set_and_replays()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (_, unit) = db.AddSiteAndUnit("Cedar Ridge", "SN-3");
        TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 1));
        var suite = SuiteManager.GetSuiteByModality(unit.Modality)!;

        var vm = new LimitReplayViewModel(null, suite.Id);

        Assert.Equal(suite.Id, vm.SelectedSuite!.Suite.Id);
        Assert.NotNull(vm.SelectedVersion);
        Assert.True(vm.ReplayCommand.CanExecute(null));
        Assert.False(vm.ExportCsvCommand.CanExecute(null));

        await vm.ReplayCommand.ExecuteAsync(null);

        Assert.True(vm.HasResult);
        Assert.False(string.IsNullOrEmpty(vm.Summary));
        var list = vm.Snapshot()!;
        Assert.Equal(LimitReplayViewModel.Headers, list.Headers);
        Assert.Contains(list.Filters, f => f.StartsWith("Read-only", StringComparison.Ordinal));

        // Switching the source clears the result until Replay runs again.
        vm.UsesRequirementSet = true;
        Assert.False(vm.HasResult);
        Assert.Equal(vm.Sets.Count == 0, vm.HasNoSets);
    }

    [Fact]
    public async Task Time_machine_reads_the_record_for_the_picked_day()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Cedar Ridge", "SN-4");
        var days = new List<DateTime>();
        var vm = new TimeMachineViewModel(null, "CT", day =>
        {
            days.Add(day);
            return TimeMachineData.Unit(unit.id!.Value, day);
        }, DateTime.Today);
        await vm.LoadAsync();

        Assert.True(vm.HasRecord);
        Assert.StartsWith("As it stood at the end of", vm.Banner);
        Assert.NotEmpty(vm.Sections);

        vm.AsOf = DateTime.Today.AddDays(30);
        await vm.LoadAsync();
        Assert.Equal(DateTime.Today, days[^1]);
    }
}
