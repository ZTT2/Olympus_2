using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// Radiographs for Sim Med (D183): each ordered view of the anatomy through <see cref="RadiographPipeline"/> (primary traced at
/// 0.15 mm, Monte Carlo scatter and organ doses on this computer's photon transport, so the GPU when it has one, D181), written by
/// <see cref="DicomDxWriter"/> as one study: per view a sub-folder with the image for presentation, the image for processing and the
/// dose report (D14). Portable chest on the mobile unit, room views on the room unit.
/// </summary>
public sealed class SimRadDx : ISimRadModality
{
    public const string MobileUnit = "Mobile DX", RoomUnit = "Room DX";

    /// <summary>What the findings say until patient state is imaged. Honest about the gap so nobody reads a normal film as this patient's.</summary>
    public const string BaselineNote =
        "Simulated radiograph of the baseline adult male phantom. This patient's injuries, lines and tubes and body size are not shown yet.";

    private readonly Func<ComputeOptions> _compute;

    /// <summary>A DX modality using this computer's compute choice (<paramref name="compute"/>); tests pass their own.</summary>
    public SimRadDx(Func<ComputeOptions>? compute = null)
    {
        _compute = compute ?? ComputeSetup.Options;
    }

    public string Modality => "DX";

    /// <summary>
    /// The views of <paramref name="study"/>: Sim Med's chest film is the portable AP, "PA and lateral" is both room views, the pelvis is
    /// an AP; another DX study of the chest or pelvis gets that region's view, anything else none.
    /// </summary>
    public static IReadOnlyList<RadiographView> ViewsFor(ImagingStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        return study.Key switch
        {
            "cxr" => [RadiographView.ChestApPortable],
            "cxr-pa-lat" => [RadiographView.ChestPa, RadiographView.ChestLateral],
            "pelvis-xr" => [RadiographView.PelvisAp],
            _ => study.Region switch
            {
                SimImagingRegion.Chest => [RadiographView.ChestApPortable],
                SimImagingRegion.Pelvis => [RadiographView.PelvisAp],
                _ => [],
            },
        };
    }

    /// <summary>The unit a view is taken on.</summary>
    public static string UnitFor(RadiographView view) => view == RadiographView.ChestApPortable ? MobileUnit : RoomUnit;

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        IReadOnlyList<RadiographView> views = ViewsFor(job.Request.Study);
        if (views.Count == 0) return null;
        IPhotonTransport transport = ComputeResolver.Resolve(_compute()).PhotonTransport;
        long histories = ScatterHistoriesFor(transport);
        var pipeline = new RadiographPipeline(transport: transport);
        var cache = new InMemoryStageCache(); // the views of one study share the anatomy's voxelisation
        string studyKey = "simmed-dx-" + Path.GetFileName(job.OutputFolder);
        for (int i = 0; i < views.Count; i++)
        {
            RadiographRequest request = Request(job, views[i], i, cache) with { ScatterHistories = histories };
            RadiographResult result = await Task.Run(() => pipeline.Run(request, cancellationToken), cancellationToken).ConfigureAwait(false);
            string folder = Path.Combine(job.OutputFolder, FolderFor(views[i], i));
            var dicom = new DxDicomRequest(result, UnitFor(views[i]), job.Request.Study.Name, folder) { StudyKey = studyKey, FirstSeriesNumber = 1 + 3 * i };
            await DicomDxWriter.WriteAsync(dicom, cancellationToken).ConfigureAwait(false);
        }
        return new SimImagingResult(job.OutputFolder, Findings(job.Request));
    }

    /// <summary>
    /// Scatter histories on the CPU: half the pipeline's 600k, so a PA and lateral (46-51 s a PA chest on 16 cores, 28 s of it scatter)
    /// stays inside the 3 min DX wait on slower computers. The scatter's mottle in the lungs at 1 cm is 0.35 % at 300k against 0.25 %
    /// at 600k (explicit DxScatterHistoriesPhysicsTests, noise-free PA chests that differ only in the Monte Carlo seed).
    /// </summary>
    public const long CpuScatterHistories = 300_000;

    /// <summary>The scatter histories for <paramref name="transport"/>: the pipeline's default on the GPU, <see cref="CpuScatterHistories"/> on the CPU.</summary>
    public static long ScatterHistoriesFor(IPhotonTransport transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        return transport.Backend == ComputeBackend.Gpu ? new RadiographRequest(null, RadiographView.ChestPa).ScatterHistories : CpuScatterHistories;
    }

    /// <summary>
    /// View <paramref name="index"/> of the job: its anatomy and view, a seed of its own from the order, and on a chest view the patient's
    /// chest lesions (<see cref="ChestLesionsFor"/>).
    /// </summary>
    public static RadiographRequest Request(SimRadJob job, RadiographView view, int index, IStageCache? cache = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new RadiographRequest(job.Anatomy, view)
        {
            Seed = (ulong)Math.Max(1, job.Request.OrderId) * 4 + (ulong)index,
            Cache = cache,
            ChestLesions = view == RadiographView.PelvisAp ? [] : ChestLesionsFor(job.Request),
        };
    }

    /// <summary>
    /// The chest lesions of Sim Med's complications (D223), on the sides Sim Med names them: a tension pneumothorax is right-sided
    /// ("Tension pneumothorax (right)"), a haemothorax left-sided ("Haemothorax (left)", <see cref="ChestLesions.HaemothoraxVisibleMl"/>).
    /// </summary>
    public static IReadOnlyList<ChestLesion> ChestLesionsFor(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var lesions = new List<ChestLesion>();
        if (order.Complications.Contains(ComplicationKind.TensionPneumothorax)) lesions.Add(ChestLesion.Pneumothorax(patientLeft: false));
        if (order.Complications.Contains(ComplicationKind.Haemothorax)) lesions.Add(ChestLesion.Haemothorax(patientLeft: true));
        return lesions;
    }

    /// <summary>The note that goes with the images: the baseline note, or which chest lesions the chest films show and what they leave out.</summary>
    public static string Findings(SimImagingRequest order)
    {
        ArgumentNullException.ThrowIfNull(order);
        IReadOnlyList<ChestLesion> lesions = ViewsFor(order.Study).Contains(RadiographView.PelvisAp) ? [] : ChestLesionsFor(order);
        if (lesions.Count == 0) return BaselineNote;
        var shown = lesions.Select(l => l.Kind == ChestLesionKind.Pneumothorax
            ? "a right tension pneumothorax (lung collapsed to the hilum; the mediastinal shift is not drawn)"
            : string.Create(CultureInfo.InvariantCulture, $"a left haemothorax ({l.VolumeMl:0} mL)"));
        return "Simulated radiograph of the adult male phantom showing " + string.Join(" and ", shown)
            + ". This patient's other injuries, lines and tubes and body size are not shown yet.";
    }

    /// <summary>The sub-folder of view <paramref name="index"/>, e.g. "1-ChestPa".</summary>
    public static string FolderFor(RadiographView view, int index) => (index + 1).ToString(CultureInfo.InvariantCulture) + "-" + view;
}
