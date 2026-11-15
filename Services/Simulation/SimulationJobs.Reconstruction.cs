using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Pipeline;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Simulation;

/// <summary>What a reconstruction job makes: the new reconstruction's name and how it is reconstructed.</summary>
public sealed record ReconstructionJobSpec(string Name, ReconstructionSettings Settings);

/// <summary>
/// One reconstruction job (step 6.7, Reconstruct…): a new, immutable reconstruction of a Complete study. It runs the pipeline with the
/// study's request and the new reconstruction settings against the stage cache on disk, so every stage upstream of the reconstruction is
/// a cache hit while the cache still holds the study's results (the stages are deterministic for the study's seed, so a miss computes the
/// same projections again, as long as the acquisition took). The DICOM files are staged, the row is added (never the default: the user
/// chooses that) and the files are moved into place; the study stays Complete either way. It waits in the acquisitions' queue.
/// </summary>
public static partial class SimulationJobs
{
    /// <summary>Why a reconstruction can't be queued without the study's raw data.</summary>
    public const string NoRawDataMessage = "The raw data of this study is not on this computer. Acquire Again makes it again (a statistically equivalent result).";

    /// <summary>Why only a Complete study can be reconstructed.</summary>
    public const string NotCompleteMessage = "Only a Complete study can be reconstructed.";

    /// <summary>Title and text of the notice when a reconstruction is stored ({0} the study's name, {1} the reconstruction's).</summary>
    public const string ReconstructedTitle = "Reconstruction finished", ReconstructedMessage = "{1} of {0} is ready.";

    /// <summary>Title and text of the notice when a reconstruction fails ({0} the study's name, {1} the error).</summary>
    public const string ReconstructionFailedTitle = "Reconstruction failed", ReconstructionFailedMessage = "{0} could not be reconstructed: {1}";

    /// <summary>
    /// Reconstruct…: queues a new reconstruction of <paramref name="study"/> (Complete, with its raw data on this computer) made from
    /// <paramref name="request"/> (<see cref="SimulationRequestMapper.WithReconstruction"/>). Returns the job's id.
    /// </summary>
    /// <exception cref="InvalidOperationException">The study is not Complete or its raw data is not on this computer.</exception>
    /// <exception cref="SimulationStorageException">Not enough free disk space.</exception>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static long EnqueueReconstruction(SimulatedStudy study, CtAcquisitionRequest request, ReconstructionJobSpec spec, Action? open = null)
    {
        ArgumentNullException.ThrowIfNull(study);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(spec);
        var by = GlobalConfig.currentUser;
        ClientAccess.EnsureCanEdit(by);
        var store = SimulationStore.Default;
        if (SimulationManager.Get(study.Id) is not { State: SimulatedStudyState.Complete }) throw new InvalidOperationException(NotCompleteMessage);
        if (store.RawDataNotOnThisComputer(study.Uid)) throw new InvalidOperationException(NoRawDataMessage);
        store.EnsureFreeSpace(EstimatedBytes(request));
        var job = new Job(Interlocked.Increment(ref _lastId), SimulationJobKind.Reconstruction, study, request, by, store, _acquisitionRunner(store), open)
        {
            Reconstruction = spec,
        };
        lock (Gate)
        {
            Active.Add(job);
            PumpLocked();
        }

        RaiseChanged();
        return job.Id;
    }

    /// <summary>True for the jobs that share the one-at-a-time queue: acquisitions and reconstructions.</summary>
    private static bool IsHeavy(SimulationJobKind kind) => kind is SimulationJobKind.Acquisition or SimulationJobKind.Reconstruction;

    private static async Task<Outcome> RunReconstructionAsync(Job job, CancellationToken token)
    {
        var store = job.Store;
        var spec = job.Reconstruction ?? throw new InvalidOperationException("A reconstruction job has no reconstruction.");
        var clock = Stopwatch.StartNew();
        try
        {
            store.EnsureFreeSpace(EstimatedBytes(job.Request));
            var result = job.Runner.Run(job.Request, job.PipelineProgress(PipelineShare), token);
            token.ThrowIfCancellationRequested();

            ReportProgress(job, ImagesStage, RawDataProgressEnd);
            var reconstruction = new SimulationReconstruction { Uid = SyncUid.New(), StudyId = job.StudyId, Name = spec.Name, IsDefault = false };
            var folder = store.StagingReconstructionFolder(job.StudyUid, reconstruction.Uid);
            var fingerprint = result.Fingerprint.ToJson();
            var slices = result.Volume.SliceCount;
            var request = new SimulationDicomRequest(result.Volume, job.Request.Unit.Name, job.Request.Kv, job.Request.MAs, result.Volume.Kernel,
                PatientPosition(job.Request.Placement), job.StudyName, reconstruction.Name, fingerprint, folder);
            var written = await DicomSimulationWriter.WriteAsync(request,
                new CallbackProgress<int>(done => ReportProgress(job, ImagesStage, RawDataProgressEnd + (1 - RawDataProgressEnd) * done / slices)),
                token).ConfigureAwait(false);
            reconstruction.FileCount = written.Files.Count;
            reconstruction.SizeBytes = written.Files.Sum(f => new FileInfo(f).Length);
            reconstruction.ParametersJson = spec.Settings.ParametersJson(fingerprint, clock.Elapsed.TotalSeconds);

            // The last point at which Cancel stores nothing: after this the row commits and the files move into place.
            token.ThrowIfCancellationRequested();
            var id = SimulationManager.AddReconstruction(reconstruction, job.By);
            try
            {
                store.PublishStaged(job.StudyUid);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SimulationStorageException)
            {
                LogService.Error($"The files of a reconstruction of simulated study {job.StudyUid} could not be moved into place", e);
                store.DiscardStaged(job.StudyUid);
                store.DeleteReconstructionFolder(reconstruction.Uid);
                TryWrite(job, "undo the reconstruction", () => SimulationManager.UndoReconstruction(id, job.By));
                return Outcome.Fail("The reconstruction's images could not be moved into place: " + e.Message);
            }
            return Outcome.Done(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            store.DiscardStaged(job.StudyUid);
            return Outcome.Cancel;
        }
        catch (Exception e)
        {
            LogService.Error($"Reconstruction of simulated study {job.StudyUid} failed", e);
            store.DiscardStaged(job.StudyUid);
            return Outcome.Fail(e);
        }
    }
}
