using System;
using System.Threading;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The dose and acquisition fields of a simulated acquisition (plan 5.4b) for <see cref="DicomSimulationWriter"/>: CTDIvol from the
/// one CTDI cache that the set-up's instant CTDIvol also reads (<see cref="SimulationDoseTables"/>: one dose run per unit, grid kV and
/// bowtie, cached on disk; the same interpolation, so the tags equal the set-up's number) labelled with its phantom, the tube current, the exposure time of one rotation and the collimation. The phantom follows the bowtie: the head
/// bowtie reports CTDIvol,16 (the 160 mm head phantom), every other bowtie CTDIvol,32 (the 320 mm body phantom), the usual convention
/// for head and body protocols. The simulated series is axial with contiguous rotations (table increment = total collimation), so the
/// pitch is 1 and CTDIvol = CTDIw; Spiral Pitch Factor is not written (axial).
/// </summary>
public static class SimulationDose
{
    /// <summary>The bowtie whose scans report CTDIvol,16.</summary>
    public const string HeadBowtie = SimulationDoseTables.HeadBowtie;

    private const double MsPerSecond = 1000.0;

    /// <summary>The CTDI phantom whose CTDIvol a scan with <paramref name="bowtie"/> reports.</summary>
    public static CtdiPhantomSize PhantomFor(string bowtie) => SimulationDoseTables.PhantomFor(bowtie);

    /// <summary>The dose fields of <paramref name="request"/>; the CTDI table comes from <paramref name="cache"/> or one dose run (about 15 s).</summary>
    public static SimulationDoseInfo For(CtAcquisitionRequest request, INormalisedCtdiCache cache, CtdiDoseOptions? options = null,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(cache);
        CtUnitParameters ct = request.Unit.Ct ?? throw new ArgumentException($"Simulated unit '{request.Unit.KeyAtVersion}' is not a CT unit.", nameof(request));
        string bowtie = ct.Bowtie(request.Bowtie).Name;
        double normalised = SimulationDoseTables.Normalised(request.Unit, request.Kv, bowtie, cache, options, progress, cancellationToken);
        double rotationS = ct.Technique.RotationTimeS;
        return new SimulationDoseInfo
        {
            CtdiVol = SimulationDoseTables.Estimate(normalised, bowtie, request.MAs),
            TubeCurrentMa = request.MAs / rotationS,
            ExposureTimeMs = rotationS * MsPerSecond,
            SingleCollimationWidthMm = ct.Detector.RowWidthAtIsocentreMm,
            TotalCollimationWidthMm = options?.TotalCollimationMm ?? CtdiDose.TotalCollimationMm(request.Unit),
        };
    }
}
