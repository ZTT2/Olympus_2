using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// What an acquisition job and a reconstruction job share when they write a series of DICOM files (A16-10): where the dose fields come
/// from and how the series is written, so the two series of one study carry the same tags (dose and acquisition fields, Image Comments,
/// the Olympus reconstruction block) and differ only in their identity.
/// </summary>
public static partial class SimulationJobs
{
    /// <summary>
    /// The dose and acquisition fields of the job's request, through the job's runner (so every series of the study reads the same
    /// CTDI table entry); reported as the <see cref="DoseStage"/> between the pipeline and <see cref="DoseProgressEnd"/>. Null when the runner has none.
    /// </summary>
    private static SimulationDoseInfo? ReadDose(Job job, CancellationToken token)
    {
        ReportProgress(job, DoseStage, PipelineShare);
        return job.Runner.Dose(job.Request, new CallbackProgress<double>(f => ReportProgress(job, DoseStage, PipelineShare + (DoseProgressEnd - PipelineShare) * f)), token);
    }

    /// <summary>
    /// <see cref="ReadDose"/> for a reconstruction: a dose that can't be read (no CTDI table, a failed dose run) is logged and the series is
    /// written without dose fields; only a cancel stops the job. Null then.
    /// </summary>
    private static SimulationDoseInfo? ReadDoseOrNone(Job job, CancellationToken token)
    {
        try
        {
            return ReadDose(job, token);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogService.Warn($"The dose fields of a reconstruction of simulated study {job.StudyUid} could not be read; the series is written without them", e);
            return null;
        }
    }

    /// <summary>
    /// Writes the series of <paramref name="result"/> into the staging <paramref name="folder"/> and fills <paramref name="reconstruction"/>'s
    /// file count and size. Dose, Image Comments and the iterative block come from <paramref name="dose"/> and the result's fingerprint,
    /// the same for an acquisition's default reconstruction and for Reconstruct…. The study-level identifiers derive from the study's Uid, so
    /// all its series share them (series written by earlier versions keep their random ones); <paramref name="seriesNumber"/> is the
    /// series' ordinal in the study; <paramref name="notice"/> (Reconstruct…'s physics-version notice) is added to the Image Comments.
    /// Returns the fingerprint JSON written into every file.
    /// </summary>
    private static async Task<string> WriteSeriesAsync(Job job, CtAcquisitionResult result, SimulationReconstruction reconstruction, string folder,
        SimulationDoseInfo? dose, int seriesNumber, CancellationToken token, string? notice = null)
    {
        var fingerprint = result.Fingerprint.ToJson();
        var slices = result.Volume.SliceCount;
        var request = new SimulationDicomRequest(result.Volume, job.Request.Unit.Name, job.Request.Kv, job.Request.MAs, result.Volume.Kernel,
            PatientPosition(job.Request.Placement), job.StudyName, reconstruction.Name, fingerprint, folder)
        {
            Dose = dose, ImageComments = WithNotice(ImageComments(result.Fingerprint), notice), Reconstruction = ReconstructionInfo(result.Fingerprint.Iterative),
            StudyKey = job.StudyUid, SeriesNumber = seriesNumber,
        };
        var written = await DicomSimulationWriter.WriteAsync(request,
            new CallbackProgress<int>(done => ReportProgress(job, ImagesStage, RawDataProgressEnd + (1 - RawDataProgressEnd) * done / slices)),
            token).ConfigureAwait(false);
        reconstruction.FileCount = written.Files.Count;
        reconstruction.SizeBytes = written.Files.Sum(f => new FileInfo(f).Length);
        return fingerprint;
    }

    /// <summary>The Image Comments with <paramref name="notice"/> after them ("; "-joined); either alone when the other is empty.</summary>
    private static string? WithNotice(string? comments, string? notice) =>
        string.IsNullOrWhiteSpace(notice) ? comments : string.IsNullOrWhiteSpace(comments) ? notice : comments + "; " + notice;
}
