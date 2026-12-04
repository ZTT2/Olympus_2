using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;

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

    /// <summary>The API of managed CPU work: every CPU operator's, and the pipeline's own (a stage whose work ran outside any operator call).</summary>
    public static string ManagedApi => $"managed .NET {Environment.Version} (TPL)";

    /// <inheritdoc />
    public string Api => ManagedApi;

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
        if (request.Voxel is { } voxel)
        {
            Sinogram s = new VoxelProjector(voxel.Volume, voxel.PhantomToScanner, request.Geometry, request.Spectrum, request.Materials, maxThreads,
                    voxel.AnchorHardeningWaterMm, voxel.Iodine)
                .Project(request.RowZMm, cancellationToken, voxel.Profile);
            progress?.Report(1.0);
            return s;
        }
        return new AnalyticProjector(request.Phantom, request.Materials, request.Geometry, request.Spectrum, options)
            .Project(request.RowZMm, progress, cancellationToken);
    }
}

/// <summary>
/// The CPU photon transport: builds the coarse <see cref="TransportGrid"/> of the placed phantom and runs the Monte Carlo
/// (<see cref="CtScatterSimulation.Run"/>) or the kernel estimate (<see cref="CtScatterSimulation.Kernel"/>); kernel tables come from
/// <paramref name="kernels"/> (generated with the spec's <see cref="ScatterKernelSpec.GenerationSeed"/> when missing).
/// </summary>
public sealed class CpuPhotonTransport(int maxThreads, IScatterKernelCache kernels) : CpuOperator, IPhotonTransport
{
    /// <inheritdoc />
    public override string Name => "woodcock-forced-detection-scatter";

    /// <inheritdoc />
    public override string Version => "1";

    /// <inheritdoc />
    public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        TransportGrid grid = request.Grid ?? TransportGrid.FromPhantom(request.Phantom, request.Materials, request.VoxelMm, maxThreads, cancellationToken);
        CtScatterOptions o = request.Options with { Transport = request.Options.Transport with { MaxDegreeOfParallelism = maxThreads } };
        return request.Model switch
        {
            ScatterModel.MonteCarlo => CtScatterSimulation.Run(grid, request.Geometry, request.Rows, request.RowWidthMm, request.SpectrumAtFanAngle,
                request.Response, request.Seed, o, request.Acceptance, progress, cancellationToken, request.Table, request.SliceThicknessMm),
            ScatterModel.Kernel => CtScatterSimulation.Kernel(grid, request.Geometry, request.Rows, request.RowWidthMm, request.SpectrumAtFanAngle,
                request.Response, request.Table ?? throw new ArgumentException("The Kernel model needs a kernel table.", nameof(request)), o,
                request.Acceptance, progress, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Model, "No scatter to estimate."),
        };
    }

    /// <inheritdoc />
    public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return KernelScatter.GetOrGenerate(spec with { Transport = spec.Transport with { MaxDegreeOfParallelism = maxThreads } }, kernels, progress,
            cancellationToken);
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

/// <summary>The CPU OS-SART: <see cref="OsSart"/> with the parallel Joseph pair <see cref="ParallelJosephProjector"/>, in double.</summary>
public sealed class CpuOsSart(int maxThreads) : CpuOperator, IOsSartReconstructor
{
    /// <inheritdoc />
    public override string Name => "os-sart-joseph";

    /// <inheritdoc />
    public override string Version => "1";

    /// <inheritdoc />
    public float[] Reconstruct(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings, IProgress<double>? progress, CancellationToken cancellationToken) =>
        OsSart.ReconstructMu(data, grid, settings, maxThreads, progress, cancellationToken);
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
