using Olympus.Simulation.Numerics;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// The static field offset that tissue magnetic susceptibility puts on B0, by the Fourier dipole method (Salomir et al.,
/// Concepts Magn Reson B 2003;19:26-34; Marques and Bowtell, Concepts Magn Reson B 2005;25:65-78): with B0 along the grid's
/// +z axis, δB/B0 = F⁻¹{ (1/3 − kz²/|k|²) · F{Δχ} }, which includes the Lorentz-sphere correction. Δχ is each voxel's volume
/// susceptibility minus <paramref name="backgroundPpm"/> (air around the head), so the zero padding outside the grid matches
/// the surroundings. The k = 0 term is set to 0: the uniform part of the offset is what the scanner's frequency adjustment
/// removes (<see cref="RemoveMean"/> does that over the imaged tissue). Grids are padded by <c>margin</c> voxels per side and up
/// to powers of two; the transform is periodic, so a copy of the object sits one padded period away and adds a small error that
/// falls off as the inverse cube of that distance.
/// </summary>
public static class SusceptibilityField
{
    /// <summary>
    /// δB/B0 in ppm for each voxel of an <paramref name="nx"/> × <paramref name="ny"/> × <paramref name="nz"/> grid of volume
    /// susceptibilities <paramref name="chiPpm"/> (SI ppm, x fastest) with voxel sizes in mm.
    /// </summary>
    public static float[] RelativeFieldPpm(
        ReadOnlySpan<float> chiPpm, int nx, int ny, int nz, double dxMm, double dyMm, double dzMm,
        double backgroundPpm = 0.36, int margin = 16, int maxDop = -1, CancellationToken cancellationToken = default)
    {
        if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(nx), "The grid must have at least one voxel per axis.");
        if ((long)nx * ny * nz != chiPpm.Length) throw new ArgumentException("chiPpm must hold nx·ny·nz values.", nameof(chiPpm));
        if (!(dxMm > 0 && dyMm > 0 && dzMm > 0)) throw new ArgumentOutOfRangeException(nameof(dxMm), "Voxel sizes must be positive.");
        if (margin < 0) throw new ArgumentOutOfRangeException(nameof(margin), margin, "The margin cannot be negative.");
        int px = PaddedLength(nx, margin), py = PaddedLength(ny, margin), pz = PaddedLength(nz, margin);
        long total = (long)px * py * pz;
        if (total > 1L << 28) throw new ArgumentException($"The padded grid ({px} × {py} × {pz}) is too large.", nameof(chiPpm));
        int ox = (px - nx) / 2, oy = (py - ny) / 2, oz = (pz - nz) / 2;

        var re = new double[total];
        var im = new double[total];
        for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
            {
                int src = (z * ny + y) * nx;
                long dst = ((long)(z + oz) * py + y + oy) * px + ox;
                for (int x = 0; x < nx; x++) re[dst + x] = chiPpm[src + x] - backgroundPpm;
            }

        var options = new ParallelOptions { MaxDegreeOfParallelism = maxDop, CancellationToken = cancellationToken };
        Transform3D(re, im, px, py, pz, inverse: false, options);

        // Multiply by the dipole kernel. Frequencies in cycles per mm; the kernel only needs their ratios.
        Parallel.For(0, pz, options, z =>
        {
            double kz = Frequency(z, pz, dzMm);
            for (int y = 0; y < py; y++)
            {
                double ky = Frequency(y, py, dyMm);
                long row = ((long)z * py + y) * px;
                for (int x = 0; x < px; x++)
                {
                    double kx = Frequency(x, px, dxMm);
                    double k2 = kx * kx + ky * ky + kz * kz;
                    double d = k2 == 0 ? 0 : 1.0 / 3.0 - kz * kz / k2;
                    re[row + x] *= d;
                    im[row + x] *= d;
                }
            }
        });

        Transform3D(re, im, px, py, pz, inverse: true, options);

        var field = new float[chiPpm.Length];
        for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
            {
                int dst = (z * ny + y) * nx;
                long src = ((long)(z + oz) * py + y + oy) * px + ox;
                for (int x = 0; x < nx; x++) field[dst + x] = (float)re[src + x];
            }
        return field;
    }

    /// <summary>
    /// Subtracts the mean of <paramref name="fieldPpm"/> over the voxels where <paramref name="mask"/> is true (the scanner's
    /// centre-frequency adjustment on the imaged tissue) and returns the mean removed.
    /// </summary>
    public static double RemoveMean(Span<float> fieldPpm, ReadOnlySpan<bool> mask)
    {
        if (mask.Length != fieldPpm.Length) throw new ArgumentException("The mask must match the field.", nameof(mask));
        double sum = 0;
        long count = 0;
        for (int i = 0; i < fieldPpm.Length; i++)
            if (mask[i]) { sum += fieldPpm[i]; count++; }
        if (count == 0) return 0;
        float mean = (float)(sum / count);
        for (int i = 0; i < fieldPpm.Length; i++) fieldPpm[i] -= mean;
        return mean;
    }

    /// <summary>The off-resonance frequency in Hz of a relative offset <paramref name="ppm"/> at <paramref name="fieldTesla"/> (¹H, γ/2π = 42.577 MHz/T).</summary>
    public static double OffResonanceHz(double ppm, double fieldTesla) => ppm * 1e-6 * ProtonGyromagneticHzPerTesla * fieldTesla;

    /// <summary>The proton gyromagnetic ratio γ/2π in Hz/T (CODATA 2018, shielded proton in water rounded: 42.577 478 MHz/T).</summary>
    public const double ProtonGyromagneticHzPerTesla = 42.577478e6;

    internal static int PaddedLength(int n, int margin)
    {
        int need = n + 2 * margin, p = 1;
        while (p < need) p <<= 1;
        return p;
    }

    private static double Frequency(int i, int n, double spacingMm) => (i < (n + 1) / 2 ? i : i - n) / (n * spacingMm);

    private static void Transform3D(double[] re, double[] im, int px, int py, int pz, bool inverse, ParallelOptions options)
    {
        // Along x: rows are contiguous.
        Parallel.For(0, py * pz, options, r =>
        {
            long start = (long)r * px;
            Fft.Transform(re.AsSpan((int)start, px), im.AsSpan((int)start, px), inverse);
        });
        // Along y and z: gather each line into a scratch buffer.
        TransformStrided(re, im, px, py, pz, axis: 1, inverse, options);
        TransformStrided(re, im, px, py, pz, axis: 2, inverse, options);
    }

    private static void TransformStrided(double[] re, double[] im, int px, int py, int pz, int axis, bool inverse, ParallelOptions options)
    {
        int n = axis == 1 ? py : pz;
        long stride = axis == 1 ? px : (long)px * py;
        int lines = axis == 1 ? px * pz : px * py;
        Parallel.For(0, lines, options,
            () => (new double[n], new double[n]),
            (line, _, buf) =>
            {
                long start = axis == 1
                    ? (long)(line / px) * px * py + line % px
                    : line;
                var (lr, li) = buf;
                for (int i = 0; i < n; i++) { lr[i] = re[start + i * stride]; li[i] = im[start + i * stride]; }
                Fft.Transform(lr, li, inverse);
                for (int i = 0; i < n; i++) { re[start + i * stride] = lr[i]; im[start + i * stride] = li[i]; }
                return buf;
            },
            _ => { });
    }
}
