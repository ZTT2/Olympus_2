using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The app-scoped simulation jobs (glossary: Simulation job). Pages are disposed when they are left, so jobs live here and
/// outlive them.
/// <list type="bullet">
/// <item><b>Acquisitions</b> run one at a time, the rest wait in order (FIFO). Enqueueing marks the study Running at once
/// (audited as Acquire), so a queued study's set-up can no longer change; see <c>SimulationJobs.Acquisition.cs</c> for the run.</item>
/// <item><b>Previews</b> run alongside on the CPU, one at a time; a new Preview of the same study replaces the one before
/// (latest wins). While an acquisition runs on the CPU a Preview is paused: a running one is stopped and resumes after the
/// acquisition, reusing the stages it finished from its own in-memory stage cache (a Preview never writes the disk).</item>
/// <item>An acquisition uses the stage cache on disk (<see cref="DiskStageCache"/>), holding what it reads and writes there
/// until it ends so the cache's cap never evicts it.</item>
/// <item>Each job keeps the signed-in account and the simulation store of the moment it was made, and every write of the
/// job is made for that account, whoever is signed in later. Its notice has the Open button only while that account is
/// still signed in (<see cref="NoticeFor"/>).</item>
/// </list>
/// Jobs run on the thread pool and write their rows from there (architecture §6.8). <see cref="Changed"/>,
/// <see cref="Completed"/> and <see cref="Failed"/> are raised on a worker thread (the job's, or the caller's), never under
/// the jobs' lock; progress is coalesced to at most <see cref="ProgressIntervalMs"/> per job. Subscribers must Post to the
/// UI thread, never Invoke (a blocking Invoke can deadlock with a UI-thread wait for the jobs).
/// </summary>
public static partial class SimulationJobs
{
    /// <summary>Progress reaches subscribers at most every 100 ms (10 Hz) per job (plan step 4.4).</summary>
    public const int ProgressIntervalMs = 100;

    private static readonly Lock Gate = new();

    /// <summary>Queued, running and paused jobs, oldest first.</summary>
    private static readonly List<Job> Active = [];

    private static readonly List<Task> Tasks = [];
    private static long _lastId;

    private static Func<SimulationStore, ISimulationRunner> _acquisitionRunner = DefaultAcquisitionRunner;
    private static Func<SimulationStore, ISimulationRunner> _previewRunner = DefaultPreviewRunner;
    private static Func<long> _clockMs = () => Environment.TickCount64;

    /// <summary>
    /// A job was added, started, paused, progressed (coalesced) or ended. Raised on a worker thread; subscribers must Post to
    /// the UI thread, never Invoke.
    /// </summary>
    public static event Action? Changed;

    /// <summary>
    /// A job finished (an acquisition stored its study, a preview delivered its image). Raised on a worker thread;
    /// subscribers must Post to the UI thread, never Invoke.
    /// </summary>
    public static event Action<SimulationJobInfo>? Completed;

    /// <summary>
    /// A job stopped with an error (the text, as stored in the study's Error for an acquisition). Raised on a worker thread;
    /// subscribers must Post to the UI thread, never Invoke.
    /// </summary>
    public static event Action<SimulationJobInfo, string>? Failed;

    /// <summary>Snapshot of the queued, running and paused jobs, oldest first.</summary>
    public static IReadOnlyList<SimulationJobInfo> Jobs
    {
        get
        {
            lock (Gate) return Active.Select(InfoLocked).ToList();
        }
    }

    /// <summary>Acquisitions and reconstructions queued or running that have not been asked to cancel (what sign-out and Exit ask about).</summary>
    public static int ActiveAcquisitions
    {
        get
        {
            lock (Gate) return Active.Count(j => IsHeavy(j.Kind) && !j.CancelRequested);
        }
    }

