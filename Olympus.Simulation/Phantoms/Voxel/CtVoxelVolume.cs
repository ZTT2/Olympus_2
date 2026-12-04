using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// A real patient's anatomy as CT numbers on a regular grid: the base of a patient-derived voxel phantom.
/// Voxel centres are at <c>Origin + (i·Dx, j·Dy, k·Dz)</c> in the phantom frame (+x the display right for head-first supine,
/// +y anterior, +z towards the head; mm); values are HU as the source scanner measured them at <see cref="SourceKv"/>, laid out
/// slice (k), row (j), column (i). Outside the grid is air.
/// </summary>
public sealed class CtVoxelVolume
{
    /// <summary>The CT number of air outside the grid.</summary>
    public const short AirHu = -1000;

    public CtVoxelVolume(string key, int version, int nx, int ny, int nz, double dxMm, double dyMm, double dzMm, Vec3 originMm,
        double sourceKv, short[] hu)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(hu);
        if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(nx), "Every dimension needs at least one voxel.");
        if (!(dxMm > 0) || !(dyMm > 0) || !(dzMm > 0)) throw new ArgumentOutOfRangeException(nameof(dxMm), "Voxel sizes must be positive.");
        if (!(sourceKv > 0)) throw new ArgumentOutOfRangeException(nameof(sourceKv), "The source tube voltage must be positive.");
        if (hu.LongLength != (long)nx * ny * nz) throw new ArgumentException("The values do not match the dimensions.", nameof(hu));
        Key = key; Version = version; Nx = nx; Ny = ny; Nz = nz; DxMm = dxMm; DyMm = dyMm; DzMm = dzMm; OriginMm = originMm;
        SourceKv = sourceKv; Hu = hu;
    }

    /// <summary>Key of the volume, e.g. "cq500-ct-98-head".</summary>
    public string Key { get; }

    /// <summary>Version; a rebuilt volume gets a new one.</summary>
    public int Version { get; }

    /// <summary>"key@version".</summary>
    public string KeyAtVersion => $"{Key}@{Version}";

    public int Nx { get; }
    public int Ny { get; }
    public int Nz { get; }
    public double DxMm { get; }
    public double DyMm { get; }
    public double DzMm { get; }

    /// <summary>Centre of voxel (0, 0, 0), phantom frame, mm.</summary>
    public Vec3 OriginMm { get; }

    /// <summary>The tube voltage the source scan was acquired at (its CT numbers belong to that spectrum), kV.</summary>
    public double SourceKv { get; }

    /// <summary>The CT numbers, slice-major (k, j, i).</summary>
    public short[] Hu { get; }

    private string? _contentHash;

    /// <summary>
    /// SHA-256 (hex) of the grid and every CT number: the cache keys use it, so an edited volume (a lesion painted in) never reuses
    /// another's results under the same key. Computed once.
    /// </summary>
    public string ContentHash => _contentHash ??= ComputeHash();

    private string ComputeHash()
    {
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        string header = FormattableString.Invariant($"{Nx},{Ny},{Nz};{DxMm:R},{DyMm:R},{DzMm:R};{OriginMm.X:R},{OriginMm.Y:R},{OriginMm.Z:R};{SourceKv:R};");
        sha.AppendData(System.Text.Encoding.UTF8.GetBytes(header));
        sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Hu.AsSpan()));
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
    /// <summary>The box the voxels cover (phantom frame).</summary>
    public Box3 Bounds => new(
        new Vec3(OriginMm.X - DxMm / 2, OriginMm.Y - DyMm / 2, OriginMm.Z - DzMm / 2),
        new Vec3(OriginMm.X + (Nx - 0.5) * DxMm, OriginMm.Y + (Ny - 0.5) * DyMm, OriginMm.Z + (Nz - 0.5) * DzMm));

    /// <summary>The CT number at <paramref name="p"/> (phantom frame), trilinear between voxel centres; air outside the grid.</summary>
    public double Sample(Vec3 p)
    {
        double x = (p.X - OriginMm.X) / DxMm, y = (p.Y - OriginMm.Y) / DyMm, z = (p.Z - OriginMm.Z) / DzMm;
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

    /// <summary>The CT number of voxel (i, j, k); air outside the grid.</summary>
    public short At(int i, int j, int k) =>
        (uint)i < (uint)Nx && (uint)j < (uint)Ny && (uint)k < (uint)Nz ? Hu[((long)k * Ny + j) * Nx + i] : AirHu;

    /// <summary>
    /// Slices <paramref name="k0"/> to <paramref name="k0"/> + <paramref name="count"/> − 1 as a volume of their own: same key, version and
    /// voxel size, the origin moved to slice <paramref name="k0"/> (so every voxel keeps its place in the phantom frame), its own content
    /// hash. The volume itself when the slab is all of it. A scan of part of a long body projects only this (D231).
    /// </summary>
    public CtVoxelVolume Slab(int k0, int count)
    {
        if (k0 < 0 || count < 1 || k0 + count > Nz) throw new ArgumentOutOfRangeException(nameof(k0), "The slab must lie inside the volume.");
        if (k0 == 0 && count == Nz) return this;
        long plane = (long)Nx * Ny;
        var hu = new short[plane * count];
        Array.Copy(Hu, k0 * plane, hu, 0, hu.LongLength);
        return new CtVoxelVolume(Key, Version, Nx, Ny, count, DxMm, DyMm, DzMm, new Vec3(OriginMm.X, OriginMm.Y, OriginMm.Z + k0 * DzMm), SourceKv, hu);
    }

    /// <summary>
    /// A copy of this volume with its slices from <paramref name="k0"/> on replaced by <paramref name="slab"/>'s (same columns and rows):
    /// a part painted on its own (<see cref="Slab"/>, then a painter) put back (D231).
    /// </summary>
    public CtVoxelVolume WithSlab(int k0, CtVoxelVolume slab)
    {
        ArgumentNullException.ThrowIfNull(slab);
        if (slab.Nx != Nx || slab.Ny != Ny) throw new ArgumentException("The slab's columns and rows must match the volume's.", nameof(slab));
        if (k0 < 0 || k0 + slab.Nz > Nz) throw new ArgumentOutOfRangeException(nameof(k0), "The slab must lie inside the volume.");
        long plane = (long)Nx * Ny;
        var hu = (short[])Hu.Clone();
        Array.Copy(slab.Hu, 0, hu, k0 * plane, slab.Hu.LongLength);
        return new CtVoxelVolume(Key, Version, Nx, Ny, Nz, DxMm, DyMm, DzMm, OriginMm, SourceKv, hu);
    }
}
