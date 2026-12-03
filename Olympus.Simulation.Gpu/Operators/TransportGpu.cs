using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Gpu.Operators;

/// <summary>
/// The GPU twin of <see cref="CpuPhotonTransport"/>'s Monte Carlo (step 7.4): <see cref="CtScatterSimulation.Run(TransportGrid, Olympus.Simulation.Physics.Ct.FanBeamGeometry, int, double, Func{double, Olympus.Simulation.Physics.Xray.XraySpectrum}, ScatterResponse, ulong, CtScatterOptions?, Func{ArcScatterDetector, ScatterAcceptance}?, IProgress{double}?, CancellationToken, ScatterKernelTable?, double, ScatterBatchRunnerFactory?)"/>
/// with its batches transported by Shaders/transport.wgsl (<see cref="MonteCarloScatter"/>'s algorithm in f32, the same Philox streams
/// per view, batch and history), so the stopping rule, the smoothing (ratio smoothing included) and the noise proxy are the CPU's own.
/// The kernel model and kernel-table generation run on the CPU twin, as does a request the shader does not cover (uncollided tallies,
/// more than <see cref="MaxForcedBins"/> forced-detection bins, more than <see cref="MaxMaterials"/> materials, or an acceptance that is
/// not the anti-scatter grid's geometric limit).
/// </summary>
public sealed partial class TransportGpu(GpuDeviceFactory gpu, IPhotonTransport cpu) : GpuOperator<IPhotonTransport>(gpu, cpu), IPhotonTransport
{
    /// <summary>Most materials in a transport grid the shader can run (anatomy grids carry about 40).</summary>
    public const int MaxMaterials = 64;

    /// <summary>
    /// Most materials for which the GPU is used. Up to this many the shader caches every material's attenuation per energy (the
    /// CT phantoms); above it the shader is correct (statistical parity on a 40-material anatomy grid) but measured several times
    /// slower than the CPU on an RTX 5080 (2026-12-03), so such grids run on the CPU twin until that is understood (backlog).
    /// </summary>
    public const int GpuPreferredMaterials = 16;

    /// <summary>Most forced-detection bins per collision drawn by partial shuffle (the shader's sparse permutation holds 2k entries); all bins always work.</summary>
    public const int MaxForcedBins = 16;

    private IGpuPipeline? _main, _clear, _kat;

    /// <summary>Histories transported by the last estimate.</summary>
    public long LastHistories { get; private set; }

    /// <summary>The longest submit of the last estimate, ms (dispatch to queue idle; the plan's limit is 50 ms).</summary>
    public double LastLongestSubmitMs { get; private set; }

    /// <summary>
    /// Safety-guard events of the last estimate (a flight dropped past 65 536 block steps, a rejection sampler stopped past 1 024
    /// tries, a score clamped below 2^64 units); 0 in a healthy run.
    /// </summary>
    public long LastGuardEvents { get; private set; }

    /// <inheritdoc />
    public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Func<CtScatterResult> onCpu = () => Cpu.Estimate(request, progress, cancellationToken);
        if (!Supports(request)) return OnCpu(onCpu);
        TransportGrid grid = TransportGrid.FromPhantom(request.Phantom, request.Materials, request.VoxelMm, 0, cancellationToken);
        if (grid.Materials.Count > GpuPreferredMaterials) return OnCpu(onCpu);
        return Run(progress, p =>
        {
            ResetStats();
            return CtScatterSimulation.Run(grid, request.Geometry, request.Rows, request.RowWidthMm, request.SpectrumAtFanAngle, request.Response, request.Seed,
                request.Options, request.Acceptance, p, cancellationToken, request.Table, request.SliceThicknessMm,
                (views, seed, options) => new Batches(this, grid, views, seed, options, request.Acceptance is null ? null : request.AcceptanceGrid));
        }, p => Cpu.Estimate(request, p, cancellationToken));
    }

    /// <inheritdoc />
    /// <remarks>
    /// Kernel tables are generated on the CPU twin (a cached, one-off Monte Carlo per unit and field): by design, not a fallback, so the
    /// call does not make a scatter stage whose Monte Carlo ran on the GPU read CPU.
    /// </remarks>
    public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken cancellationToken) =>
        OnCpuByDesign(() => Cpu.KernelTable(spec, progress, cancellationToken));

    /// <summary>
    /// A runner of the GPU transport for <paramref name="views"/> (one CT scatter run's sparse views; their grid is <paramref name="grid"/>),
    /// for tests: it holds the device until disposed and must be used under <see cref="GpuDeviceFactory"/>'s gate like the operator.
    /// </summary>
    internal Batches Runner(TransportGrid grid, IReadOnlyList<MonteCarloScatter> views, ulong seed, CtScatterOptions options, AntiScatterGrid? acceptanceGrid) =>
        new Batches(this, grid, views, seed, options, acceptanceGrid);

    /// <summary>The Philox4x32-10 blocks of the shader for (c0, c1, c2, c3, k0, k1) sextets, four words per sextet (the known-answer check of the streams).</summary>
    internal uint[] PhiloxBlocks(uint[] sextets)
    {
        ArgumentNullException.ThrowIfNull(sextets);
        IGpuDevice device = Gpu.Device;
        lock (Gpu.Gate)
        {
            _kat ??= GpuPipelineCache.Get(device, "transport.wgsl", "kat", "olympus-transport-kat");
            int n = sextets.Length / 6;
            using IGpuBuffer input = device.CreateBuffer((ulong)sextets.Length * sizeof(uint), "transport-kat-in");
            using IGpuBuffer output = device.CreateBuffer((ulong)n * 4 * sizeof(uint), "transport-kat-out");
            device.Upload<uint>(input, sextets);
            device.Dispatch(_kat, [new GpuBinding(3, output), new GpuBinding(4, input)], (uint)((n + 63) / 64));
            var blocks = new uint[n * 4];
            device.Download<uint>(output, blocks);
            return blocks;
        }
    }

    /// <summary>Clears <see cref="LastHistories"/>, <see cref="LastLongestSubmitMs"/> and <see cref="LastGuardEvents"/>.</summary>
    internal void ResetStats()
    {
        LastHistories = 0;
        LastLongestSubmitMs = 0;
        LastGuardEvents = 0;
    }

    /// <summary>True when the shader covers <paramref name="request"/> (before the grid is built).</summary>
    private static bool Supports(ScatterRequest request)
    {
        MonteCarloScatterOptions t = request.Options.Transport;
        return request.Model == ScatterModel.MonteCarlo && !t.TallyUncollided && t.HistoriesPerBatch >= 1 && t.ForcedDetectionBins is >= 1 and <= MaxForcedBins
            && (request.Acceptance is null || request.AcceptanceGrid is not null) && TransportGrid.SlotsPerVoxel == SlotsPerVoxel;
    }

    /// <summary>(material, density) slots per voxel the shader reads (its SLOTS).</summary>
    private const int SlotsPerVoxel = 4;

    private IGpuPipeline MainPipeline() => _main ??= GpuPipelineCache.Get(Gpu.Device, "transport.wgsl", "main", "olympus-transport");

    private IGpuPipeline ClearPipeline() => _clear ??= GpuPipelineCache.Get(Gpu.Device, "transport.wgsl", "clear", "olympus-transport-clear");
}
