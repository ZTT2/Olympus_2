using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Filtered backprojection of a fan-beam sinogram: <see cref="FanToParallelRebinning"/>, then <see cref="RampFilter"/> with the
/// kernel's window (<see cref="IKernelWindow"/>: a generic kernel, or a Siemens-style kernel's calibration), then a backprojector
/// (by default <see cref="PixelDrivenBackprojection"/>). The result is the linear attenuation
/// relative to the air calibration (1/mm), per slice, row (+y) and column (+x) of the grid.
/// </summary>
public static class Fbp
{
    /// <summary>Default display field of view for the ACR phantom, mm.</summary>
    public const double DefaultFieldOfViewMm = 250.0;

    /// <summary>Weight of each stage in the reported progress: rebinning, filtering, backprojection.</summary>
    private const double RebinShare = 0.1, FilterShare = 0.2;

    /// <summary>Reconstructs every row of <paramref name="fan"/> onto <paramref name="grid"/> (1/mm).</summary>
    public static float[] ReconstructMu(Sinogram fan, FanBeamGeometry geometry, IKernelWindow kernel, ReconstructionGrid grid,
        IBackprojector? backprojector = null, int maxThreads = 0, IProgress<double>? progress = null, CancellationToken cancellationToken = default,
        RebinInterpolation rebinning = RebinInterpolation.Linear, int filteredUpsampling = 1)
    {
        ParallelSinogram parallel = FanToParallelRebinning.Rebin(fan, geometry, maxThreads, cancellationToken, rebinning);
        progress?.Report(RebinShare);
        ParallelSinogram filtered = RampFilter.Apply(parallel, kernel, maxThreads, cancellationToken, filteredUpsampling);
        progress?.Report(RebinShare + FilterShare);
        IProgress<double>? inner = progress is null ? null : new ScaledProgress(progress, RebinShare + FilterShare, 1.0 - RebinShare - FilterShare);
        return backprojector is null
            ? PixelDrivenBackprojection.Backproject(filtered, grid, maxThreads, inner, cancellationToken)
            : backprojector.Backproject(filtered, grid, inner, cancellationToken);
    }
}

/// <summary>Maps a sub-task's 0–1 progress onto [offset, offset + span] of an outer progress, synchronously (no context capture).</summary>
public sealed class ScaledProgress(IProgress<double> outer, double offset, double span) : IProgress<double>
{
    /// <inheritdoc />
    public void Report(double value) => outer.Report(offset + span * Math.Clamp(value, 0.0, 1.0));
}
