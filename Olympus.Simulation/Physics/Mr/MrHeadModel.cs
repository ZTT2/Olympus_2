namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// The anatomy an MR study images: a regular grid in scanner LPS coordinates (+x patient left, +y posterior, +z superior; B0
/// along +z) holding, for each tissue key of the tissue library, the volume fraction of that tissue in each voxel (0–255 for
/// 0–1). Fuzzy tissue maps (BrainWeb) and labelled real-anatomy grids both fit; a crisp label grid has one fraction of 255 per
/// voxel. Fractions of a voxel need not sum exactly to 255; signal is the fraction-weighted sum, so a shortfall is air.
/// </summary>
public sealed class MrHeadModel
{
    private readonly byte[][] _fractions;

    /// <summary>A model of <paramref name="nx"/> × <paramref name="ny"/> × <paramref name="nz"/> cubic voxels of <paramref name="spacingMm"/>, voxel (0,0,0) centred at <paramref name="originMm"/>.</summary>
    public MrHeadModel(int nx, int ny, int nz, double spacingMm, (double X, double Y, double Z) originMm, IReadOnlyList<string> tissueKeys, byte[][] fractions)
    {
        if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(nx), "The grid must have voxels.");
        if (!(spacingMm > 0)) throw new ArgumentOutOfRangeException(nameof(spacingMm), spacingMm, "The spacing must be positive.");
        ArgumentNullException.ThrowIfNull(tissueKeys);
        ArgumentNullException.ThrowIfNull(fractions);
        if (tissueKeys.Count != fractions.Length) throw new ArgumentException("One fraction map per tissue key.", nameof(fractions));
        if (tissueKeys.Distinct().Count() != tissueKeys.Count) throw new ArgumentException("Tissue keys must be distinct.", nameof(tissueKeys));
        long n = (long)nx * ny * nz;
        foreach (byte[] f in fractions)
            if (f is null || f.LongLength != n) throw new ArgumentException("Each fraction map must hold nx·ny·nz values.", nameof(fractions));
        Nx = nx; Ny = ny; Nz = nz; SpacingMm = spacingMm; OriginMm = originMm; TissueKeys = tissueKeys.ToArray(); _fractions = fractions;
    }

    /// <summary>Voxels along x.</summary>
    public int Nx { get; }

    /// <summary>Voxels along y.</summary>
    public int Ny { get; }

    /// <summary>Voxels along z.</summary>
    public int Nz { get; }

    /// <summary>Voxel edge in mm.</summary>
    public double SpacingMm { get; }

    /// <summary>Centre of voxel (0,0,0) in LPS mm.</summary>
    public (double X, double Y, double Z) OriginMm { get; }

    /// <summary>The tissue keys, in the order of the fraction maps.</summary>
    public IReadOnlyList<string> TissueKeys { get; }

    /// <summary>The fraction map (0–255) of tissue <paramref name="tissue"/>, x fastest.</summary>
    public ReadOnlySpan<byte> Fractions(int tissue) => _fractions[tissue];

    /// <summary>The map itself, for a derived model that shares the maps it does not change (<see cref="MrLesions"/>); never written.</summary>
    internal byte[] SharedFractions(int tissue) => _fractions[tissue];

    /// <summary>Index of a voxel.</summary>
    public long Index(int x, int y, int z) => ((long)z * Ny + y) * Nx + x;

    /// <summary>
    /// Trilinear volume fraction (0–1) of tissue <paramref name="tissue"/> at an LPS point; 0 outside the grid.
    /// </summary>
    public double FractionAt(int tissue, double xMm, double yMm, double zMm)
    {
        double gx = (xMm - OriginMm.X) / SpacingMm, gy = (yMm - OriginMm.Y) / SpacingMm, gz = (zMm - OriginMm.Z) / SpacingMm;
        int x0 = (int)Math.Floor(gx), y0 = (int)Math.Floor(gy), z0 = (int)Math.Floor(gz);
        double fx = gx - x0, fy = gy - y0, fz = gz - z0;
        byte[] f = _fractions[tissue];
        double sum = 0;
        for (int dz = 0; dz < 2; dz++)
        {
            int z = z0 + dz;
            if ((uint)z >= (uint)Nz) continue;
            double wz = dz == 0 ? 1 - fz : fz;
            for (int dy = 0; dy < 2; dy++)
            {
                int y = y0 + dy;
                if ((uint)y >= (uint)Ny) continue;
                double wy = dy == 0 ? 1 - fy : fy;
                for (int dx = 0; dx < 2; dx++)
                {
                    int x = x0 + dx;
                    if ((uint)x >= (uint)Nx) continue;
                    double wx = dx == 0 ? 1 - fx : fx;
                    sum += wz * wy * wx * f[Index(x, y, z)];
                }
            }
        }
        return sum / 255.0;
    }

    /// <summary>
    /// Adds the trilinear fraction (0–1) of every tissue at an LPS point, times <paramref name="weight"/>, to
    /// <paramref name="sums"/> (one entry per tissue). Points outside the grid add nothing.
    /// </summary>
    public void AccumulateFractions(double xMm, double yMm, double zMm, double weight, Span<double> sums)
    {
        double gx = (xMm - OriginMm.X) / SpacingMm, gy = (yMm - OriginMm.Y) / SpacingMm, gz = (zMm - OriginMm.Z) / SpacingMm;
        int x0 = (int)Math.Floor(gx), y0 = (int)Math.Floor(gy), z0 = (int)Math.Floor(gz);
        if (x0 < -1 || y0 < -1 || z0 < -1 || x0 >= Nx || y0 >= Ny || z0 >= Nz) return;
        double fx = gx - x0, fy = gy - y0, fz = gz - z0;
        Span<long> index = stackalloc long[8];
        Span<double> w = stackalloc double[8];
        int count = 0;
        for (int dz = 0; dz < 2; dz++)
        {
            int z = z0 + dz;
            if ((uint)z >= (uint)Nz) continue;
            for (int dy = 0; dy < 2; dy++)
            {
                int y = y0 + dy;
                if ((uint)y >= (uint)Ny) continue;
                for (int dx = 0; dx < 2; dx++)
                {
                    int x = x0 + dx;
                    if ((uint)x >= (uint)Nx) continue;
                    index[count] = Index(x, y, z);
                    w[count++] = weight / 255.0 * (dz == 0 ? 1 - fz : fz) * (dy == 0 ? 1 - fy : fy) * (dx == 0 ? 1 - fx : fx);
                }
            }
        }
        for (int t = 0; t < _fractions.Length; t++)
        {
            byte[] f = _fractions[t];
            double sum = 0;
            for (int c = 0; c < count; c++) sum += w[c] * f[index[c]];
            sums[t] += sum;
        }
    }

    /// <summary>
    /// This model averaged over blocks of <paramref name="factor"/>³ voxels (for the susceptibility field map, which needs a
    /// coarser grid than imaging). Edge blocks average what they hold.
    /// </summary>
    public MrHeadModel Downsampled(int factor)
    {
        if (factor < 1) throw new ArgumentOutOfRangeException(nameof(factor), factor, "The factor must be at least 1.");
        if (factor == 1) return this;
        int nx = (Nx + factor - 1) / factor, ny = (Ny + factor - 1) / factor, nz = (Nz + factor - 1) / factor;
        var maps = new byte[_fractions.Length][];
        Parallel.For(0, _fractions.Length, t =>
        {
            byte[] src = _fractions[t];
            var dst = new byte[(long)nx * ny * nz];
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        int sum = 0, count = 0;
                        for (int k = z * factor; k < Math.Min(Nz, (z + 1) * factor); k++)
                            for (int j = y * factor; j < Math.Min(Ny, (y + 1) * factor); j++)
                                for (int i = x * factor; i < Math.Min(Nx, (x + 1) * factor); i++) { sum += src[Index(i, j, k)]; count++; }
                        dst[((long)z * ny + y) * nx + x] = (byte)((sum + count / 2) / count);
                    }
            maps[t] = dst;
        });
        double shift = (factor - 1) * SpacingMm / 2;
        return new MrHeadModel(nx, ny, nz, SpacingMm * factor, (OriginMm.X + shift, OriginMm.Y + shift, OriginMm.Z + shift), TissueKeys, maps);
    }
}
