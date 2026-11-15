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

/// <summary>Detector response (blur, afterglow, cross-talk; Phase 5).</summary>
public interface IDetectorResponse : IComputeOperator
{
    /// <summary>Applies the detector response to <paramref name="signal"/>.</summary>
    Sinogram Apply(Sinogram signal, CancellationToken cancellationToken);
}

/// <summary>Inputs of the noise operator: unattenuated photons per channel per view, and the seed.</summary>
public sealed record NoiseRequest(IReadOnlyList<double> UnattenuatedPhotonsPerChannel, ulong Seed);

/// <summary>Quantum (and later electronic) noise on line integrals.</summary>
public interface INoiseOperator : IComputeOperator
{
    /// <summary>A noisy copy of <paramref name="signal"/>; deterministic for a seed.</summary>
    Sinogram Apply(Sinogram signal, NoiseRequest request, CancellationToken cancellationToken);
}

/// <summary>Backprojection of filtered parallel projections onto an image grid (1/mm).</summary>
public interface IBackprojector : IComputeOperator
{
    /// <summary>Backprojects every row of <paramref name="filtered"/>; values per slice, row, column.</summary>
    float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken);
}
