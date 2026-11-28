using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// A16-11: whatever goes wrong while the staged files move into place after the rows committed, the rows are undone with the files,
/// so no Complete study or reconstruction row is left whose files were discarded.
/// </summary>
public class SimulationJobsPublishFailureTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static void Idle() => Assert.True(SimulationJobs.WaitForIdle(Patience), "the jobs did not finish");

    private static void RefuseStagedMoves()
    {
        var staging = SimulationStore.Default.StagingRoot;
        SimulationStore.BeforeMoveForTests = (source, _) =>
        {
            if (source.StartsWith(staging, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("An unexpected failure.");
        };
    }

    [Fact]
    public void An_unexpected_failure_moving_the_files_of_an_acquisition_does_not_leave_a_Complete_study()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Unexpected publish failure");
        RefuseStagedMoves();
        try
        {
            SimulationJobs.EnqueueAcquisition(study, Request());
            runner.Release.Release();
            Idle();
        }
        finally
        {
            SimulationStore.BeforeMoveForTests = null;
        }

        var stored = SimulationManager.Get(study.Id)!;
        Assert.NotEqual(SimulatedStudyState.Complete, stored.State);
        Assert.Empty(SimulationManager.Reconstructions(study.Id));
    }

    [Fact]
    public void An_unexpected_failure_moving_the_files_of_a_reconstruction_leaves_no_row_without_files()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        GlobalConfig.currentUser = Pat;
        var study = NewStudy("Unexpected reconstruction failure");
        var request = Request();
        SimulationJobs.EnqueueAcquisition(study, request);
        runner.Release.Release();
        Idle();
        var stored = SimulationManager.Get(study.Id)!;
        Assert.Equal(SimulatedStudyState.Complete, stored.State);

        RefuseStagedMoves();
        try
        {
            var settings = ReconstructionSettings.From(SimulationRequestMapper.Settings(stored), request.Recipe);
            SimulationJobs.EnqueueReconstruction(stored, request, new ReconstructionJobSpec("Bone again", settings));
            runner.Release.Release();
            Idle();
        }
        finally
        {
            SimulationStore.BeforeMoveForTests = null;
        }

        Assert.Single(SimulationManager.Reconstructions(study.Id));
    }
}
