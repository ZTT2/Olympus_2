using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Raster;

/// <summary>
/// A regular voxel grid: <see cref="OriginMm"/> is the CENTRE of voxel (0, 0, 0), <see cref="SpacingMm"/> the voxel size, and voxel
/// (i, j, k) spans its centre ± spacing/2. Voxels are stored x fastest, then y, then z: index = i + Nx (j + Ny k).
/// </summary>
public sealed record VoxelGridGeometry(Vec3 OriginMm, Vec3 SpacingMm, int Nx, int Ny, int Nz)
{
    /// <summary>Number of voxels.</summary>
    public long VoxelCount => (long)Nx * Ny * Nz;

    /// <summary>Volume of one voxel, mm³.</summary>
    public double VoxelVolumeMm3 => SpacingMm.X * SpacingMm.Y * SpacingMm.Z;

    /// <summary>A grid of cubic voxels of <paramref name="spacingMm"/> that covers <paramref name="box"/> (whole voxels, centred on the box).</summary>
    public static VoxelGridGeometry Covering(Box3 box, double spacingMm)
    {
        int Count(double lo, double hi) => Math.Max(1, (int)Math.Ceiling((hi - lo) / spacingMm - 1e-9));
        int nx = Count(box.Min.X, box.Max.X), ny = Count(box.Min.Y, box.Max.Y), nz = Count(box.Min.Z, box.Max.Z);
        Vec3 centre = (box.Min + box.Max) * 0.5;
        var origin = new Vec3(centre.X - (nx - 1) * spacingMm / 2.0, centre.Y - (ny - 1) * spacingMm / 2.0, centre.Z - (nz - 1) * spacingMm / 2.0);
        return new VoxelGridGeometry(origin, new Vec3(spacingMm, spacingMm, spacingMm), nx, ny, nz);
    }

    /// <summary>Linear index of voxel (i, j, k).</summary>
    public int Index(int i, int j, int k) => i + Nx * (j + Ny * k);

    /// <summary>Centre of voxel (i, j, k), mm.</summary>
    public Vec3 VoxelCentre(int i, int j, int k) =>
        new(OriginMm.X + i * SpacingMm.X, OriginMm.Y + j * SpacingMm.Y, OriginMm.Z + k * SpacingMm.Z);

    /// <summary>Throws when a size is not positive or the grid is too large for one array (≤ int.MaxValue voxels).</summary>
    public void Validate()
    {
        if (Nx < 1 || Ny < 1 || Nz < 1) throw new ArgumentOutOfRangeException(nameof(Nx), "Grid dimensions must be at least 1.");
        if (!(SpacingMm.X > 0 && SpacingMm.Y > 0 && SpacingMm.Z > 0)) throw new ArgumentOutOfRangeException(nameof(SpacingMm), "Spacing must be positive.");
        if (VoxelCount > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(Nx), VoxelCount, "Too many voxels for one grid.");
    }
}