    /// <summary>
    /// Acquire: checks the free disk space, marks <paramref name="study"/> Running for the signed-in account and queues its
    /// acquisition. <paramref name="open"/> is the Open button of the notice raised when it completes or fails (the caller
    /// navigates). Returns the job's id.
    /// </summary>
    /// <exception cref="SimulationStorageException">Not enough free disk space.</exception>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or not Draft, Failed or Interrupted.</exception>
    public static long EnqueueAcquisition(SimulatedStudy study, CtAcquisitionRequest request, Action? open = null) =>
        EnqueueAcquisition(study, request, open, again: false);

    /// <summary>
    /// Acquire Again of a Complete study whose raw data or reconstruction files are not on this computer: as
    /// <see cref="EnqueueAcquisition(SimulatedStudy, CtAcquisitionRequest, Action?)"/>, but from Complete (the same set-up and seed, so a
    /// statistically equivalent result); the study's existing reconstruction rows stay and the new one becomes the default.
    /// </summary>
    /// <exception cref="InvalidOperationException">The study is gone or not Complete.</exception>
    public static long EnqueueAcquireAgain(SimulatedStudy study, CtAcquisitionRequest request, Action? open = null) =>
        EnqueueAcquisition(study, request, open, again: true);

    private static long EnqueueAcquisition(SimulatedStudy study, CtAcquisitionRequest request, Action? open, bool again)
    {
        ArgumentNullException.ThrowIfNull(study);
        ArgumentNullException.ThrowIfNull(request);
        var by = GlobalConfig.currentUser;
        var store = SimulationStore.Default;
        store.EnsureFreeSpace(EstimatedBytes(request));
        var runner = _acquisitionRunner(store);
        StudyCompletion? before = null;
        try
        {
            if (again) before = SimulationManager.AcquireAgain(study.Id, by);
            else SimulationManager.Acquire(study.Id, by);
        }
        catch
        {
            (runner as IDisposable)?.Dispose();
            throw;
        }

        var job = new Job(Interlocked.Increment(ref _lastId), SimulationJobKind.Acquisition, study, request, by, store, runner, open)
        {
            Before = before, EstimateSeconds = EstimateFor(request),
        };
        lock (Gate)
        {
            Active.Add(job);
            PumpLocked();
        }

        RaiseChanged();
        return job.Id;
    }

    /// <summary>
    /// Preview Image: runs <paramref name="request"/> (a Preview recipe) for <paramref name="study"/> on the CPU and returns
    /// the result, or null when a newer Preview of the same study replaced it or it was cancelled. Nothing is stored.
    /// </summary>
    public static Task<CtAcquisitionResult?> RequestPreview(SimulatedStudy study, CtAcquisitionRequest request)
    {
        ArgumentNullException.ThrowIfNull(study);
        ArgumentNullException.ThrowIfNull(request);
        var store = SimulationStore.Default;
        var job = new Job(Interlocked.Increment(ref _lastId), SimulationJobKind.Preview, study, request, GlobalConfig.currentUser, store,
            _previewRunner(store), null);
        List<Job> dropped;
        lock (Gate)
        {
            dropped = Active.Where(j => j.Kind == SimulationJobKind.Preview && j.StudyUid == job.StudyUid).ToList();
            dropped = dropped.Where(CancelLocked).ToList();
            Active.Add(job);
            PumpLocked();
        }

        foreach (var old in dropped) EndWaiting(old);
        RaiseChanged();
        return job.PreviewResult.Task;
    }

    /// <summary>Cancels a job: a waiting one ends now, a running one at its next check (nothing is stored). False when it is not active.</summary>
    public static bool Cancel(long jobId)
    {
        Job? job;
        bool waiting;
        lock (Gate)
        {
            job = Active.FirstOrDefault(j => j.Id == jobId);
            if (job is null || job.CancelRequested) return false;
            waiting = CancelLocked(job);
            PumpLocked();
        }

        if (waiting) EndWaiting(job);
        RaiseChanged();
        return true;
    }

