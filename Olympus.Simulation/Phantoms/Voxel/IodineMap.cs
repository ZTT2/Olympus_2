using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// The iodine of a voxel phantom (D217): mg I per mL in every voxel of its <see cref="CtVoxelVolume"/>'s grid, stored in steps of
/// <see cref="StepMgPerMl"/> (0.001 mg/mL, 0.03 HU at 120 kV; at most 65.5 mg/mL). The volume's CT numbers include the iodine:
/// <see cref="SourceHuPerMgPerMl"/> (HU per mg/mL at the volume's source kV, under the anchors' spectrum) says how much of each voxel's CT
/// number is iodine, so its tissue (water and bone basis) is HU − k·c. Made by <see cref="ContrastPhases"/>; projected as a third basis by
/// <see cref="Physics.Ct.VoxelProjector"/>.
/// </summary>
public sealed class IodineMap
{
    /// <summary>The concentration step of <see cref="Steps"/>, mg/mL.</summary>
    public const double StepMgPerMl = 0.001;

    public IodineMap(int nx, int ny, int nz, double sourceHuPerMgPerMl, ushort[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(nx), "Every dimension needs at least one voxel.");
        if (!(sourceHuPerMgPerMl > 0)) throw new ArgumentOutOfRangeException(nameof(sourceHuPerMgPerMl), "The HU per mg/mL must be positive.");
        if (steps.LongLength != (long)nx * ny * nz) throw new ArgumentException("The values do not match the dimensions.", nameof(steps));
        Nx = nx; Ny = ny; Nz = nz; SourceHuPerMgPerMl = sourceHuPerMgPerMl; Steps = steps;
    }

    public int Nx { get; }
    public int Ny { get; }
    public int Nz { get; }

    /// <summary>HU that 1 mg/mL adds to the volume's CT numbers (at its source kV, under the voxel anchors' spectrum).</summary>
    public double SourceHuPerMgPerMl { get; }

    /// <summary>The concentration of every voxel in steps of <see cref="StepMgPerMl"/>, slice-major (k, j, i) like the volume.</summary>
    public ushort[] Steps { get; }

    /// <summary>True when the map fits <paramref name="volume"/>'s grid.</summary>
    public bool Fits(CtVoxelVolume volume) => volume is not null && volume.Nx == Nx && volume.Ny == Ny && volume.Nz == Nz;

    /// <summary>mg/mL of voxel (i, j, k); 0 outside the grid.</summary>
    public double At(int i, int j, int k) =>
        (uint)i < (uint)Nx && (uint)j < (uint)Ny && (uint)k < (uint)Nz ? Steps[((long)k * Ny + j) * Nx + i] * StepMgPerMl : 0.0;

    /// <summary>mg/mL at <paramref name="p"/> (phantom frame) on <paramref name="volume"/>'s grid, trilinear like <see cref="CtVoxelVolume.Sample"/>.</summary>
    public double Sample(CtVoxelVolume volume, Vec3 p)
    {
        ArgumentNullException.ThrowIfNull(volume);
        double x = (p.X - volume.OriginMm.X) / volume.DxMm, y = (p.Y - volume.OriginMm.Y) / volume.DyMm, z = (p.Z - volume.OriginMm.Z) / volume.DzMm;
        int i0 = (int)Math.Floor(x), j0 = (int)Math.Floor(y), k0 = (int)Math.Floor(z);
        double fx = x - i0, fy = y - j0, fz = z - k0, sum = 0.0;
        for (int dk = 0; dk < 2; dk++)
        {
            double wz = dk == 0 ? 1 - fz : fz;
            if (wz == 0) continue;
            for (int dj = 0; dj < 2; dj++)
            {
                double wy = dj == 0 ? 1 - fy : fy;
                if (wy == 0) continue;
                for (int di = 0; di < 2; di++)
                {
                    double wx = di == 0 ? 1 - fx : fx;
                    if (wx == 0) continue;
                    sum += wx * wy * wz * At(i0 + di, j0 + dj, k0 + dk);
                }
            }
        }
        return sum;
    }

    private string? _contentHash;

    /// <summary>SHA-256 (hex) of the grid, the HU per mg/mL and every value: the cache keys use it. Computed once.</summary>
    public string ContentHash => _contentHash ??= ComputeHash();

    private string ComputeHash()
    {
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        sha.AppendData(System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant($"{Nx},{Ny},{Nz};{SourceHuPerMgPerMl:R};")));
        sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Steps.AsSpan()));
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
