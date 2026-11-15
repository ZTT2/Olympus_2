using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Rng;

namespace Olympus.Simulation.Compute;

/// <summary>Shared description of the managed CPU operators.</summary>
public abstract class CpuOperator : IComputeOperator
{
    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public abstract string Version { get; }

    /// <inheritdoc />
    public ComputeBackend Backend => ComputeBackend.Cpu;

    /// <inheritdoc />
    public string Api => $"managed .NET {Environment.Version} (TPL)";

    /// <inheritdoc />
    public virtual bool IsPlaceholder => false;
}

/// <summary>The CPU forward projector: <see cref="AnalyticProjector"/>.</summary>
public sealed class CpuForwardProjector(int maxThreads) : CpuOperator, IForwardProjector
{
    /// <inheritdoc />
    public override string Name => "analytic-projector";

    /// <inheritdoc />
    public override string Version => "1";

    /// <inheritdoc />
    public Sinogram Project(ForwardProjectionRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var options = request.Options with { MaxDegreeOfParallelism = maxThreads };
        return new AnalyticProjector(request.Phantom, request.Materials, request.Geometry, request.Spectrum, options)
            .Project(request.RowZMm, progress, cancellationToken);
    }
}

/// <summary>Placeholder photon transport: no scatter (Phase 5 adds Monte Carlo scatter).</summary>
public sealed class PassThroughPhotonTransport : CpuOperator, IPhotonTransport
{
    /// <inheritdoc />
    public override string Name => "no-scatter";

    /// <inheritdoc />
    public override string Version => "0";

    /// <inheritdoc />
    public override bool IsPlaceholder => true;

    /// <inheritdoc />
    public Sinogram AddScatter(Sinogram primary, ForwardProjectionRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(1.0);
        return primary;
    }
}

/// <summary>Placeholder detector response: ideal detector (Phase 5 adds blur and cross-talk).</summary>
public sealed class PassThroughDetectorResponse : CpuOperator, IDetectorResponse
{
    /// <inheritdoc />
    public override string Name => "ideal-detector";

    /// <inheritdoc />
    public override string Version => "0";

    /// <inheritdoc />
    public override bool IsPlaceholder => true;

    /// <inheritdoc />
    public Sinogram Apply(Sinogram signal, CancellationToken cancellationToken) => signal;
}

/// <summary>
/// Placeholder quantum noise (Phase 5 replaces it): counts N = N₀·exp(−p) with N₀ per channel from the request; the noisy count is
/// N + √N·z (the Gaussian approximation of Poisson, z standard normal by Box–Muller from a Philox stream per row and view), floored at
/// <see cref="MinimumCounts"/>, and p' = −ln(N'/N₀). Deterministic for a seed and independent of the thread count.
/// </summary>
public sealed class PlaceholderQuantumNoise(int maxThreads) : CpuOperator, INoiseOperator
{
    /// <summary>Smallest noisy count kept (avoids the log of zero), photons.</summary>
    public const double MinimumCounts = 0.5;

    /// <inheritdoc />
    public override string Name => "placeholder-gaussian-quantum-noise";

    /// <inheritdoc />
    public override string Version => "0";

    /// <inheritdoc />
    public override bool IsPlaceholder => true;

    /// <inheritdoc />
    public Sinogram Apply(Sinogram signal, NoiseRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(request);
        if (request.UnattenuatedPhotonsPerChannel.Count != signal.Channels)
            throw new ArgumentException("One unattenuated photon count per channel is needed.", nameof(request));
        Sinogram output = signal.Clone();
        int views = signal.Views, channels = signal.Channels;
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        Parallel.For(0, signal.RowZMm.Count * views, po, rv =>
        {
            var rng = new PhiloxStream(request.Seed, (ulong)rv);
            long start = (long)rv * channels;
            for (int c = 0; c < channels; c++)
            {
                double n0 = request.UnattenuatedPhotonsPerChannel[c];
                double n = n0 * Math.Exp(-signal.Values[start + c]);
                double z = Math.Sqrt(-2.0 * Math.Log(rng.NextDouble())) * Math.Cos(2.0 * Math.PI * rng.NextDouble());
                double noisy = Math.Max(n + Math.Sqrt(n) * z, MinimumCounts);
                output.Values[start + c] = (float)-Math.Log(noisy / n0);
            }
        });
        return output;
    }
}

/// <summary>The CPU backprojector: <see cref="PixelDrivenBackprojection"/>.</summary>
public sealed class CpuBackprojector(int maxThreads) : CpuOperator, IBackprojector
{
    /// <inheritdoc />
    public override string Name => "pixel-driven-linear";

    /// <inheritdoc />
    public override string Version => "1";

    /// <inheritdoc />
    public float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken) =>
        PixelDrivenBackprojection.Backproject(filtered, grid, maxThreads, progress, cancellationToken);
}
