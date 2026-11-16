using Avalonia.Headless.XUnit;
using Olympus.Simulation.Pipeline;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.6a with a gated fake runner: Acquire (free-space check first), the job strip (stage stepper, progress, time, Cancel), and
/// every state of plan §3.4 with its chip and Primary: Draft Acquire, Queued and Running none, Complete Export DICOM… (the default
/// reconstruction opens in the viewer), Failed Retry with Copy Details, a cancel back to Draft.
/// </summary>
public class StudyJobTests
{
    private static StudyScreenViewModel Open(int id, List<(string Title, string Message, bool Success)>? toasts = null) =>
        new(id, (t, m, s) => toasts?.Add((t, m, s)));

    [AvaloniaFact]
    public async Task Acquire_runs_the_job_strip_to_Complete_and_opens_the_reconstruction()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner
        {
            DuringRun = progress => progress?.Report(new PipelineProgress("scatter", 2, CtAcquisitionPipeline.StageNames.Count, 0.5)),
        };
        using var jobs = new JobsScope(acquisitions: runner);
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var study = Open(id);
        Assert.Equal("Acquire", study.PrimaryLabel);
        Assert.False(study.ShowsJobStrip);

        study.RunPrimaryCommand.Execute(null);
        await study.AcquireTask;
        Assert.Equal(SimulatedStudyState.Running, study.State);
        Assert.True(study.ShowsJobStrip);
        Assert.False(study.HasPrimary);   // Running: Cancel lives in the job strip
        Assert.True(study.IsSetupLocked);
        Assert.True(await runner.StartedWithin());
        await PumpUntil(() => study.StageSteps.Any(s => s is { Name: "Scatter", State: StageStepState.Running }), "the stepper did not reach Scatter");
        Assert.Equal(["Rasterise", "Primary", "Calibrate scatter correction"], study.StageSteps.Where(s => s.IsDone).Select(s => s.Name));
        Assert.StartsWith("Running", study.Chip.Label);
        Assert.Contains("Scatter", study.JobStageText);
        Assert.Contains("elapsed", study.JobTimeText);
        Assert.True(study.CancelJobCommand.CanExecute(null));

