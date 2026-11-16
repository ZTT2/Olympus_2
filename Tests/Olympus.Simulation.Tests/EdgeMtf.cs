using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The system MTF of a reconstructed image from the edge of a centred water cylinder in air (noise off): pixel centres are binned by
/// radial distance from the edge (<see cref="BinMm"/> bins over ±<see cref="HalfRangeMm"/>) into an oversampled edge spread function,
/// its derivative is the line spread function (Hann-windowed over the range), and the MTF is the normalised modulus of its Fourier
/// transform. The cylinder (radius <see cref="RadiusMm"/>) is large enough that the edge is straight on the scale of the blur and
/// small enough to sit within about 0.1 mm of the isocentre's resolution. The result includes everything between the line integrals
/// and the pixel values: detector aperture and focal-spot blur (the projector's sub-rays), rebinning and backprojection interpolation,
/// the kernel window or the iterative method.
/// </summary>
internal sealed class EdgeMtf
{
    public const double RadiusMm = 40.0;
    public const double HalfRangeMm = 8.0;
    public const double BinMm = 0.08;
    public const double MuPerMm = 0.02; // water-like at the monoenergetic test energy
    public const double MaxLpPerCm = 14.0;

    private readonly double[] _lsf;

    private EdgeMtf(double[] lsf) => _lsf = lsf;

    /// <summary>A water cylinder of <see cref="RadiusMm"/> in air, centred, 20 mm long.</summary>
    public static PhantomDefinition Phantom(double densityScale = 1.0) => new(1, "edge-cylinder", 1, "Edge cylinder", "",
        [new PhantomModule("m", [new PhantomRegion("m/water", CylinderSpec.Circular(2.0 * RadiusMm, 20.0), "water", 1) { DensityScale = densityScale }])])
    { WorldMaterialKey = "air-dry" };

    /// <summary>
    /// Measures the MTF of slice 0 of <paramref name="image"/> (value units irrelevant) on <paramref name="grid"/>, the cylinder centred at
    /// (<paramref name="centreXMm"/>, <paramref name="centreYMm"/>) (scanner frame, mm; the isocentre by default).
    /// </summary>
    public static EdgeMtf Measure(float[] image, ReconstructionGrid grid, double centreXMm = 0.0, double centreYMm = 0.0)
    {
        int n = (int)Math.Round(2.0 * HalfRangeMm / BinMm);
        var sum = new double[n];
        var count = new int[n];
        for (int row = 0; row < grid.Matrix; row++)
            for (int col = 0; col < grid.Matrix; col++)
            {
                double x = grid.X(col) - centreXMm, y = grid.Y(row) - centreYMm, d = Math.Sqrt(x * x + y * y) - RadiusMm; // > 0 outside
                int k = (int)Math.Floor((d + HalfRangeMm) / BinMm);
                if (k < 0 || k >= n) continue;
                sum[k] += image[row * grid.Matrix + col];
                count[k]++;
            }
        // The pixel lattice leaves the odd bin empty: fill it linearly from its neighbours.
        var esf = sum.Select((s, k) => count[k] > 0 ? s / count[k] : double.NaN).ToArray();
        for (int k = 0; k < n; k++)
        {
            if (!double.IsNaN(esf[k])) continue;
            int lo = k, hi = k;
            while (lo >= 0 && double.IsNaN(esf[lo])) lo--;
            while (hi < n && double.IsNaN(esf[hi])) hi++;
            Assert.True(lo >= 0 && hi < n, "ESF range edge is empty");
            esf[k] = esf[lo] + (esf[hi] - esf[lo]) * (k - lo) / (hi - lo);
        }
        var lsf = new double[n - 1];
        for (int k = 0; k < n - 1; k++)
        {
            double r = -HalfRangeMm + (k + 1) * BinMm, w = 0.5 * (1.0 + Math.Cos(Math.PI * r / HalfRangeMm));
            lsf[k] = -(esf[k + 1] - esf[k]) / BinMm * w; // inside is higher: the LSF is the negative derivative with distance
        }
        return new EdgeMtf(lsf);
    }

    /// <summary>The MTF at <paramref name="lpPerCm"/> (1 at 0).</summary>
    public double At(double lpPerCm)
    {
        double f = lpPerCm / 10.0, re = 0.0, im = 0.0, dc = _lsf.Sum();
        for (int k = 0; k < _lsf.Length; k++)
        {
            double r = -HalfRangeMm + (k + 1) * BinMm;
            re += _lsf[k] * Math.Cos(2.0 * Math.PI * f * r);
            im += _lsf[k] * Math.Sin(2.0 * Math.PI * f * r);
        }
        return Math.Sqrt(re * re + im * im) / Math.Abs(dc);
    }

    /// <summary>The lowest frequency (lp/cm, 0.01 steps, linearly interpolated) at which the MTF has fallen to <paramref name="level"/>; NaN if it never does below <see cref="MaxLpPerCm"/>.</summary>
    public double FrequencyAt(double level)
    {
        double prevF = 0.0, prev = At(0.0);
        for (double f = 0.01; f <= MaxLpPerCm; f += 0.01)
        {
            double v = At(f);
            if (v <= level) return prevF + (prev - level) / (prev - v) * (f - prevF);
            prevF = f;
            prev = v;
        }
        return double.NaN;
    }

    /// <summary>
    /// The fan-beam line integrals of <see cref="Phantom"/> (monoenergetic 70 keV, default sub-rays) for <paramref name="g"/>, the cylinder
    /// centred at (<paramref name="offsetXMm"/>, <paramref name="offsetYMm"/>) (scanner frame, mm; the isocentre by default).
    /// </summary>
    public static Sinogram Sinogram(FanBeamGeometry g, CancellationToken ct, ProjectorOptions? options = null, double densityScale = 1.0,
        double offsetXMm = 0.0, double offsetYMm = 0.0) =>
        new AnalyticProjector(CompiledPhantom.Compile(Phantom(densityScale), PhantomPlacement.Default with { OffsetXMm = offsetXMm, OffsetYMm = offsetYMm }),
            PhantomMaterialLibrary.BuiltIn, g, ProjectorSpectrum.Monoenergetic(70.0, g.Channels), options ?? new ProjectorOptions()).Project([0.0], ct);
}
