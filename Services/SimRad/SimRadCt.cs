using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// CT for Sim Med (D162): the study's region of the anatomy as an axial series, 5 mm slices, 120 kV, on the generic 64-slice
/// unit, with a fast recipe (Preview with every slice reconstructed, one sub-ray, more views) so a whole-body trauma scan stays
/// well inside Sim Med's CT wait (5 minutes). Written as simulated DICOM (the "SIMULATED" band) into the job's folder.
/// </summary>
public sealed class SimRadCt : ISimRadModality
{
    public const string UnitKey = "generic-ct-64@1";
    public const double Kv = 120.0;
    public const double SliceMm = 5.0;
    public const double HeadMas = 300.0, BodyMas = 200.0;
    public const double HeadFovMm = 250.0, BodyFovMm = 500.0;

    /// <summary>
    /// What the findings say until patient state is imaged. Honest about the gap so nobody reads a normal scan as this patient's.
    /// </summary>
    public const string BaselineNote =
        "Simulated CT of the baseline adult male phantom. This patient's injuries, bleeding, contrast and body size are not shown yet.";

    /// <summary>
    /// Views per rotation: with one sub-ray, 360 views leave moiré across the brain (1 mm pixels against the skull) and over the
    /// liver; 720 (head) and 540 (body, 2 mm pixels) clear it, measured on the anatomy (D162).
    /// </summary>
    public const int HeadViews = 720, BodyViews = 540;

    /// <summary>Preview with every requested slice reconstructed, one sub-ray and the region's views (D162: ~0.2-0.3 s a slice on 16 cores).</summary>
    public static SimulationRecipe RecipeFor(SimImagingRegion region) => SimulationRecipe.Preview with
    {
        Name = "Sim Med", CentralSliceOnly = false, DetectorSubRays = 1, FocalSpotSubRays = 1,
        Views = region == SimImagingRegion.Head ? HeadViews : BodyViews,
    };

    private readonly Func<ComputeOptions> _compute;

    /// <summary>A CT modality using this computer's compute choice (<paramref name="compute"/>: tests pass their own).</summary>
    public SimRadCt(Func<ComputeOptions>? compute = null) => _compute = compute ?? ComputeSetup.Options;

    public string Modality => "CT";

    public async Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        CtAcquisitionRequest request = Acquisition(job);
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(_compute()), new InMemoryStageCache());
        CtAcquisitionResult result = await Task.Run(() => pipeline.Run(request, null, cancellationToken), cancellationToken).ConfigureAwait(false);
        ImagingStudy study = job.Request.Study;
        var dicom = new SimulationDicomRequest(result.Volume, request.Unit.Name, request.Kv, request.MAs, result.Volume.Kernel, "HFS",
            study.Name, study.Name + " " + SliceMm.ToString("0", CultureInfo.InvariantCulture) + " mm", result.Fingerprint.ToJson(), job.OutputFolder)
        {
            ImageComments = "Sim Med order " + job.Request.OrderId.ToString(CultureInfo.InvariantCulture) + ": baseline phantom",
        };
        SimulationDicomResult written = await DicomSimulationWriter.WriteAsync(dicom, null, cancellationToken).ConfigureAwait(false);
        return new SimImagingResult(written.Folder, BaselineNote);
    }

    /// <summary>The acquisition for <paramref name="job"/>: the region's crop, slice centres every 5 mm across it, head or body technique.</summary>
    public static CtAcquisitionRequest Acquisition(SimRadJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        SimImagingRequest r = job.Request;
        (double z0, double z1) = SimRadRegions.ZRange(job.Anatomy, r.Region);
        PhantomDefinition phantom = AnatomicalPhantoms.ToPhantomDefinition(job.Anatomy, z0, z1);
        bool head = r.Region == SimImagingRegion.Head;
        return new CtAcquisitionRequest
        {
            Phantom = phantom,
            Unit = BuiltInDefinitions.Units.Get(UnitKey),
            Kv = Kv,
            MAs = head ? HeadMas : BodyMas,
            Recipe = RecipeFor(r.Region),
            SliceZMm = SliceCentres(z1 - z0),
            SliceThicknessMm = SliceMm,
            FieldOfViewMm = head ? HeadFovMm : BodyFovMm,
            Kernel = head ? FbpKernel.HeadStandard : FbpKernel.Standard, // D171: heads read with a head kernel, as scanners do
            Seed = (ulong)Math.Max(1, r.OrderId),
        };
    }

    /// <summary>Contiguous 5 mm slice centres covering a crop of <paramref name="lengthMm"/> centred on z = 0 (the crop is centred).</summary>
    public static IReadOnlyList<double> SliceCentres(double lengthMm)
    {
        int n = Math.Max(1, (int)Math.Floor(lengthMm / SliceMm));
        double first = -(n - 1) * SliceMm / 2.0;
        var z = new double[n];
        for (int i = 0; i < n; i++) z[i] = first + i * SliceMm;
        return z;
    }
}