        runner.Release.Release();
        await PumpUntil(() => study.State == SimulatedStudyState.Complete, "the study did not complete");
        await study.ViewerTask;
        Assert.Equal("Export DICOM…", study.PrimaryLabel);
        Assert.False(study.ShowsJobStrip);
        Assert.False(study.ShowsPreviewPane);
        Assert.True(study.HasReconstructionFiles);
        Assert.True(study.Viewer.ActivePane.HasSeries);   // the default reconstruction is in the viewer
    }

    [AvaloniaFact]
    public async Task Cancel_stops_the_job_stores_nothing_and_the_study_is_a_Draft_again()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var study = Open(id);

        study.AcquireCommand.Execute(null);
        Assert.True(await runner.StartedWithin());
        await PumpUntil(() => study.Job is not null, "the job strip did not show the job");

        study.CancelJobCommand.Execute(null);
        await PumpUntil(() => study.State == SimulatedStudyState.Draft, "the study did not go back to Draft");
        Assert.Null(study.Job);
        Assert.Equal("Acquire", study.PrimaryLabel);
        Assert.True(study.Setup.IsEditable);
        Assert.Empty(SimulationManager.Reconstructions(id));
    }

    [AvaloniaFact]
    public async Task A_second_acquisition_waits_Queued_with_its_place_in_line()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        SimulationJobs.EnqueueAcquisition(JobFixtures.NewStudy("First"), JobFixtures.Request());
        Assert.True(await runner.StartedWithin());
        using var study = Open(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));

        study.AcquireCommand.Execute(null);
        await PumpUntil(() => study.IsQueued, "the study did not show Queued");
        Assert.Equal("Queued", study.Chip.Label);
        Assert.Equal("Queued: next in line", study.JobStageText);
        Assert.All(study.StageSteps, s => Assert.Equal(StageStepState.Pending, s.State));
    }

    [AvaloniaFact]
    public async Task A_failed_acquisition_shows_its_error_with_Copy_Details_and_Retry()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner { Throw = new InvalidOperationException("The scatter stage ran out of memory.") };
        using var jobs = new JobsScope(acquisitions: runner);
        using var study = Open(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        string? copied = null;
        study.CopyToClipboard = text =>
        {
            copied = text;
            return Task.CompletedTask;
        };

        study.AcquireCommand.Execute(null);
        runner.Release.Release();
        await PumpUntil(() => study.State == SimulatedStudyState.Failed, "the study did not fail");

        Assert.Equal("Retry", study.PrimaryLabel);
        Assert.True(study.HasMessage);
        Assert.Equal("Failed", study.Chip.Label);
        await study.CopyDetailsCommand.ExecuteAsync(null);
        Assert.Contains("The scatter stage ran out of memory.", copied);
        Assert.Contains("Recipe:", copied);
    }

    [AvaloniaFact]
    public void Short_free_space_says_so_and_queues_nothing()
    {
        using var db = TestDatabase.Create();
        var toasts = new List<(string Title, string Message, bool Success)>();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var study = Open(id, toasts);
        study.EnqueueAcquisition = (_, _, _) => throw new SimulationStorageException("There isn't enough free disk space for this simulation.");

        study.AcquireCommand.Execute(null);

        Assert.Contains(toasts, t => t.Message.Contains("enough free disk space") && !t.Success);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(id)!.State);
        Assert.Equal(SimulatedStudyState.Draft, study.State);
    }

    [AvaloniaFact]
    public void Retry_and_Acquire_Again_queue_from_Failed_and_Interrupted_with_the_stored_set_up()
    {
        using var db = TestDatabase.Create();
        foreach (var state in new[] { SimulatedStudyState.Failed, SimulatedStudyState.Interrupted })
        {
            using var study = Open(SimulationPageTests.StudyIn(state));
            CtAcquisitionRequest? queued = null;
            study.EnqueueAcquisition = (_, request, _) =>
            {
                queued = request;
                return 1;
            };
            study.RunPrimaryCommand.Execute(null);
            Assert.NotNull(queued);
            Assert.Equal(120, queued.Kv);
        }
    }

    [Fact]
    public void The_stepper_and_texts_follow_the_job()
    {
        var info = new SimulationJobInfo(1, "uid", "Study", SimulationJobKind.Acquisition, SimulationJobState.Running, "detector", 0.5, DateTime.UtcNow.AddSeconds(-30), null);
        var steps = StudyScreenViewModel.StepsFor(info.Stage, info.Progress);
        Assert.Equal(["Rasterise", "Primary", "Calibrate scatter correction", "Scatter", "Detector", "Noise", "Reconstruct"], steps.Select(s => s.Name));
        Assert.Equal(4, steps.Count(s => s.IsDone));
        Assert.True(steps[4].IsRunning);
        Assert.All(StudyScreenViewModel.StepsFor(SimulationJobs.ImagesStage, 0.95), s => Assert.True(s.IsDone));
        Assert.Equal("Saving the raw data and images", StudyScreenViewModel.StageText(info with { Stage = SimulationJobs.RawDataStage }));
        Assert.Equal("Queued: 3rd in line", StudyScreenViewModel.StageText(info with { State = SimulationJobState.Queued, QueuePosition = 3 }));
        // 30 s for half the job: about 30 s left.
        Assert.Equal("30 s elapsed · about 30 s left", StudyScreenViewModel.TimeText(info, null, info.StartedUtc!.Value.AddSeconds(30)));
    }

    [Fact]
    public void A_slow_kernel_calibration_is_its_own_step_before_Reconstruct_only_while_it_runs()
    {
        // the calibration reports in Reconstruct's slot (index 6 of 7): halfway through it the job is at (6 + 0.5) / 7 of the pipeline's share
        const double pipelineShare = 0.9;
        var steps = StudyScreenViewModel.StepsFor(CtAcquisitionPipeline.KernelCalibrationStage, (6 + 0.5) / 7 * pipelineShare);
        Assert.Equal(["Rasterise", "Primary", "Calibrate scatter correction", "Scatter", "Detector", "Noise", "Calibrate kernel", "Reconstruct"],
            steps.Select(s => s.Name));
        Assert.Equal(6, steps.Count(s => s.IsDone));
        Assert.True(steps[6].IsRunning);
        Assert.Equal(50, steps[6].Percent);
        Assert.Equal(StageStepState.Pending, steps[7].State);
        Assert.Equal("Calibrate kernel, stage 7 of 8", StageStepper.AnnouncementFor(steps));
        // the Pipeline's Reconstruct node runs meanwhile (not every node "waiting")
        var job = new PipelineJobView(SimulatedStudyState.Running, false, false, false, 0.84, steps, false);
        Assert.StartsWith("Running ", PipelineNode.StatusFor(PipelineStage.Reconstruct, PipelineNode.CreateAll()[(int)PipelineStage.Reconstruct].PipelineStages, job).Label);
        // once Reconstruct runs, the step is gone again
        Assert.DoesNotContain(StudyScreenViewModel.StepsFor("reconstruct", 0.85), s => s.Name == "Calibrate kernel");
    }
}
