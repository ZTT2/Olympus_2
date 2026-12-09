using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Io;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// One acquisition job: runs the pipeline, stages the raw data (<see cref="RawDataFileName"/>, noise-free projections) and the
/// default reconstruction (DICOM by <see cref="DicomSimulationWriter"/>) in the study's staging folder, commits the rows (the
/// study Complete with fingerprint, duration and raw bytes, and the reconstruction row) and then moves the files into place.
/// A failure leaves the study Failed with the error text; a cancel stores nothing and returns the study to Draft; the staging
/// folder is cleaned either way. An Acquire Again that is cancelled or fails leaves its Complete study exactly as it was (M08-2).
/// </summary>
public static partial class SimulationJobs
{
    /// <summary>The raw data file in the study's cache folder.</summary>
    public const string RawDataFileName = "projections.osim";

    /// <summary>Stage names of the job after the pipeline: the dose fields (CTDIvol; one dose run the first time), writing the raw data, then the images.</summary>
    public const string DoseStage = "dose", RawDataStage = "raw data", ImagesStage = "images";

    /// <summary>
    /// Share of a job's progress taken by the pipeline; the rest is the dose fields (up to <see cref="DoseProgressEnd"/>) and writing
    /// (raw data up to <see cref="RawDataProgressEnd"/>, then the DICOM files). Our split: the pipeline is nearly all of the time.
    /// </summary>
    private const double PipelineShare = 0.88, DoseProgressEnd = 0.9, RawDataProgressEnd = 0.92;

    /// <summary>
    /// Copies of the sinogram an acquisition can leave on disk: the stage cache's primary, scatter, detector and noise results
    /// plus the raw data file (the free-space estimate, <see cref="EstimatedBytes"/>).
    /// </summary>
    private const int SinogramCopies = 5;

    /// <summary>Bytes per reconstructed pixel on disk: 4 in the stage cache (float32) and 2 in the DICOM files (16-bit).</summary>
    private const int VolumeBytesPerPixel = sizeof(float) + sizeof(ushort);

    /// <summary>Roughly what an acquisition writes, bytes: sinogram copies (views × rows × channels × 4) and the volume (cache and DICOM).</summary>
    internal static long EstimatedBytes(CtAcquisitionRequest request)
    {
        long slices = request.ReconstructedSlicesZMm.Count;
        var sinogram = SimulationEstimates.RawBytes(request);   // views × slices × sub-slices × channels × 4: what the job writes
        long volume = (long)request.Recipe.Matrix * request.Recipe.Matrix * slices * VolumeBytesPerPixel;
        return SinogramCopies * sinogram + volume;
    }

    /// <summary>
    /// The Pipeline canvas's Primary, Scatter and Noise previews of the stages this acquisition ran (they keep nothing on disk but the stage
    /// cache); a preview that can't be written is logged and skipped (the study is stored either way).
    /// </summary>
    private static void WritePreviews(Job job, CtAcquisitionResult result)
    {
        try { SimulationThumbnails.WriteStagePreviews(job.Store, job.StudyUid, result.StageProjections); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogService.Warn($"Could not write the stage previews of study {job.StudyUid}", e);
        }
    }

