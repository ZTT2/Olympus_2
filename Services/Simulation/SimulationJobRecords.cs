using System;
using System.Threading;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Simulation;

/// <summary>What a simulation job does (glossary: Simulation job).</summary>
public enum SimulationJobKind
{
    /// <summary>Acquire: the full run of a simulated study, stored as raw data and a default reconstruction.</summary>
    Acquisition,
    /// <summary>Preview Image: a fast run that is shown and never stored.</summary>
    Preview,
    /// <summary>Reconstruct…: a new reconstruction of a Complete study, queued with the acquisitions; the study stays Complete.</summary>
    Reconstruction,
    /// <summary>The Ground truth tab's noise-free, scatter-free reference reconstruction (background work; never stored as a reconstruction).</summary>
    ReferenceImage,
    /// <summary>A simulated unit's table of normalised CTDIw for the instant CTDIvol (background work; kept in the simulation cache).</summary>
    DoseTable
}

/// <summary>Where a simulation job is (glossary: Simulation job state).</summary>
public enum SimulationJobState
{
    /// <summary>Waiting for its turn (one acquisition at a time; previews one at a time).</summary>
    Queued,
    /// <summary>Running now.</summary>
    Running,
    /// <summary>A Preview waiting while an acquisition uses the CPU; it resumes afterwards from the stage cache.</summary>
    Paused,
    /// <summary>Finished: an acquisition's study is Complete, a preview's image was delivered.</summary>
    Completed,
    /// <summary>Stopped with an error: an acquisition's study is Failed.</summary>
    Failed,
    /// <summary>Cancelled: nothing was stored and an acquisition's study is back to Draft.</summary>
    Cancelled
}

/// <summary>A read-only snapshot of one simulation job for the UI (the jobs indicator).</summary>
/// <param name="Id">The job's number in this run of Olympus.</param>
/// <param name="StudyUid">The simulated study's Uid.</param>
/// <param name="StudyName">The simulated study's name when the job was made.</param>
/// <param name="Kind">Acquisition or Preview.</param>
/// <param name="State">Where the job is.</param>
/// <param name="Stage">The stage running now (a pipeline stage name, <see cref="SimulationJobs.RawDataStage"/> or <see cref="SimulationJobs.ImagesStage"/>); null before the first.</param>
/// <param name="Progress">Progress of the whole job, 0–1.</param>
/// <param name="StartedUtc">When it first started running; null while queued.</param>
/// <param name="QueuePosition">1 for the next job of its kind to run, and so on; null unless Queued or Paused.</param>
/// <param name="ReconstructionName">The name of the reconstruction a reconstruction job makes; null for the other kinds.</param>
/// <param name="Loop">While SAFIRE-style or ADMIRE-style reconstructs: the loop of the current slice (1-based); 0 otherwise.</param>
/// <param name="Loops">While SAFIRE-style or ADMIRE-style reconstructs: the loops per slice (raw-data + image loops); 0 otherwise.</param>
public sealed record SimulationJobInfo(long Id, string StudyUid, string StudyName, SimulationJobKind Kind, SimulationJobState State, string? Stage,
    double Progress, DateTime? StartedUtc, int? QueuePosition, string? ReconstructionName = null, int Loop = 0, int Loops = 0)
{
    /// <summary>Where the running job's operators work (the job strip's GPU or CPU pill, SRD-08); null while it waits or has no runner.</summary>
    public ComputeBackend? Device { get; init; }

    /// <summary>An acquisition's set-up estimate, s (the jobs flyout's time for a queued job); null when not known.</summary>
    public double? EstimateSeconds { get; init; }
}

/// <summary>Runs one CT acquisition for a simulation job: the pipeline in the app, a fake in tests.</summary>
public interface ISimulationRunner
{
    /// <summary>Where the run's operators work; a Preview pauses while an acquisition runs on the CPU.</summary>
    ComputeBackend Backend { get; }

    /// <summary>Runs <paramref name="request"/>; throws <see cref="OperationCanceledException"/> when cancelled.</summary>
    CtAcquisitionResult Run(CtAcquisitionRequest request, IProgress<PipelineProgress>? progress, CancellationToken cancellationToken);

    /// <summary>The dose and acquisition fields of <paramref name="request"/> for its DICOM files (<see cref="SimulationDose"/>); none by default.</summary>
    SimulationDoseInfo? Dose(CtAcquisitionRequest request, IProgress<double>? progress, CancellationToken cancellationToken) => null;
}

/// <summary>
/// The app's runner: the CT acquisition pipeline over the operators that <paramref name="options"/> resolve to and
/// <paramref name="cache"/>, with the CTDI tables of the dose fields in <paramref name="ctdi"/> (none written when null). Disposing it
/// (the job ended) disposes a disposable cache (a <see cref="DiskStageCacheHold"/>).
/// </summary>
public sealed class PipelineSimulationRunner(ComputeOptions options, IStageCache cache, INormalisedCtdiCache? ctdi = null) : ISimulationRunner, IDisposable
{
    /// <inheritdoc />
    public SimulationDoseInfo? Dose(CtAcquisitionRequest request, IProgress<double>? progress, CancellationToken cancellationToken) =>
        ctdi is null ? null : SimulationDose.For(request, ctdi, new CtdiDoseOptions { Transport = new DoseSimulationOptions { MaxDegreeOfParallelism = options.MaxThreads } },
            progress, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => (cache as IDisposable)?.Dispose();

    /// <summary>
    /// The operators, resolved on the first run (on the job's thread: resolving may probe the GPU, which must not block the UI);
    /// until then the run counts as a CPU one, so a Preview waits rather than competing with it.
    /// </summary>
    private OperatorSet? _operators;

    /// <inheritdoc />
    public ComputeBackend Backend => Volatile.Read(ref _operators)?.ForwardProjector.Backend ?? ComputeBackend.Cpu;

    /// <inheritdoc />
    public CtAcquisitionResult Run(CtAcquisitionRequest request, IProgress<PipelineProgress>? progress, CancellationToken cancellationToken)
    {
        OperatorSet operators = Volatile.Read(ref _operators) ?? ComputeResolver.Resolve(options);
        Volatile.Write(ref _operators, operators);
        return new CtAcquisitionPipeline(operators, cache, options.MaxThreads).Run(request, progress, cancellationToken);
    }
}

/// <summary>An <see cref="IProgress{T}"/> that calls back on the reporting thread (System.Progress posts to a captured context instead).</summary>
internal sealed class CallbackProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
