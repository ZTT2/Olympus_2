using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;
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

    /// <summary>
    /// The back end the operator's latest call actually ran on, whichever stage or job made it: <see cref="Backend"/>, except for a GPU twin
    /// whose call fell back to the CPU (device lost mid-job, or a request the GPU does not cover). A diagnostic only: the fingerprint
    /// records the calls made inside each stage (<see cref="ComputeCallLog"/>), never this value, which can be another stage's.
    /// </summary>
    ComputeBackend LastCallBackend => Backend;

    /// <summary>The API of the latest call, matching <see cref="LastCallBackend"/>.</summary>
    string LastCallApi => Api;
}

/// <summary>Inputs of a forward projection: the placed phantom, its materials, the gantry, the detected spectrum and the detector rows.</summary>
public sealed record ForwardProjectionRequest(CompiledPhantom Phantom, PhantomMaterialLibrary Materials, FanBeamGeometry Geometry,
    ProjectorSpectrum Spectrum, ProjectorOptions Options, IReadOnlyList<double> RowZMm)
{
    /// <summary>
    /// A patient-derived voxel phantom to project instead of <see cref="Phantom"/>'s regions (<see cref="Physics.Ct.VoxelProjector"/>), with
    /// its phantom-to-scanner transform; null for an analytic phantom.
    /// </summary>
    public VoxelBase? Voxel { get; init; }
}

/// <summary>A voxel phantom (<see cref="Phantoms.Voxel.CtVoxelVolume"/>) and where it sits in the scanner.</summary>
public sealed record VoxelBase(Phantoms.Voxel.CtVoxelVolume Volume, Geometry.Transform3 PhantomToScanner)
{
    /// <summary>
    /// The slice profile to weight on the basis images (D178): each requested row is then a slice centre, and its basis images are the
    /// weighted sum of the rows at its offsets before the one projection. Null: each row is projected as it is.
    /// </summary>
    public VoxelRowProfile? Profile { get; init; }

    /// <summary>The water path hardening the anchor tissues' spectrum (<see cref="Physics.Ct.VoxelProjector"/>, D208); 100 mm unless set.</summary>
    public double AnchorHardeningWaterMm { get; init; } = Physics.Ct.CtNumberReference.HardeningWaterMm;

    /// <summary>The volume's iodine, projected as its own material (D217); null: iodine is water and bone as the CT numbers say.</summary>
    public Phantoms.Voxel.IodineMap? Iodine { get; init; }
}

/// <summary>Row offsets from a slice centre (mm) and their weights (summing to 1).</summary>
public sealed record VoxelRowProfile(IReadOnlyList<double> OffsetsMm, IReadOnlyList<double> Weights);

/// <summary>Noise-free primary projections (line integrals).</summary>
public interface IForwardProjector : IComputeOperator
{
    /// <summary>Projects every view and channel for the request's rows.</summary>
    Sinogram Project(ForwardProjectionRequest request, IProgress<double>? progress, CancellationToken cancellationToken);
}

/// <summary>The scatter model of the scatter stage (a physics option): none, kernel superposition, or Monte Carlo photon transport.</summary>
public enum ScatterModel
{
    /// <summary>No scatter (the stage is skipped).</summary>
    Off,

    /// <summary>Scatter kernel superposition (<see cref="KernelScatter"/>): the faster option.</summary>
    Kernel,

    /// <summary>Monte Carlo photon transport (<see cref="CtScatterSimulation"/>): the Realistic default.</summary>
    MonteCarlo,
}

