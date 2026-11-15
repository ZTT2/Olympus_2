using Olympus.Simulation.Physics.Ct;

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

/// <summary>The CPU detector stage: builds the <see cref="DetectorQuanta"/> tables (the mean signal passes through unchanged).</summary>
public sealed class CpuDetectorResponse(int maxThreads) : CpuOperator, IDetectorResponse
{
    /// <inheritdoc />
    public override string Name => "energy-integrating-detector";

    /// <inheritdoc />
    public override string Version => "1";

    /// <inheritdoc />
    public DetectedSinogram Apply(Sinogram signal, DetectorRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return new DetectedSinogram(signal, DetectorQuanta.Build(request.Beam, request.Geometry, request.Detector, request.Grid, maxThreads));
    }
}

/// <summary>The CPU noise operator: <see cref="QuantumNoise"/> (Poisson quantum noise with a Gaussian approximation at high counts, plus electronic noise).</summary>
public sealed class CpuQuantumNoise(int maxThreads) : CpuOperator, INoiseOperator
{
    /// <inheritdoc />
    public override string Name => "poisson-quantum-electronic-noise";

    /// <inheritdoc />
    public override string Version => "1";

    /// <inheritdoc />
    public Sinogram Apply(DetectedSinogram signal, NoiseSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return QuantumNoise.Apply(signal.Mean, signal.Quanta, settings, maxThreads, cancellationToken);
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
