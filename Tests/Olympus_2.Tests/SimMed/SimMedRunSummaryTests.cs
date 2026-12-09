using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.SimMed;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>SMD-09: End and Save Run opens the run's summary in a side sheet; a missed expectation links a CBT section, shown in Review.</summary>
public class SimMedRunSummaryTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public void End_and_save_opens_the_summary_and_a_linked_reading_shows_in_review()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var section = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Section, "Trauma"));
            using var vm = Console();
            vm.SelectedScenario = BuiltInScenarios.MotorcycleCrash;
            vm.RunPrimaryCommand.Execute(null);
            vm.RunPrimaryCommand.Execute(null);   // End and Save Run

            Assert.True(vm.SummarySheet.IsOpen);
            var summary = vm.SummarySheet.Editor!;
            Assert.Equal(vm.LastSavedRunId, summary.Run.Id);
            Assert.EndsWith(" met", summary.MetText);
            Assert.Contains(summary.Rows, r => r.Result.State is ExpectationState.Missed or ExpectationState.Due or ExpectationState.Met or ExpectationState.Late);

            if (summary.Rows.FirstOrDefault(r => r.CanLink) is { } missed)
            {
                missed.Reading = missed.Choices.Single(c => c.Id == section);
                Assert.Equal(section, Assert.Single(SimRunReadings.Of(summary.Run.Id)).NodeId);
                vm.CloseRunSummaryCommand.Execute(null);
                Assert.False(vm.SummarySheet.IsOpen);
                Assert.Contains(vm.ReviewReadings, l => l.Contains("Trauma"));
            }
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    [Fact]
    public void A_reading_is_replaced_removed_cleared_with_its_CBT_item_and_deleted_with_its_run()
    {
        using var db = TestDatabase.Create();
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var first = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Section, "Airway"));
            var second = CbtLibrary.Add(new CbtNode(0, CbtLibraries.Medical, null, CbtKinds.Section, "Breathing"));
            var run = SimMedStore.Save(new SimRunRecord { ScenarioName = "Test", StartedAt = DateTime.UtcNow, EndedAt = DateTime.UtcNow });

            SimRunReadings.Set(run, "intubate", first);
            SimRunReadings.Set(run, "intubate", second);
            Assert.Equal("Breathing", Assert.Single(SimRunReadings.Of(run)).Title);
            Assert.Contains(SimRunReadings.Sections(), s => s.Path == "Medical › Airway");

            CbtLibrary.Delete(second);
            var orphan = Assert.Single(SimRunReadings.Of(run));
            Assert.Null(orphan.NodeId);
            Assert.Equal("For Intubate: the CBT item was deleted", SimMedViewModel.ReadingLine(orphan, "Intubate"));

            SimRunReadings.Set(run, "intubate", null);
            Assert.Empty(SimRunReadings.Of(run));

            SimRunReadings.Set(run, "intubate", first);
            SimMedStore.DeleteRun(run);
            Assert.Empty(SimRunReadings.Of(run));
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }
}
