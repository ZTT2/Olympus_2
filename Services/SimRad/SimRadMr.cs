using System;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// MR for Sim Med (D183): a head study is the 1.5 T stroke protocol (<see cref="MrProtocols.Stroke1p5T"/>: DWI with its ADC map, FLAIR,
/// T2 TSE, T2* GRE and T1 SE; plan D7, Sim Med at 1.5 T) on BrainWeb's normal subject 04 (<see cref="SimRadBrainWeb"/>), slices centred
/// on the brain, written as simulated MR DICOM (the "SIMULATED" band), one sub-folder per series. MR images heads only (the only brain
/// anatomy); until the brain's files are here an MR order has no images.
/// </summary>
public sealed class SimRadMr : ISimRadModality
{
    /// <summary>The unit's name in the files (Manufacturer's Model Name gets "Simulated " in front).</summary>
    public const string UnitName = "1.5 T MR";

    /// <summary>What the findings say until patient state is imaged: the brain is a normal volunteer's, not this patient's.</summary>
    public const string BaselineNote =
        "Simulated MR of a normal adult brain (" + SimRadBrainWeb.Source + "). This patient's stroke, bleeding, injuries and head size are not shown yet.";

    private readonly Func<CancellationToken, MrHeadModel?> _head;

    /// <summary>An MR modality imaging <paramref name="head"/> (null when not here yet; the app's BrainWeb brain by default); tests pass their own.</summary>
    public SimRadMr(Func<CancellationToken, MrHeadModel?>? head = null)
    {
        _head = head ?? (ct => SimRadBrainWeb.ForApp().LoadOrStartDownload(ct));
    }

    public string Modality => "MR";

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Request.Region != SimImagingRegion.Head) return null;
        MrHeadModel? head = await Task.Run(() => _head(cancellationToken), cancellationToken).ConfigureAwait(false);
        if (head is null)
        {
            LogService.Info($"Sim Rad: no MR images for Sim Med order {job.Request.OrderId} yet; the brain model is still downloading");
            return null;
        }
        MrStudyRequest request = Request(head, job.Request.OrderId);
        MrStudyResult study = await Task.Run(() => MrStudyPipeline.Run(request, cancellationToken), cancellationToken).ConfigureAwait(false);
        await DicomMrWriter.WriteAsync(new MrDicomRequest(study, UnitName, job.Request.Study.Name, job.OutputFolder), cancellationToken)
            .ConfigureAwait(false);
        return new SimImagingResult(job.OutputFolder, BaselineNote);
    }

    /// <summary>The study for order <paramref name="orderId"/>: the stroke protocol on <paramref name="head"/>, noise seeded by the order.</summary>
    public static MrStudyRequest Request(MrHeadModel head, int orderId) =>
        new(head, MrProtocols.Stroke1p5T.Series) { Seed = Math.Max(1, orderId) };
}
