namespace Olympus.Simulation.Physics.Radiography;

/// <summary>
/// Traces every pixel ray of a planar radiograph through an anatomy and reports, per pixel, the per-material chord lengths:
/// <see cref="RadiographTracer"/> for exact mesh solids, <see cref="VoxelRadiographTracer"/> for a labelled voxel grid.
/// </summary>
public interface IRadiographTracer
{
    /// <summary>The materials met, in the index order of the callback's spans (the world material is not among them).</summary>
    IReadOnlyList<string> MaterialKeys { get; }

    /// <summary>The world material (outside the anatomy and between its parts).</summary>
    string WorldMaterialKey { get; }

    /// <summary>Traces every pixel of <paramref name="geometry"/> and calls <paramref name="sink"/> once per pixel; returns a work count for timing reports.</summary>
    long TraceAll(ProjectionGeometry geometry, RadiographTracer.PixelSink sink, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default);
}
