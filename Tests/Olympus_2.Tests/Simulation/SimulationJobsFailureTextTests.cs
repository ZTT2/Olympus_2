using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// WP-74: a failed job's text reaches the screen (the Failed event, the notice, the study's error) through the same rule as every
/// screen (<see cref="Olympus_2.ViewModels.UserMessages.For"/>): framework text and file paths stay in the log.
/// </summary>
public class SimulationJobsFailureTextTests
{
    private const string SecretPath = @"C:\Users\someone\AppData\Olympus\Simulation\.staging";

    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static void Idle() => Assert.True(SimulationJobs.WaitForIdle(Patience), "the jobs did not finish");

    private static List<string> Run(Action run)
    {
        var failures = new List<string>();
        Action<SimulationJobInfo, string> failed = (_, e) => { lock (failures) failures.Add(e); };
        SimulationJobs.Failed += failed;
        try
        {
            run();
            Idle();
        }
        finally
        {
            SimulationJobs.Failed -= failed;
        }
        return failures;
    }

    private static void RefuseStagedMovesWithAPath()
    {
        var staging = SimulationStore.Default.StagingRoot;
        SimulationStore.BeforeMoveForTests = (source, _) =>
        {
            if (source.StartsWith(staging, StringComparison.OrdinalIgnoreCase)) throw new IOException($"The process cannot access '{SecretPath}'.");
        };
    }

    [Fact]
    public void A_framework_failure_of_a_run_shows_the_standard_message()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner { Throw = new IndexOutOfRangeException("Index was outside the bounds of the array.") };
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Framework failure");

        var failures = Run(() =>
        {
            SimulationJobs.EnqueueAcquisition(study, Request());
            runner.Release.Release();
        });

        Assert.Equal(SimulationJobs.UnexpectedFailureMessage, Assert.Single(failures));
        Assert.Equal(SimulationJobs.UnexpectedFailureMessage, SimulationManager.Get(study.Id)!.Error);
    }

    [Fact]
    public void A_disk_error_moving_an_acquisitions_images_shows_a_plain_sentence_without_the_path()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Disk error");
        RefuseStagedMovesWithAPath();
        List<string> failures;
        try
        {
            failures = Run(() =>
            {
                SimulationJobs.EnqueueAcquisition(study, Request());
                runner.Release.Release();
            });
        }
        finally
        {
            SimulationStore.BeforeMoveForTests = null;
        }

        Assert.Equal(SimulationJobs.ImagesNotMovedMessage, Assert.Single(failures));
        Assert.DoesNotContain(SecretPath, SimulationManager.Get(study.Id)!.Error ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_disk_error_moving_a_reconstructions_images_shows_a_plain_sentence_without_the_path()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        GlobalConfig.currentUser = Pat;
        var study = NewStudy("Reconstruction disk error");
        var request = Request();
        SimulationJobs.EnqueueAcquisition(study, request);
        runner.Release.Release();
        Idle();
        var stored = SimulationManager.Get(study.Id)!;
        Assert.Equal(SimulatedStudyState.Complete, stored.State);

        RefuseStagedMovesWithAPath();
        List<string> failures;
        try
        {
            var settings = ReconstructionSettings.From(SimulationRequestMapper.Settings(stored), request.Recipe);
            failures = Run(() =>
            {
                SimulationJobs.EnqueueReconstruction(stored, request, new ReconstructionJobSpec("Bone again", settings));
                runner.Release.Release();
            });
        }
        finally
        {
            SimulationStore.BeforeMoveForTests = null;
        }

        Assert.Equal(SimulationJobs.ReconstructionImagesNotMovedMessage, Assert.Single(failures));
    }
}