    private static async Task<Outcome> RunAcquisitionAsync(Job job, CancellationToken token)
    {
        var store = job.Store;
        var clock = Stopwatch.StartNew();
        try
        {
            store.EnsureFreeSpace(EstimatedBytes(job.Request));
            var result = job.Runner.Run(job.Request, job.PipelineProgress(PipelineShare), token);
            token.ThrowIfCancellationRequested();
            RecordRate(job, clock.Elapsed.TotalSeconds);
            var raw = result.NoiseFreeProjections ?? throw new InvalidOperationException("The acquisition gave no raw data.");

            var dose = ReadDose(job, token);
            token.ThrowIfCancellationRequested();

            ReportProgress(job, RawDataStage, DoseProgressEnd);
            var rawBytes = WriteRawData(Path.Combine(store.StagingRawFolder(job.StudyUid), RawDataFileName), raw, result);
            token.ThrowIfCancellationRequested();

            ReportProgress(job, ImagesStage, RawDataProgressEnd);
            var reconstruction = DefaultReconstruction(job.Request, result.Volume, result.Fingerprint.Iterative);
            var folder = store.StagingReconstructionFolder(job.StudyUid, reconstruction.Uid);
            var fingerprint = await WriteSeriesAsync(job, result, reconstruction, folder, dose, 1, token).ConfigureAwait(false);

            // The last point at which Cancel stores nothing: after this the rows commit and the files move into place.
            token.ThrowIfCancellationRequested();
            var reconstructionId = SimulationManager.CompleteAcquisition(job.StudyId, rawBytes, fingerprint, clock.Elapsed.TotalSeconds, reconstruction, job.By);
            // the stage previews only once the files are in place, so an Acquire Again that fails here leaves the earlier ones
            if (Publish(job, reconstructionId, reconstruction.Uid) is { } failed) return failed;
            WritePreviews(job, result);
            return Outcome.Done(result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            store.DiscardStaged(job.StudyUid);
            EndStoringNothing(job);
            return Outcome.Cancel;
        }
        catch (Exception e)
        {
            LogService.Error($"Simulation of study {job.StudyUid} failed", e);
            store.DiscardStaged(job.StudyUid);
            var failed = Outcome.Fail(e);
            if (job.Before is not null) EndStoringNothing(job);
            else TryWrite(job, "mark the study Failed", () => SimulationManager.Fail(job.StudyId, failed.ErrorText, job.By));
            return failed;
        }
    }

    /// <summary>The pipeline's measured rate on the device it ran on, for the next estimates (SRD-08, <see cref="SimulationRates"/>).</summary>
    private static void RecordRate(Job job, double pipelineSeconds)
    {
        var work = SimulationEstimates.Work(job.Request) * SimulationEstimates.ScatterFactor(job.Request.Recipe.Scatter);
        SimulationRates.Record(job.Runner.Backend, pipelineSeconds, work);
    }

    /// <summary>Moves the staged files into place after the rows committed; on failure undoes the rows (null when it worked).</summary>
    private static Outcome? Publish(Job job, int reconstructionId, string reconstructionUid)
    {
        try
        {
            job.Store.PublishStaged(job.StudyUid);
            return null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogService.Error($"The files of simulated study {job.StudyUid} could not be moved into place", e);
            job.Store.DiscardStaged(job.StudyUid);
            job.Store.DeleteReconstructionFolder(reconstructionUid);
            const string text = ImagesNotMovedMessage;
            if (job.Before is { } before)
                TryWrite(job, "put the study back as it was", () => SimulationManager.UndoAcquireAgain(job.StudyId, before, reconstructionId, job.By));
            else TryWrite(job, "undo the completed study", () => SimulationManager.UndoCompletion(job.StudyId, reconstructionId, text, job.By));
            return Outcome.Fail(text);
        }
    }

    /// <summary>
    /// A cancelled acquisition stores nothing: its study goes back to Draft, and an Acquire Again's (cancelled or failed) back to Complete
    /// exactly as it was, with its reconstructions, fingerprint and files (for the account that started it).
    /// </summary>
    private static void EndStoringNothing(Job job)
    {
        if (job.Before is { } before)
            TryWrite(job, "put the study back as it was", () => SimulationManager.UndoAcquireAgain(job.StudyId, before, null, job.By));
        else TryWrite(job, "return the study to Draft", () => SimulationManager.ReturnToDraft(job.StudyId, job.By));
    }

    /// <summary>A write after the run; the study may be gone (deleted, or a restored database), so a failure is logged.</summary>
    private static void TryWrite(Job job, string what, Action write)
    {
        try
        {
            write();
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogService.Warn($"Simulation job {job.Id} could not {what} (study {job.StudyUid})", e);
        }
    }

    /// <summary>The default reconstruction of an acquisition: the recipe's method and kernel, named "FBP Standard" and so on.</summary>
    private static SimulationReconstruction DefaultReconstruction(CtAcquisitionRequest request, CtImageVolume volume, IterativeFingerprint? iterative) => new()
    {
        Uid = SyncUid.New(),
        // An iterative series reads "Br40 S3 SAFIRE-style" (plan step 5.9g); FBP and OS-SART keep "FBP Br40f-style".
        Name = iterative?.SeriesDescription ?? $"{volume.Method} {volume.Kernel}".Trim(),
        IsDefault = true,
        ParametersJson = iterative is null
            ? JsonSerializer.Serialize(new { method = volume.Method, kernel = volume.Kernel, matrix = request.Recipe.Matrix, fieldOfViewMm = request.FieldOfViewMm })
            : JsonSerializer.Serialize(new
            {
                method = volume.Method, kernel = volume.Kernel, matrix = request.Recipe.Matrix, fieldOfViewMm = request.FieldOfViewMm,
                profile = iterative.Profile, strength = iterative.Strength,
            }),
    };

    /// <summary>The Olympus private block's reconstruction elements for an iterative series (plan step 5.9g); null for FBP and OS-SART.</summary>
    internal static SimulationReconstructionInfo? ReconstructionInfo(IterativeFingerprint? iterative) =>
        iterative is null ? null : new SimulationReconstructionInfo(iterative.Method, iterative.Profile, iterative.Strength);

    /// <summary>Image Comments: the limited kernel's note, then the iterative engine's pixel-limit note, joined; null when neither applies.</summary>
    internal static string? ImageComments(SimulationFingerprint fingerprint)
    {
        var notes = new[] { fingerprint.ReconKernel?.ImageComments, fingerprint.Iterative?.LimitedNote }.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray();
        return notes.Length == 0 ? null : string.Join("; ", notes);
    }

    /// <summary>The raw data file: the noise-free projections, their detector-row positions, the seed and the fingerprint. Returns its size, bytes.</summary>
    private static long WriteRawData(string file, Sinogram raw, CtAcquisitionResult result)
    {
        using var fingerprint = JsonDocument.Parse(result.Fingerprint.ToJson());
        var metadata = JsonSerializer.Serialize(new { kind = "raw-data", rowZMm = raw.RowZMm, seed = result.Fingerprint.Seed, fingerprint = fingerprint.RootElement });
        using (var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            OsimWriter.Write(stream, OsimData.FromSinogram(raw, metadata));
        return new FileInfo(file).Length;
    }

    private static string PatientPosition(PhantomPlacement placement) => placement.Orientation == PatientOrientation.FeetFirst ? "FFS" : "HFS";
}
