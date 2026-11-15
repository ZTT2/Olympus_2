using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Compute;

/// <summary>What every compute operator reports for the run fingerprint.</summary>
public interface IComputeOperator
{
    /// <summary>Operator name, e.g. "analytic-projector".</summary>
    string Name { get; }

    /// <summary>Operator version; a change invalidates cached results of its stage.</summary>
    string Version { get; }

    /// <summary>Back end it runs on.</summary>
    ComputeBackend Backend { get; }

    /// <summary>The API it uses, e.g. "managed .NET (TPL)".</summary>
    string Api { get; }

    /// <summary>True for a placeholder that a later phase replaces.</summary>
    bool IsPlaceholder { get; }
}

/// <summary>Inputs of a forward projection: the placed phantom, its materials, the gantry, the detected spectrum and the detector rows.</summary>
public sealed record ForwardProjectionRequest(CompiledPhantom Phantom, PhantomMaterialLibrary Materials, FanBeamGeometry Geometry,
    ProjectorSpectrum Spectrum, ProjectorOptions Options, IReadOnlyList<double> RowZMm);

/// <summary>Noise-free primary projections (line integrals).</summary>
public interface IForwardProjector : IComputeOperator
{
    /// <summary>Projects every view and channel for the request's rows.</summary>
    Sinogram Project(ForwardProjectionRequest request, IProgress<double>? progress, CancellationToken cancellationToken);
}

/// <summary>Scatter by photon transport (Phase 5); returns the primary-plus-scatter line integrals.</summary>
public interface IPhotonTransport : IComputeOperator
{
    /// <summary>Adds scatter to <paramref name="primary"/> for the phantom and beam of <paramref name="request"/>.</summary>
    Sinogram AddScatter(Sinogram primary, ForwardProjectionRequest request, IProgress<double>? progress, CancellationToken cancellationToken);
}

/// <summary>Inputs of the detector stage: the beam, the gantry, the detector and the anti-scatter grid (none when null).</summary>
public sealed record DetectorRequest(CtBeam Beam, FanBeamGeometry Geometry, EnergyIntegratingDetector Detector, AntiScatterGrid? Grid);

/// <summary>The detected signal: the noise-free line integrals and the detector's photon and quanta tables (<see cref="DetectorQuanta"/>).</summary>
public sealed record DetectedSinogram(Sinogram Mean, DetectorQuanta Quanta);

/// <summary>
/// Detector response: the energy weighting is already in the projector's spectrum (<see cref="DetectorQuanta.DetectedSpectrum"/>) and
/// the aperture and focal-spot blur in its sub-rays (<see cref="Blur"/>); this stage adds the photon and quanta tables the noise needs.
/// </summary>
public interface IDetectorResponse : IComputeOperator
{
    /// <summary>The detected signal of <paramref name="signal"/> for the detector of <paramref name="request"/>.</summary>
    DetectedSinogram Apply(Sinogram signal, DetectorRequest request, CancellationToken cancellationToken);
}

/// <summary>Quantum and electronic noise on the detected line integrals (<see cref="QuantumNoise"/>).</summary>
public interface INoiseOperator : IComputeOperator
{
    /// <summary>A noisy copy of <paramref name="signal"/>'s mean; deterministic for a seed and independent of the thread count.</summary>
    Sinogram Apply(DetectedSinogram signal, NoiseSettings settings, CancellationToken cancellationToken);
}

/// <summary>Backprojection of filtered parallel projections onto an image grid (1/mm).</summary>
public interface IBackprojector : IComputeOperator
{
    /// <summary>Backprojects every row of <paramref name="filtered"/>; values per slice, row, column.</summary>
    float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken);
}
