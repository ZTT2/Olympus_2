using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Find Fault dropdown (B4.09): it runs on Refresh, lists the rules' candidates and writes only when asked.</summary>
public class FaultFinderViewModelTests
{
    private static TestResult Fail(string id, string name, double value, double min, double max) =>
        new() { TestId = id, TestName = name, Status = TestStatus.Fail, ResultValue = value, LimitMin = min, LimitMax = max };

    private static TestResult Pass(string id, string name, double value, double min, double max) =>
        new() { TestId = id, TestName = name, Status = TestStatus.Pass, ResultValue = value, LimitMin = min, LimitMax = max };

    [Fact]
    public void Nothing_runs_until_Refresh_and_a_clean_session_explains_itself()
    {
        var vm = new FaultFinderViewModel(() => [Pass("hvl", "HVL", 3.2, 2.5, 4.0)], Modalities.XRayRoom, _ => { }, (_, _) => { });
        Assert.Empty(vm.Candidates);
        vm.Refresh();
        Assert.Empty(vm.Candidates);
        Assert.True(vm.IsEmpty);
        Assert.Contains("nothing to trace", vm.EmptyText);
    }

    [Fact]
    public void Candidates_come_with_a_next_measurement_and_can_be_added_to_the_session_or_the_failed_tests()
    {
        string? session = null;
        IReadOnlyList<string>? ids = null;
        string? testText = null;
        var vm = new FaultFinderViewModel(
            () => [Fail("kvpAccuracy", "kVp Accuracy", -7.4, -5, 5), Fail("hvl", "Half-Value Layer (HVL)", 1.9, 2.5, 4.0)],
            Modalities.XRayRoom, t => session = t, (i, t) => (ids, testText) = (i, t));
        vm.Refresh();
        Assert.True(vm.HasCandidates);
        Assert.Contains("Generator kV", vm.Candidates[0].Fault);
        Assert.True(vm.HasNext);

        vm.Candidates[0].AddToSessionNotesCommand.Execute(null);
        Assert.StartsWith("Fault-finder (", session);
        Assert.True(vm.HasMessage);

        vm.Candidates[0].AddToTestNotesCommand.Execute(null);
        Assert.Equal(new[] { "kvpAccuracy", "hvl" }, ids!.OrderByDescending(i => i));
        Assert.Equal(session, testText);
    }

    [Fact]
    public void A_unit_of_another_modality_group_gets_that_groups_rules()
    {
        var vm = new FaultFinderViewModel(() => [Fail("tableTravel", "Table Travel Accuracy", 4, -1, 1)], Modalities.CT, _ => { }, (_, _) => { });
        vm.Refresh();
        Assert.Contains("Table encoder", vm.Candidates.Single().Fault);
        var xray = new FaultFinderViewModel(() => [Fail("tableTravel", "Table Travel Accuracy", 4, -1, 1)], Modalities.XRayRoom, _ => { }, (_, _) => { });
        xray.Refresh();
        Assert.Empty(xray.Candidates);
        Assert.Contains("No fault rule fits", xray.EmptyText);
    }
}