    /// <summary>Cancels every job (no wait).</summary>
    public static void CancelAll()
    {
        List<Job> waiting;
        lock (Gate)
        {
            waiting = Active.Where(j => !j.CancelRequested).ToList().Where(CancelLocked).ToList();
        }

        foreach (var job in waiting) EndWaiting(job);
        if (waiting.Count > 0) RaiseChanged();
    }

    /// <summary>Waits until no job is active or running; false when <paramref name="timeout"/> passed first.</summary>
    public static bool WaitForIdle(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            Task[] tasks;
            lock (Gate)
            {
                Tasks.RemoveAll(t => t.IsCompleted);
                if (Active.Count == 0 && Tasks.Count == 0) return true;
                tasks = Tasks.ToArray();
            }

            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) return false;
            if (tasks.Length == 0) Thread.Sleep(IdlePollMs);
            else Task.WaitAny(tasks, left);
        }
    }

    /// <summary>Polling step of <see cref="WaitForIdle"/> while jobs exist but none has a task yet, ms.</summary>
    private const int IdlePollMs = 10;

    // ------------------------------------------------------------------ scheduling (under Gate)

    /// <summary>
    /// Starts what may run: the next acquisition or reconstruction (one queue, one at a time, so a study's staging folder is only ever
    /// used by one job) when none runs, then a Preview unless that job uses the CPU.
    /// </summary>
    private static void PumpLocked()
    {
        var acquisition = Active.FirstOrDefault(j => IsHeavy(j.Kind) && j.State == SimulationJobState.Running);
        if (acquisition is null && Active.FirstOrDefault(j => IsHeavy(j.Kind) && j.State == SimulationJobState.Queued) is { } next)
        {
            StartLocked(next);
            acquisition = next;
        }

        var cpuBusy = acquisition is not null && acquisition.Runner.Backend == ComputeBackend.Cpu;
        // Two light lanes, each one job at a time: Preview Image, and the background work (reference images, dose tables), so a dose
        // table of a few minutes never holds up a Preview. Both pause while an acquisition or reconstruction uses the CPU.
        PumpLaneLocked(j => j.Kind == SimulationJobKind.Preview, cpuBusy);
        PumpLaneLocked(j => IsBackground(j.Kind), cpuBusy);
    }

    /// <summary>Starts the next waiting job of a light lane, or pauses the lane's jobs while the CPU is busy.</summary>
    private static void PumpLaneLocked(Func<Job, bool> inLane, bool cpuBusy)
    {
        var waiting = Active.Where(j => inLane(j) && j.State is SimulationJobState.Queued or SimulationJobState.Paused).ToList();
        if (Active.FirstOrDefault(j => inLane(j) && j.State == SimulationJobState.Running) is { } running)
        {
            if (cpuBusy && !running.PauseRequested && !running.CancelRequested)
            {
                running.PauseRequested = true;
                running.Cancellation.Cancel();
            }

            return;
        }

        if (cpuBusy)
        {
            foreach (var job in waiting) job.State = SimulationJobState.Paused;
            return;
        }

        if (waiting.FirstOrDefault() is { } first) StartLocked(first);
    }

    private static void StartLocked(Job job)
    {
        job.State = SimulationJobState.Running;
        job.StartedUtc ??= DateTime.UtcNow;
        var token = job.Cancellation.Token;
        Tasks.Add(Task.Run(() => RunAsync(job, token)));
    }

    /// <summary>Marks <paramref name="job"/> cancelled; true when it was waiting and so left the list now (the caller ends it outside the lock).</summary>
    private static bool CancelLocked(Job job)
    {
        job.CancelRequested = true;
        job.Cancellation.Cancel();
        if (job.State == SimulationJobState.Running) return false;
        job.State = SimulationJobState.Cancelled;
        Active.Remove(job);
        return true;
    }

    /// <summary>
    /// A job cancelled before it ran: a queued acquisition's study goes back to Draft (an Acquire Again's to Complete, as it was), a preview
    /// delivers nothing.
    /// </summary>
    private static void EndWaiting(Job job)
    {
        if (job.Kind == SimulationJobKind.Acquisition) EndStoringNothing(job);
        job.ReleaseRunner();
        job.PreviewResult.TrySetResult(null);
        job.WorkResult.TrySetResult(null);
    }

    private static SimulationJobInfo InfoLocked(Job job)
    {
        int? position = null;
        if (job.State is SimulationJobState.Queued or SimulationJobState.Paused)
            // the place in its lane: background work (reference images and dose tables) shares one lane, other kinds their own
            position = Active.Where(j => (IsBackground(job.Kind) ? IsBackground(j.Kind) : j.Kind == job.Kind) && j.State is SimulationJobState.Queued or SimulationJobState.Paused)
                .ToList().IndexOf(job) + 1;
        return new SimulationJobInfo(job.Id, job.StudyUid, job.StudyName, job.Kind, job.State, job.Stage, job.Progress, job.StartedUtc,
            position is > 0 ? position : null, job.Reconstruction?.Name, job.Loop, job.Loops)
        {
            Device = job.State == SimulationJobState.Running && job.Stage is not null ? job.Backend : null,
            EstimateSeconds = job.EstimateSeconds,
        };
    }

    // ------------------------------------------------------------------ running

    private static async Task RunAsync(Job job, CancellationToken token)
    {
        Outcome outcome;
        try
        {
            outcome = job.Kind switch
            {
                SimulationJobKind.Acquisition => await RunAcquisitionAsync(job, token).ConfigureAwait(false),
                SimulationJobKind.Reconstruction => await RunReconstructionAsync(job, token).ConfigureAwait(false),
                SimulationJobKind.ReferenceImage or SimulationJobKind.DoseTable => RunWork(job, token),
                _ => RunPreview(job, token),
            };
        }
        catch (Exception e)
        {
            // The run methods turn every failure into an outcome; this is the last guard of the jobs' bookkeeping.
            LogService.Error($"Simulation job {job.Id} stopped unexpectedly", e);
            outcome = Outcome.Fail(e);
        }

        Finish(job, outcome);
    }

    private static Outcome RunPreview(Job job, CancellationToken token)
    {
        try
        {
            return Outcome.Done(job.Runner.Run(job.Request, job.PipelineProgress(1.0), token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Outcome.Cancel;
        }
        catch (Exception e)
        {
            LogService.Warn($"Preview Image of study {job.StudyUid} failed", e);
            return Outcome.Fail(e);
        }
    }

    private static void Finish(Job job, Outcome outcome)
    {
        SimulationJobInfo info;
        var paused = false;
        lock (Gate)
        {
            if (outcome.State == SimulationJobState.Cancelled && job.PauseRequested && !job.CancelRequested)
            {
                // A preview stopped for a CPU acquisition: it waits and resumes from the stage cache.
                job.State = SimulationJobState.Paused;
                job.PauseRequested = false;
                job.ResetCancellation();
                paused = true;
            }
            else
            {
                job.State = outcome.State;
                Active.Remove(job);
            }

            PumpLocked();
            info = InfoLocked(job);
        }

        RaiseChanged();
        if (paused) return;
        job.ReleaseRunner();
        switch (outcome.State)
        {
            case SimulationJobState.Completed:
                job.PreviewResult.TrySetResult(outcome.Result);
                job.WorkResult.TrySetResult(outcome.Value);
                Raise(() => Completed?.Invoke(info));
                if (job.Kind == SimulationJobKind.Acquisition)
                    Notify(job, FinishedTitle, string.Format(CultureInfo.CurrentCulture, FinishedMessage, job.StudyName));
                else if (job.Kind == SimulationJobKind.Reconstruction)
                    Notify(job, ReconstructedTitle, string.Format(CultureInfo.CurrentCulture, ReconstructedMessage, job.StudyName, job.Reconstruction?.Name));
                break;
            case SimulationJobState.Failed:
                // Only a preview's caller awaits the result; an acquisition's failure is told by the event and the notice.
                if (job.Kind == SimulationJobKind.Preview) job.PreviewResult.TrySetException(FailureOf(outcome.Error, outcome.ErrorText));
                if (IsBackground(job.Kind)) job.WorkResult.TrySetException(FailureOf(outcome.Error, outcome.ErrorText));
                Raise(() => Failed?.Invoke(info, outcome.ErrorText));
                if (job.Kind == SimulationJobKind.Acquisition)
                    Notify(job, FailedTitle, string.Format(CultureInfo.CurrentCulture, FailedMessage, job.StudyName, outcome.ErrorText));
                else if (job.Kind == SimulationJobKind.Reconstruction)
                    Notify(job, ReconstructionFailedTitle, string.Format(CultureInfo.CurrentCulture, ReconstructionFailedMessage, job.StudyName, outcome.ErrorText));
                break;
            default:
                job.PreviewResult.TrySetResult(null);
                job.WorkResult.TrySetResult(null);
                break;
        }
    }

    /// <summary>An acquisition's notice, for whoever is signed in now (<see cref="NoticeFor"/>).</summary>
    private static void Notify(Job job, string title, string message)
    {
        var (raise, open) = NoticeFor(job.By, GlobalConfig.currentUser, job.Open);
        if (raise) UserNotices.Info(title, message, open);
    }

    /// <summary>
    /// Whether a finished acquisition's notice is raised, and with which Open action (pure, for tests): with
    /// <paramref name="open"/> when the account that started the job (<paramref name="startedBy"/>) is the one signed in
    /// (nobody and nobody count as the same: start-up and the tests); without it when another account is signed in (the
    /// Open action belongs to the session that ended); no notice when nobody is signed in any more.
    /// </summary>
    internal static (bool Raise, Action? Open) NoticeFor(User? startedBy, User? signedIn, Action? open) =>
        signedIn is null ? (startedBy is null, startedBy is null ? open : null)
        : startedBy is not null && startedBy.UserId == signedIn.UserId ? (true, open)
        : (true, null);

    /// <summary>Title and text of the notice when an acquisition is stored ({0} is the study's name).</summary>
    public const string FinishedTitle = "Simulation finished", FinishedMessage = "{0} is acquired and its images are ready.";

    /// <summary>Title and text of the notice when an acquisition fails ({0} the study's name, {1} the error).</summary>
    public const string FailedTitle = "Simulation failed", FailedMessage = "{0} could not be acquired: {1}";

    /// <summary>A failed run's text when its error was not written by Olympus (framework text stays in the log).</summary>
    public const string UnexpectedFailureMessage = "The run stopped because of an unexpected problem. The details are in the log.";

    /// <summary>A run's text when its finished images could not be moved out of staging (the disk error and its paths are logged).</summary>
    public const string ImagesNotMovedMessage = "The simulated images could not be moved into place. The details are in the log.",
        ReconstructionImagesNotMovedMessage = "The reconstruction's images could not be moved into place. The details are in the log.";

    private static void RaiseChanged() => Raise(() => Changed?.Invoke());

    /// <summary>Raises an event; a subscriber that throws is logged and does not stop the jobs.</summary>
    private static void Raise(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception e)
        {
            LogService.Error("A simulation job event handler failed", e);
        }
    }

    /// <summary>Reports a job's stage and 0–1 progress; subscribers hear of it at most every <see cref="ProgressIntervalMs"/>.</summary>
    private static void ReportProgress(Job job, string stage, double progress, int loop = 0, int loops = 0)
    {
        bool raise;
        lock (Gate)
        {
            job.Stage = stage;
            job.Progress = Math.Clamp(progress, 0.0, 1.0);
            job.Loop = loop;
            job.Loops = loops;
            var now = _clockMs();
            raise = job.LastReportMs is not { } last || now - last >= ProgressIntervalMs;
            if (raise) job.LastReportMs = now;
        }

        if (raise) RaiseChanged();
    }

    // ------------------------------------------------------------------ set-up and tests

    /// <summary>
    /// An acquisition: this computer's compute choice and GPU (<see cref="ComputeSetup.Options"/>), the stage cache on disk, held for
    /// this job (released when it ends), and the persistent scatter kernel and CTDI tables under the simulation cache
    /// (<see cref="SimulationStore.ScatterKernelsRoot"/>, <see cref="SimulationStore.CtdiRoot"/>).
    /// </summary>
    private static ISimulationRunner DefaultAcquisitionRunner(SimulationStore store) =>
        new PipelineSimulationRunner(ComputeSetup.Options() with { ScatterKernels = KernelTables(store) }, DiskStageCache.For(store).Hold(),
            new DirectoryNormalisedCtdiCache(store.CtdiRoot));

    /// <summary>
    /// A Preview: its own in-memory stage cache, at most <see cref="DiskStageCache.MemoryCapBytes"/> (it survives a pause, as the runner
    /// does), never the disk's stage cache; the kernel tables are the persistent ones.
    /// </summary>
    private static ISimulationRunner DefaultPreviewRunner(SimulationStore store) =>
        new PipelineSimulationRunner(new ComputeOptions(ComputePolicy.CpuOnly, null, 0) { ScatterKernels = KernelTables(store) },
            new InMemoryStageCache(DiskStageCache.MemoryCapBytes));

    /// <summary>The persistent scatter kernel tables of <paramref name="store"/>.</summary>
    private static IScatterKernelCache KernelTables(SimulationStore store) => new DirectoryScatterKernelCache(store.ScatterKernelsRoot);

    /// <summary>How long <see cref="UseForTests"/> waits for the jobs to stop before it gives up.</summary>
    private static readonly TimeSpan TestStopWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Tests: cancels and waits for every job, then uses these runners, clock and <see cref="CancelWait"/> (null restores the
    /// app's). Each runner factory is called once per job with the store the job captured.
    /// </summary>
    internal static void UseForTests(Func<SimulationStore, ISimulationRunner>? acquisitions = null, Func<SimulationStore, ISimulationRunner>? previews = null,
        Func<long>? clockMs = null, TimeSpan? cancelWait = null)
    {
        CancelAll();
        if (!WaitForIdle(TestStopWait)) throw new InvalidOperationException("Simulation jobs did not stop.");
        _acquisitionRunner = acquisitions ?? DefaultAcquisitionRunner;
        _previewRunner = previews ?? DefaultPreviewRunner;
        _clockMs = clockMs ?? (() => Environment.TickCount64);
        CancelWait = cancelWait ?? DefaultCancelWait;
    }

    /// <summary>
    /// One job and its mutable state (changed under <see cref="Gate"/>). An acquisition, reconstruction or preview has a study, a request
    /// and a runner; a background job (<see cref="SimulationJobKind.ReferenceImage"/>, <see cref="SimulationJobKind.DoseTable"/>) has
    /// its <see cref="Work"/> instead.
    /// </summary>
    private sealed class Job(long id, SimulationJobKind kind, int studyId, string studyUid, string studyName, CtAcquisitionRequest? request, User? by,
        SimulationStore store, ISimulationRunner? runner, Action? open)
    {
        public Job(long id, SimulationJobKind kind, SimulatedStudy study, CtAcquisitionRequest request, User? by, SimulationStore store,
            ISimulationRunner runner, Action? open)
            : this(id, kind, study.Id, study.Uid, study.Name, request, by, store, runner, open)
        {
        }

        public long Id { get; } = id;
        public SimulationJobKind Kind { get; } = kind;
        public int StudyId { get; } = studyId;
        public string StudyUid { get; } = studyUid;
        public string StudyName { get; } = studyName;
        public CtAcquisitionRequest Request => request ?? throw new InvalidOperationException("A background job has no acquisition request.");
        public User? By { get; } = by;
        public SimulationStore Store { get; } = store;
        public ISimulationRunner Runner => runner ?? throw new InvalidOperationException("A background job has no runner.");
        public Action? Open { get; } = open;

        /// <summary>Where the job's operators run (null for background work, which has no runner).</summary>
        public ComputeBackend? Backend => runner?.Backend;

        /// <summary>The set-up estimate of an acquisition's run, s (made once, SRD-08); null for the other kinds.</summary>
        public double? EstimateSeconds { get; set; }
        public TaskCompletionSource<CtAcquisitionResult?> PreviewResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>What a background job does (its progress and token); null for the other kinds.</summary>
        public Func<IProgress<PipelineProgress>, CancellationToken, object?>? Work { get; init; }

        /// <summary>A background job's result: its value, null when cancelled, or its exception.</summary>
        public TaskCompletionSource<object?> WorkResult { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationTokenSource Cancellation { get; private set; } = new();
        public SimulationJobState State { get; set; } = SimulationJobState.Queued;
        public string? Stage { get; set; }
        public double Progress { get; set; }

        /// <summary>The iterative loop of the current slice and the loops per slice (0 when the stage reports none).</summary>
        public int Loop { get; set; }
        public int Loops { get; set; }
        public DateTime? StartedUtc { get; set; }
        public long? LastReportMs { get; set; }
        public bool CancelRequested { get; set; }
        public bool PauseRequested { get; set; }

        /// <summary>An Acquire Again's study as it was Complete (null for the other kinds and a first acquisition): what a cancel or failure puts back.</summary>
        public StudyCompletion? Before { get; init; }

        /// <summary>What a reconstruction job makes (null for the other kinds).</summary>
        public ReconstructionJobSpec? Reconstruction { get; init; }

        public void ResetCancellation()
        {
            Cancellation.Dispose();
            Cancellation = new CancellationTokenSource();
        }

        /// <summary>The job ended: a disposable runner lets go of what it holds (its hold on the disk stage cache).</summary>
        public void ReleaseRunner() => (runner as IDisposable)?.Dispose();

        /// <summary>Pipeline progress mapped onto the first <paramref name="share"/> of the job's progress.</summary>
        public IProgress<PipelineProgress> PipelineProgress(double share) =>
            new CallbackProgress<PipelineProgress>(p => ReportProgress(this, p.Stage, share * (p.StageIndex + p.Fraction) / p.StageCount, p.Loop, p.Loops));
    }

    /// <summary>
    /// What a failed job's caller receives: the exception the run threw, or, for a run that failed with only text, a
    /// <see cref="SimulationJobFailedException"/> (an Olympus type, so <c>UserMessages.For</c> shows the text; it is never thrown).
    /// </summary>
    internal static Exception FailureOf(Exception? error, string text) => error ?? new SimulationJobFailedException(text);

    /// <summary>How a run ended.</summary>
    private sealed record Outcome(SimulationJobState State, CtAcquisitionResult? Result, Exception? Error, string ErrorText)
    {
        /// <summary>A background job's result.</summary>
        public object? Value { get; init; }

        public static Outcome Cancel { get; } = new(SimulationJobState.Cancelled, null, null, string.Empty);

        public static Outcome Done(CtAcquisitionResult? result) => new(SimulationJobState.Completed, result, null, string.Empty);

        public static Outcome DoneWith(object? value) => new(SimulationJobState.Completed, null, null, string.Empty) { Value = value };

        /// <summary>A run that threw: its text through the screens' rule (<c>UserMessages.For</c>), so framework text stays in the log.</summary>
        public static Outcome Fail(Exception e) =>
            new(SimulationJobState.Failed, null, e, Olympus_2.ViewModels.UserMessages.For(e, UnexpectedFailureMessage));

        public static Outcome Fail(string text) => new(SimulationJobState.Failed, null, null, text);
    }
}
