using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// The scatter of a voxel phantom (D218): the scatter stage and its correction run as for an analytic phantom, on a transport grid made
/// once per run from the phantom's CT numbers and organ labels (<see cref="TransportGrid.FromCtVoxels"/> at
/// <see cref="ScatterVoxelMm"/>, the tissue map <see cref="VoxelTissueMap"/>) and moved along z to each rotation's centre; the kernel
/// tables follow the grid's own object length (<see cref="Physics.Ct.KernelScatter.ObjectExtent(TransportGrid)"/>). The grid covers the
/// whole body, so photons scattered far along z are transported as they are on a mesh phantom.
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>The voxel phantom's tissue map settings of <paramref name="run"/> (part of its scatter key).</summary>
    private static string VoxelScatterText(RunContext run) => run.VoxelTissue().KeyText;

    private sealed partial class RunContext
    {
        private TransportGrid? _voxelGrid;

        /// <summary>The tissue map settings of the voxel phantom: its labels and its iodine (D217).</summary>
        public VoxelTissueOptions VoxelTissue() => new() { Labels = Request.VoxelLabels, Iodine = Request.VoxelIodine };

        /// <summary>The voxel phantom's transport grid in the scanner frame (made once per run).</summary>
        public TransportGrid VoxelTransportGrid() => _voxelGrid ??= TransportGrid.FromCtVoxels(
            Request.VoxelBase ?? throw new InvalidOperationException("The run has no voxel phantom."), Request.Placement.ToTransform(), ScatterVoxelMm,
            VoxelTissue(), _owner._maxThreads, CancellationToken);

        /// <summary>The voxel phantom's transport grid with the rotation centre <paramref name="centreZMm"/> at z = 0.</summary>
        public TransportGrid VoxelGridAt(double centreZMm) => VoxelTransportGrid().ShiftedZ(-centreZMm);
    }
}
