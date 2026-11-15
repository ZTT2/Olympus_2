using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Simulation;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>The app-scoped simulation jobs (plan step 4.4) with gated fake runners: queueing, previews, cancel, progress, failure, the captured account.</summary>
public class SimulationJobsTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
    private static readonly User Cora = new() { UserId = 4, Username = "cora", FirstName = "Cora", AccessLevel = AccessLevels.Client };

    private static SimulationJobInfo? Job(long id) => SimulationJobs.Jobs.FirstOrDefault(j => j.Id == id);

    private static void Idle() => Assert.True(SimulationJobs.WaitForIdle(Patience), "the jobs did not finish");

    [Fact]
    public async Task One_acquisition_runs_at_a_time_and_the_next_waits_its_turn()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var first = NewStudy("First");
        var second = NewStudy("Second");

        var a = SimulationJobs.EnqueueAcquisition(first, Request());
        var b = SimulationJobs.EnqueueAcquisition(second, Request());
        Assert.True(await runner.StartedWithin());
        Assert.False(await runner.Started.WaitAsync(Quiet, TestContext.Current.CancellationToken), "the second acquisition started while the first ran");
        Assert.Equal(SimulationJobState.Running, Job(a)!.State);
        Assert.Equal(SimulationJobState.Queued, Job(b)!.State);
        Assert.Equal(1, Job(b)!.QueuePosition);
        // Both studies are Running from the moment they were queued, so their set-up can't change.
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(second.Id)!.State);
        Assert.Equal(2, SimulationJobs.ActiveAcquisitions);

        runner.Release.Release();
        Assert.True(await runner.StartedWithin());
        Assert.Null(Job(a));
        Assert.Equal(SimulationJobState.Running, Job(b)!.State);
        Assert.Equal(SimulatedStudyState.Complete, SimulationManager.Get(first.Id)!.State);

        runner.Release.Release();
        Idle();
        Assert.Equal(SimulatedStudyState.Complete, SimulationManager.Get(second.Id)!.State);
        Assert.Equal(2, runner.Calls);
    }

    [Fact]
    public async Task A_completed_acquisition_stores_its_rows_and_files_and_tells_the_user_with_an_Open_button()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Stored");
        var notices = new List<(string Title, string Message, Action? Open)>();
        Action<string, string, Action?> listen = (t, m, o) => { lock (notices) notices.Add((t, m, o)); };
        var completed = new List<SimulationJobInfo>();
        Action<SimulationJobInfo> done = i => { lock (completed) completed.Add(i); };
        UserNotices.InfoRaised += listen;
        SimulationJobs.Completed += done;
        try
        {
            var opened = 0;
            SimulationJobs.EnqueueAcquisition(study, Request(), () => opened++);
            runner.Release.Release();
            Idle();

            var stored = SimulationManager.Get(study.Id)!;
            Assert.Equal(SimulatedStudyState.Complete, stored.State);
            Assert.NotNull(stored.FingerprintJson);
            Assert.NotNull(stored.DurationSeconds);
            var store = SimulationStore.Default;
            var raw = Path.Combine(store.RawDataFolder(study.Uid), SimulationJobs.RawDataFileName);
            Assert.Equal(new FileInfo(raw).Length, stored.RawBytes);
            var reconstruction = Assert.Single(SimulationManager.Reconstructions(study.Id));
            Assert.True(reconstruction.IsDefault);
            Assert.Equal("FBP Standard", reconstruction.Name);
            Assert.Equal(1, reconstruction.FileCount);
            Assert.Single(Directory.GetFiles(store.ReconstructionFolder(reconstruction.Uid), "*.dcm"));
            Assert.False(Directory.Exists(Path.Combine(store.StagingRoot, study.Uid)));

            var notice = Assert.Single(notices);
            Assert.Equal(SimulationJobs.FinishedTitle, notice.Title);
            Assert.Contains("Stored", notice.Message);
            notice.Open!();
            Assert.Equal(1, opened);
            Assert.Equal(SimulationJobState.Completed, Assert.Single(completed).State);
        }
        finally
        {
            UserNotices.InfoRaised -= listen;
            SimulationJobs.Completed -= done;
        }
    }

    [Fact]
    public async Task A_preview_runs_beside_and_pauses_while_a_CPU_acquisition_runs_then_resumes()
    {
        using var db = TestDatabase.Create();
        var acquisitions = new GatedRunner(ComputeBackend.Cpu);
        var previews = new GatedRunner(ComputeBackend.Cpu);
        using var jobs = new JobsScope(acquisitions, previews);
        var study = NewStudy("Previewed");
        var other = NewStudy("Acquired");

        var preview = SimulationJobs.RequestPreview(study, Request());
        Assert.True(await previews.StartedWithin());
        var previewJob = Assert.Single(SimulationJobs.Jobs);
        Assert.Equal(SimulationJobState.Running, previewJob.State);

        SimulationJobs.EnqueueAcquisition(other, Request());
        Assert.True(await acquisitions.StartedWithin());
        // The running preview was stopped and waits; it keeps its place.
        Assert.True(SpinWait.SpinUntil(() => Job(previewJob.Id)?.State == SimulationJobState.Paused, Patience));
        Assert.False(preview.IsCompleted);
        Assert.False(await previews.Started.WaitAsync(Quiet, TestContext.Current.CancellationToken), "the preview ran during the CPU acquisition");

        acquisitions.Release.Release();
        Assert.True(await previews.StartedWithin());   // resumed after the acquisition
        previews.Release.Release();
        Assert.NotNull(await preview.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.Equal(2, previews.Calls);
        Idle();
    }

    [Fact]
    public async Task A_preview_keeps_running_beside_an_acquisition_on_the_GPU()
    {
        using var db = TestDatabase.Create();
        var acquisitions = new GatedRunner(ComputeBackend.Gpu);
        var previews = new GatedRunner(ComputeBackend.Cpu);
        using var jobs = new JobsScope(acquisitions, previews);

        SimulationJobs.EnqueueAcquisition(NewStudy("On the GPU"), Request());
        Assert.True(await acquisitions.StartedWithin());
        var preview = SimulationJobs.RequestPreview(NewStudy("Previewed"), Request());
        Assert.True(await previews.StartedWithin());
        previews.Release.Release();
        Assert.NotNull(await preview.WaitAsync(Patience, TestContext.Current.CancellationToken));
        Assert.Equal(1, previews.Calls);
        acquisitions.Release.Release();
        Idle();
    }

    [Fact]
    public async Task The_latest_preview_of_a_study_wins()
    {
        using var db = TestDatabase.Create();
        var previews = new GatedRunner();
        using var jobs = new JobsScope(previews: previews);
        var study = NewStudy("Previewed");

        var older = SimulationJobs.RequestPreview(study, Request());
        Assert.True(await previews.StartedWithin());
        var newer = SimulationJobs.RequestPreview(study, Request() with { MAs = 200 });

        Assert.Null(await older.WaitAsync(Patience, TestContext.Current.CancellationToken));   // replaced: no image
        Assert.True(await previews.StartedWithin());
        previews.Release.Release();
        var result = await newer.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Equal(200, result!.Fingerprint.MAs);
        Idle();
    }

    [Fact]
    public async Task Cancel_stores_nothing_and_returns_the_study_to_Draft()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var running = NewStudy("Running");
        var queued = NewStudy("Queued");
        var a = SimulationJobs.EnqueueAcquisition(running, Request());
        var b = SimulationJobs.EnqueueAcquisition(queued, Request());
        Assert.True(await runner.StartedWithin());

        Assert.True(SimulationJobs.Cancel(b));   // waiting: ends at once
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(queued.Id)!.State);
        Assert.True(SimulationJobs.Cancel(a));   // running: ends at its next check
        Idle();

        var store = SimulationStore.Default;
        foreach (var study in new[] { running, queued })
        {
            var stored = SimulationManager.Get(study.Id)!;
            Assert.Equal(SimulatedStudyState.Draft, stored.State);
            Assert.Null(stored.FingerprintJson);
            Assert.Empty(SimulationManager.Reconstructions(study.Id));
            Assert.True(store.RawDataNotOnThisComputer(study.Uid));
            Assert.False(Directory.Exists(Path.Combine(store.StagingRoot, study.Uid)));
            Assert.Contains(AuditTrail.For(SimulationManager.Entity, study.Id.ToString(CultureInfo.InvariantCulture)),
                e => e.Field == "State" && e.OldValue == "Running" && e.NewValue == "Draft");
        }

        Assert.False(SimulationJobs.Cancel(a));   // no longer active
        // A cancelled study can be acquired again.
        SimulationJobs.EnqueueAcquisition(running, Request());
        runner.Release.Release();
        Idle();
        Assert.Equal(SimulatedStudyState.Complete, SimulationManager.Get(running.Id)!.State);
    }

    [Fact]
    public async Task Progress_reaches_subscribers_at_most_ten_times_a_second()
    {
        using var db = TestDatabase.Create();
        long now = 0;
        const int Reports = 100, StepMs = 10;   // one second of reports, every 10 ms
        var inRun = 0;
        var changesInRun = 0;
        using var go = new ManualResetEventSlim();   // the reports start once Enqueue has told its own change
        var runner = new GatedRunner
        {
            DuringRun = progress =>
            {
                go.Wait(TestContext.Current.CancellationToken);
                Volatile.Write(ref inRun, 1);
                for (var i = 0; i < Reports; i++)
                {
                    progress!.Report(new PipelineProgress("primary", 1, 6, i / (double)Reports));
                    Interlocked.Add(ref now, StepMs);
                }
                Volatile.Write(ref inRun, 0);
            },
        };
        using var jobs = new JobsScope(acquisitions: runner, clockMs: () => Interlocked.Read(ref now));
        Action count = () => { if (Volatile.Read(ref inRun) == 1) Interlocked.Increment(ref changesInRun); };
        SimulationJobs.Changed += count;
        try
        {
            var id = SimulationJobs.EnqueueAcquisition(NewStudy("Progress"), Request());
            Assert.True(await runner.StartedWithin());
            go.Set();
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref now) >= Reports * StepMs, Patience));
            var info = Job(id)!;
            Assert.Equal("primary", info.Stage);
            Assert.InRange(info.Progress, 0.0, 1.0);
            runner.Release.Release();
            Idle();
        }
        finally
        {
            SimulationJobs.Changed -= count;
        }

        // 1 s of reports at 10 Hz: 10 notifications (the first report, then one per 100 ms).
        const int Expected = Reports * StepMs / SimulationJobs.ProgressIntervalMs;
        Assert.InRange(changesInRun, Expected - 1, Expected);
    }

    [Fact]
    public async Task A_failed_acquisition_marks_the_study_Failed_with_the_error_and_cleans_staging()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner { Throw = new InvalidOperationException("The detector is out of range.") };
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Broken");
        var failures = new List<(SimulationJobInfo Info, string Error)>();
        Action<SimulationJobInfo, string> failed = (i, e) => { lock (failures) failures.Add((i, e)); };
        var notices = new List<string>();
        Action<string, string, Action?> listen = (t, m, _) => { lock (notices) notices.Add(t + "|" + m); };
        SimulationJobs.Failed += failed;
        UserNotices.InfoRaised += listen;
        try
        {
            SimulationJobs.EnqueueAcquisition(study, Request(), () => { });
            Assert.True(await runner.StartedWithin());
            runner.Release.Release();
            Idle();
        }
        finally
        {
            SimulationJobs.Failed -= failed;
            UserNotices.InfoRaised -= listen;
        }

        var stored = SimulationManager.Get(study.Id)!;
        Assert.Equal(SimulatedStudyState.Failed, stored.State);
        Assert.Equal("The detector is out of range.", stored.Error);
        Assert.Empty(SimulationManager.Reconstructions(study.Id));
        Assert.False(Directory.Exists(Path.Combine(SimulationStore.Default.StagingRoot, study.Uid)));
        var failure = Assert.Single(failures);
        Assert.Equal(SimulationJobState.Failed, failure.Info.State);
        Assert.Equal("The detector is out of range.", failure.Error);
        Assert.Contains(notices, n => n.StartsWith(SimulationJobs.FailedTitle + "|", StringComparison.Ordinal) && n.Contains("out of range"));
    }

    [Fact]
    public async Task The_account_that_queued_the_job_makes_its_writes_even_when_another_signs_in()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var finished = NewStudy("Finished");
        var cancelled = NewStudy("Cancelled");
        GlobalConfig.currentUser = Pat;
        SimulationJobs.EnqueueAcquisition(finished, Request());
        var queued = SimulationJobs.EnqueueAcquisition(cancelled, Request());
        Assert.True(await runner.StartedWithin());

        // A client account can't write, so a job that used the signed-in account would fail now.
        GlobalConfig.currentUser = Cora;
        runner.Release.Release();
        Assert.True(await runner.StartedWithin());
        Assert.True(SimulationJobs.Cancel(queued));
        Idle();
        GlobalConfig.currentUser = null;

        Assert.Equal(SimulatedStudyState.Complete, SimulationManager.Get(finished.Id)!.State);
        Assert.Single(SimulationManager.Reconstructions(finished.Id));
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(cancelled.Id)!.State);
        var audit = AuditTrail.For(SimulationManager.Entity, cancelled.Id.ToString(CultureInfo.InvariantCulture));
        Assert.Contains(audit, e => e.NewValue == "Running" && e.UserName == "pat");
        Assert.Contains(audit, e => e.NewValue == "Draft" && e.UserName == "pat");
    }

    [Fact]
    public void A_client_account_cannot_queue_an_acquisition()
    {
        using var db = TestDatabase.Create();
        using var jobs = new JobsScope(acquisitions: new GatedRunner());
        var study = NewStudy("Not yours");
        GlobalConfig.currentUser = Cora;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => SimulationJobs.EnqueueAcquisition(study, Request()));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Empty(SimulationJobs.Jobs);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(study.Id)!.State);
    }
}
