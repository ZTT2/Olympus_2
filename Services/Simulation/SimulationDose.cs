using System;
using System.Threading;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The dose and acquisition fields of a simulated acquisition (plan 5.4b) for <see cref="DicomSimulationWriter"/>: CTDIvol from the
/// unit's normalised CTDI table (<see cref="CtdiTables"/>, one dose run per unit, kV, bowtie and phantom, cached on disk) labelled with
/// its phantom, the tube current, the exposure time of one rotation and the collimation. The phantom follows the bowtie: the head
/// bowtie reports CTDIvol,16 (the 160 mm head phantom), every other bowtie CTDIvol,32 (the 320 mm body phantom), the usual convention
/// for head and body protocols. The simulated series is axial with contiguous rotations (table increment = total collimation), so the
/// pitch is 1 and CTDIvol = CTDIw; Spiral Pitch Factor is not written (axial).
/// </summary>
public static class SimulationDose
{
    /// <summary>The bowtie whose scans report CTDIvol,16.</summary>
    public const string HeadBowtie = "head";

    /// <summary>Axial pitch of the simulated series (contiguous rotations).</summary>
    private const double AxialPitch = 1.0;

    private const double MsPerSecond = 1000.0;

    /// <summary>The CTDI phantom whose CTDIvol a scan with <paramref name="bowtie"/> reports.</summary>
    public static CtdiPhantomSize PhantomFor(string bowtie) =>
        string.Equals(bowtie, HeadBowtie, StringComparison.OrdinalIgnoreCase) ? CtdiPhantomSize.Head16 : CtdiPhantomSize.Body32;

    /// <summary>The dose fields of <paramref name="request"/>; the CTDI table comes from <paramref name="cache"/> or one dose run (about 15 s).</summary>
    public static SimulationDoseInfo For(CtAcquisitionRequest request, INormalisedCtdiCache cache, CtdiDoseOptions? options = null,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(cache);
        CtUnitParameters ct = request.Unit.Ct ?? throw new ArgumentException($"Simulated unit '{request.Unit.KeyAtVersion}' is not a CT unit.", nameof(request));
        string bowtie = ct.Bowtie(request.Bowtie).Name;
        CtdiPhantomSize phantom = PhantomFor(bowtie);
        NormalisedCtdiTable table = CtdiTables.GetOrCompute(request.Unit, [request.Kv], cache, [bowtie], [phantom], options, progress, cancellationToken);
        double rotationS = ct.Technique.RotationTimeS;
        return new SimulationDoseInfo
        {
            CtdiVol = table.Estimate(request.Kv, bowtie, phantom, request.MAs, AxialPitch),
            TubeCurrentMa = request.MAs / rotationS,
            ExposureTimeMs = rotationS * MsPerSecond,
            SingleCollimationWidthMm = ct.Detector.RowWidthAtIsocentreMm,
            TotalCollimationWidthMm = table.TotalCollimationMm,
        };
    }
}
