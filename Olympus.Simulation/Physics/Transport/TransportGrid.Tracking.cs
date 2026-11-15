using System.Runtime.CompilerServices;
using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Physics.Transport;

public sealed partial class TransportGrid
{
    /// <summary>Step past a block face so the next lookup lands in the next block, mm.</summary>
    private const double FaceNudgeMm = 1e-7;

    /// <summary>Clips the line p + t·u, t ∈ [tLo, tHi], to the grid box; false when it misses.</summary>
    public bool Clip(Vec3 p, Vec3 u, double tLo, double tHi, out double t0, out double t1)
    {
        Vec3 lo = MinCornerMm, hi = MaxCornerMm;
        t0 = tLo;
        t1 = tHi;
        return Slab(p.X, u.X, lo.X, hi.X, ref t0, ref t1) && Slab(p.Y, u.Y, lo.Y, hi.Y, ref t0, ref t1)
            && Slab(p.Z, u.Z, lo.Z, hi.Z, ref t0, ref t1) && t0 < t1;
    }

    /// <summary>
    /// Woodcock (delta) tracking from <paramref name="p"/> (inside the grid or on its surface) along unit <paramref name="u"/>, with
    /// <paramref name="muPerDensity"/> = (μ/ρ)_m(E)·0.1 per material (1/mm per g/cm³). Returns true at a real collision (position
    /// in <paramref name="p"/>, voxel in <paramref name="voxel"/>) and false when the photon leaves the grid.
    /// </summary>
    internal bool Track(ref Vec3 p, Vec3 u, ReadOnlySpan<double> muPerDensity, ref TransportRandom rng, out int voxel)
    {
        double h = VoxelMm, bh = BlockVoxels * h;
        int m = Materials.Count;
        while (true)
        {
            double fx = (p.X - MinCornerMm.X) / h, fy = (p.Y - MinCornerMm.Y) / h, fz = (p.Z - MinCornerMm.Z) / h;
            if (fx < 0 || fy < 0 || fz < 0 || fx >= Nx || fy >= Ny || fz >= Nz) { voxel = -1; return false; }
            int bx = (int)fx / BlockVoxels, by = (int)fy / BlockVoxels, bz = (int)fz / BlockVoxels;
            double tExit = FaceDistance(p.X, u.X, MinCornerMm.X + bx * bh, MinCornerMm.X + Math.Min((bx + 1) * BlockVoxels, Nx) * h);
            tExit = Math.Min(tExit, FaceDistance(p.Y, u.Y, MinCornerMm.Y + by * bh, MinCornerMm.Y + Math.Min((by + 1) * BlockVoxels, Ny) * h));
            tExit = Math.Min(tExit, FaceDistance(p.Z, u.Z, MinCornerMm.Z + bz * bh, MinCornerMm.Z + Math.Min((bz + 1) * BlockVoxels, Nz) * h));
            int b = bx + BlocksX * (by + BlocksY * bz);
            double maj = 0.0;
            if (!_blockEmpty[b])
                for (int s = 0; s < m; s++) maj += _blockMaxDensity[b * m + s] * muPerDensity[s];
            if (!(maj > 0.0))
            {
                p += u * (tExit + FaceNudgeMm);
                continue;
            }
            double step = -Math.Log(rng.Next()) / maj;
            if (step >= tExit)
            {
                p += u * (tExit + FaceNudgeMm);
                continue;
            }
            p += u * step;
            int ix = Math.Clamp((int)((p.X - MinCornerMm.X) / h), bx * BlockVoxels, Math.Min((bx + 1) * BlockVoxels, Nx) - 1);
            int iy = Math.Clamp((int)((p.Y - MinCornerMm.Y) / h), by * BlockVoxels, Math.Min((by + 1) * BlockVoxels, Ny) - 1);
            int iz = Math.Clamp((int)((p.Z - MinCornerMm.Z) / h), bz * BlockVoxels, Math.Min((bz + 1) * BlockVoxels, Nz) - 1);
            int v = ix + Nx * (iy + Ny * iz);
            if (rng.Next() * maj <= VoxelMu(v, muPerDensity))
            {
                voxel = v;
                return true;
            }
        }
    }