/// <summary>
/// Inputs of one rotation's scatter estimate: the phantom placed with the rotation centre at z = 0, its materials, the gantry, the field
/// (rows × row width at the isocentre), the beam after the bowtie by fan angle, the detector response, the anti-scatter grid of each
/// coarse detector (none when null), the model and its settings, the transport voxel (mm), the seed and the kernel table (Kernel model,
/// or the Monte Carlo's ratio smoothing).
/// </summary>
public sealed record ScatterRequest(CompiledPhantom Phantom, PhantomMaterialLibrary Materials, FanBeamGeometry Geometry, int Rows, double RowWidthMm,
    Func<double, XraySpectrum> SpectrumAtFanAngle, ScatterResponse Response, Func<ArcScatterDetector, ScatterAcceptance>? Acceptance, ScatterModel Model,
    CtScatterOptions Options, double VoxelMm, ulong Seed, ScatterKernelTable? Table)
{
    /// <summary>The reconstructed slice thickness, mm, whose scatter noise the stopping rule's proxy predicts (0 = thin slices).</summary>
    public double SliceThicknessMm { get; init; }

    /// <summary>
    /// The anti-scatter grid that <see cref="Acceptance"/> models as <see cref="GridAcceptance"/> (null when there is none or the acceptance
    /// is another function): a GPU twin, which cannot call <see cref="Acceptance"/>, evaluates the same geometric limit from it, and runs
    /// on the CPU when an acceptance comes without it.
    /// </summary>
    public AntiScatterGrid? AcceptanceGrid { get; init; }

    /// <summary>
    /// The transport grid, already placed with the rotation centre at z = 0 (a voxel phantom's, <see cref="TransportGrid.FromCtVoxels"/>,
    /// D218); null: the operator rasterises <see cref="Phantom"/> at <see cref="VoxelMm"/>.
    /// </summary>
    public TransportGrid? Grid { get; init; }
}

/// <summary>
/// A planar radiograph's Monte Carlo scatter (Sim Rad DX, D181): batches 0 … <paramref name="Batches"/> − 1 of <paramref name="Scatter"/>
/// under <paramref name="Seed"/> (view 0), summed into one tally.
/// </summary>
public sealed record PlanarScatterRequest(MonteCarloScatter Scatter, ulong Seed, int Batches)
{
    /// <summary>
    /// The focused grid that <paramref name="Scatter"/>'s acceptance evaluates (<see cref="FocusedGridAcceptance.At"/>; null when there is
    /// none or the acceptance is another function): a GPU twin, which cannot call the acceptance, evaluates the same table from it, and
    /// runs on the CPU when an acceptance comes without it.
    /// </summary>
    public FocusedGridAcceptance? AcceptanceGrid { get; init; }

    /// <summary>The run on the CPU (<see cref="MonteCarloScatter.Run"/>).</summary>
    public ScatterTally RunOnCpu(CancellationToken cancellationToken) => Scatter.Run(Seed, 0, Batches, cancellationToken);
}

/// <summary>Scatter (Phase 5): the coarse scatter estimate of one rotation, and the unit's scatter kernel tables (for the Kernel model and the correction).</summary>
public interface IPhotonTransport : IComputeOperator
{
    /// <summary>
    /// The Monte Carlo scatter of a planar radiograph (Sim Rad DX, D181): the summed tally of <paramref name="request"/>'s batches. Every
    /// operator runs it on the CPU (<see cref="PlanarScatterRequest.RunOnCpu"/>) unless it overrides this (the GPU twin).
    /// </summary>
    ScatterTally Planar(PlanarScatterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.RunOnCpu(cancellationToken);
    }

    /// <summary>The scatter-to-blank ratio and primary transmission on the coarse detector at sparse views for <paramref name="request"/>.</summary>
    CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>The kernel table of <paramref name="spec"/> (cached by the operator; generated by Monte Carlo when missing, reporting 0–1 to <paramref name="progress"/>).</summary>
    ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken cancellationToken);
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

/// <summary>Ordered-subset SART of rebinned half-turn parallel projections (<see cref="OsSart"/>): 1/mm per slice, row and column.</summary>
public interface IOsSartReconstructor : IComputeOperator
{
    /// <summary>Reconstructs every row of <paramref name="data"/> with <paramref name="settings"/>.</summary>
    float[] Reconstruct(ParallelSinogram data, ReconstructionGrid grid, OsSartSettings settings, IProgress<double>? progress, CancellationToken cancellationToken);
}

/// <summary>Backprojection of filtered parallel projections onto an image grid (1/mm).</summary>
public interface IBackprojector : IComputeOperator
{
    /// <summary>Backprojects every row of <paramref name="filtered"/>; values per slice, row, column.</summary>
    float[] Backproject(ParallelSinogram filtered, ReconstructionGrid grid, IProgress<double>? progress, CancellationToken cancellationToken);
}
