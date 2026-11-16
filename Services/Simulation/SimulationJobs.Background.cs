using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// Background work as simulation jobs (Phase 6A review, finding 4): the Ground truth tab's reference image and a simulated unit's dose
/// table run in the jobs' own lane, after the acquisitions, one at a time, paused while an acquisition or reconstruction uses the CPU
/// (like Preview Image), visible in the jobs indicator, cancellable, and counted by Clear Cache's refusal. A paused job runs its work
/// again from the start when it resumes (the reference image's stages are served by the disk stage cache).
/// </summary>
public static partial class SimulationJobs
{
    /// <summary>True for the kinds that run as background work (<see cref="RunBackground{T}"/>).</summary>
    public static bool IsBackground(SimulationJobKind kind) => kind is SimulationJobKind.ReferenceImage or SimulationJobKind.DoseTable;

    /// <summary>What the jobs indicator calls a job of <paramref name="kind"/>.</summary>
    public static string KindLabel(SimulationJobKind kind) => kind switch
    {
        SimulationJobKind.Acquisition => "Acquisition",
        SimulationJobKind.Reconstruction => "Reconstruction",
        SimulationJobKind.Preview => "Preview Image",
        SimulationJobKind.ReferenceImage => "Reference image",
        _ => "Dose table",
    };

    /// <summary>
    /// Queues <paramref name="work"/> as a background job of <paramref name="kind"/> (<see cref="SimulationJobKind.ReferenceImage"/> or
    /// <see cref="SimulationJobKind.DoseTable"/>) for the study <paramref name="studyUid"/> (empty for a unit's dose table), named
    /// <paramref name="name"/> in the jobs indicator. The task gives the work's result, null when the job was cancelled (also through
    /// <paramref name="cancellation"/>), or the work's exception. The work gets the job's progress (shown in the indicator) and token.
    /// </summary>
    public static Task<T?> RunBackground<T>(SimulationJobKind kind, string studyUid, string name, Func<IProgress<PipelineProgress>, CancellationToken, T?> work,
        CancellationToken cancellation = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(studyUid);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(work);
        if (!IsBackground(kind)) throw new ArgumentException("Only reference images and dose tables run as background work.", nameof(kind));
        var job = new Job(Interlocked.Increment(ref _lastId), kind, 0, studyUid, name, null, GlobalConfig.currentUser, SimulationStore.Default, null, null)
        {
            Work = (progress, token) => work(progress, token),
        };
        lock (Gate)
        {
            Active.Add(job);
            PumpLocked();
        }

        RaiseChanged();
        if (cancellation.CanBeCanceled)
        {
            var registration = cancellation.Register(() => Cancel(job.Id));
            _ = job.WorkResult.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        return Typed(job.WorkResult.Task);

        static async Task<T?> Typed(Task<object?> task) => (T?)await task.ConfigureAwait(false);
    }

    /// <summary>Runs a background job's work: its value, a cancel, or its failure (logged).</summary>
    private static Outcome RunWork(Job job, CancellationToken token)
    {
        var work = job.Work ?? throw new InvalidOperationException("A background job has no work.");
        try
        {
            return Outcome.DoneWith(work(job.PipelineProgress(1.0), token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Outcome.Cancel;
        }
        catch (Exception e)
        {
            // Background work may fail in any way (the pipeline, the disk, a phantom); the caller shows the error with Retry.
            LogService.Error($"{KindLabel(job.Kind)} of {job.StudyName} failed", e);
            return Outcome.Fail(e);
        }
    }

    /// <summary>True while an acquisition or reconstruction of the study <paramref name="studyUid"/> is queued or running.</summary>
    public static bool HasAcquisitionOrReconstruction(string? studyUid)
    {
        if (string.IsNullOrEmpty(studyUid)) return false;
        lock (Gate) return Active.Exists(j => IsHeavy(j.Kind) && j.StudyUid == studyUid && !j.CancelRequested);
    }

    /// <summary>Cancels every job of the study <paramref name="studyUid"/> that is not an acquisition or reconstruction (it was deleted).</summary>
    public static void CancelLightJobsOf(string? studyUid)
    {
        if (string.IsNullOrEmpty(studyUid)) return;
        long[] ids;
        lock (Gate) ids = Active.Where(j => !IsHeavy(j.Kind) && j.StudyUid == studyUid).Select(j => j.Id).ToArray();
        foreach (var id in ids) Cancel(id);
    }
}