    /// <summary>
    /// Adds to <paramref name="arealDensity"/> each material's areal density (g/cm²) along the segment <paramref name="a"/> →
    /// <paramref name="b"/> (Amanatides–Woo voxel march).
    /// </summary>
    internal void ArealDensity(Vec3 a, Vec3 b, Span<double> arealDensity)
    {
        Vec3 d = b - a;
        double len = d.Length;
        if (!(len > 0.0)) return;
        Vec3 u = d * (1.0 / len);
        if (!Clip(a, u, 0.0, len, out double t0, out double t1)) return;
        double h = VoxelMm, tm = t0 + Math.Min(0.5 * (t1 - t0), 1e-6);
        Vec3 p = a + u * tm;
        int ix = Math.Clamp((int)Math.Floor((p.X - MinCornerMm.X) / h), 0, Nx - 1);
        int iy = Math.Clamp((int)Math.Floor((p.Y - MinCornerMm.Y) / h), 0, Ny - 1);
        int iz = Math.Clamp((int)Math.Floor((p.Z - MinCornerMm.Z) / h), 0, Nz - 1);
        int sx = u.X > 0 ? 1 : -1, sy = u.Y > 0 ? 1 : -1, sz = u.Z > 0 ? 1 : -1;
        double tmx = NextFace(a.X, u.X, MinCornerMm.X, ix, h), tmy = NextFace(a.Y, u.Y, MinCornerMm.Y, iy, h), tmz = NextFace(a.Z, u.Z, MinCornerMm.Z, iz, h);
        double tdx = u.X != 0 ? h / Math.Abs(u.X) : double.PositiveInfinity;
        double tdy = u.Y != 0 ? h / Math.Abs(u.Y) : double.PositiveInfinity;
        double tdz = u.Z != 0 ? h / Math.Abs(u.Z) : double.PositiveInfinity;
        double t = t0;
        int idx = ix + Nx * (iy + Ny * iz), nxy = Nx * Ny;
        while (true)
        {
            double tn = Math.Min(tmx, Math.Min(tmy, tmz)), end = Math.Min(tn, t1);
            AddVoxel(idx, end - t, arealDensity);
            if (tn >= t1) return;
            t = tn;
            if (tn == tmx) { ix += sx; if ((uint)ix >= (uint)Nx) return; tmx += tdx; idx += sx; }
            else if (tn == tmy) { iy += sy; if ((uint)iy >= (uint)Ny) return; tmy += tdy; idx += sy * Nx; }
            else { iz += sz; if ((uint)iz >= (uint)Nz) return; tmz += tdz; idx += sz * nxy; }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddVoxel(int voxel, double lengthMm, Span<double> arealDensity)
    {
        int c = _composition[voxel];
        if (c < 0) return;
        double lcm = lengthMm * CmPerMm;
        int o = c * SlotsPerVoxel, n = _compCount[c];
        for (int s = 0; s < n; s++) arealDensity[_compMaterial[o + s]] += _compDensity[o + s] * lcm;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double FaceDistance(double p, double u, double lo, double hi)
    {
        if (u > 0) return (hi - p) / u;
        if (u < 0) return (lo - p) / u;
        return double.PositiveInfinity;
    }

    private static double NextFace(double a, double u, double min, int i, double h) =>
        u > 0 ? (min + (i + 1) * h - a) / u : u < 0 ? (min + i * h - a) / u : double.PositiveInfinity;

    private static bool Slab(double p, double u, double lo, double hi, ref double t0, ref double t1)
    {
        if (u == 0.0) return p >= lo && p <= hi;
        double a = (lo - p) / u, b = (hi - p) / u;
        if (a > b) (a, b) = (b, a);
        if (a > t0) t0 = a;
        if (b < t1) t1 = b;
        return t0 < t1;
    }
}
