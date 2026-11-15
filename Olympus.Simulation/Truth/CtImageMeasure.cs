using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Truth;

/// <summary>Statistics of the pixels of one circular ROI: mean and sample SD (HU) and how many pixel centres fell inside it.</summary>
public sealed record RoiReading(double MeanHu, double SdHu, int Pixels);

/// <summary>
/// Image measurements on a reconstructed CT volume in the scanner frame (mm), promoted from the Phase 5 validation helpers so the
/// Ground truth tab and the physics tests measure the same way: circular ROIs (pixel centres strictly inside the radius), the SD of a
/// noisy-minus-noise-free difference, and bilinear sampling.
/// </summary>
public static class CtImageMeasure
{
    /// <summary>Scanner-frame x (mm) of column <paramref name="column"/>.</summary>
    public static double X(CtImageVolume volume, int column)
    {
        ArgumentNullException.ThrowIfNull(volume);
        return volume.FirstPixelCentreMm.X + column * volume.PixelSpacingMm;
    }

    /// <summary>Scanner-frame y (mm) of row <paramref name="row"/>.</summary>
    public static double Y(CtImageVolume volume, int row)
    {
        ArgumentNullException.ThrowIfNull(volume);
        return volume.FirstPixelCentreMm.Y + row * volume.PixelSpacingMm;
    }

    /// <summary>The slice whose centre is <paramref name="zMm"/> (within 10⁻⁶ mm); throws when there is none.</summary>
    public static int SliceAt(CtImageVolume volume, double zMm) =>
        NearestSlice(volume, zMm, ExactSliceToleranceMm) ?? throw new ArgumentException($"No slice at z = {zMm} mm.", nameof(zMm));

    /// <summary>Tolerance of <see cref="SliceAt"/>, mm (slice centres are stored as doubles).</summary>
    private const double ExactSliceToleranceMm = 1e-6;

    /// <summary>The slice whose centre is nearest <paramref name="zMm"/>, or null when none lies within <paramref name="toleranceMm"/>.</summary>
    public static int? NearestSlice(CtImageVolume volume, double zMm, double toleranceMm)
    {
        ArgumentNullException.ThrowIfNull(volume);
        int? best = null;
        double bestDistance = double.MaxValue;
        for (int s = 0; s < volume.SliceCount; s++)
        {
            double d = Math.Abs(volume.SliceCentresZMm[s] - zMm);
            if (d <= toleranceMm && d < bestDistance) (best, bestDistance) = (s, d);
        }
        return best;
    }

    /// <summary>Mean and SD of the pixels of <paramref name="slice"/> whose centre lies within <paramref name="radiusMm"/> of (x, y); NaN with 0 pixels when empty.</summary>
    public static RoiReading Roi(CtImageVolume volume, int slice, double xMm, double yMm, double radiusMm)
    {
        ArgumentNullException.ThrowIfNull(volume);
        double sum = 0, sum2 = 0;
        int n = 0;
        foreach ((int row, int col) in Pixels(volume, xMm, yMm, radiusMm))
        {
            double h = volume.At(slice, row, col);
            sum += h;
            sum2 += h * h;
            n++;
        }
        if (n == 0) return new RoiReading(double.NaN, double.NaN, 0);
        double mean = sum / n;
        double sd = n > 1 ? Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1))) : 0.0;
        return new RoiReading(mean, sd, n);
    }

    /// <summary>
    /// SD of the pixel-wise difference <paramref name="a"/> − <paramref name="b"/> inside the ROI (with b the noise-free twin of a, this is
    /// a's noise without the image's structure); NaN when fewer than two pixels fall inside. The volumes must share their grid.
    /// </summary>
    public static double DifferenceSd(CtImageVolume a, int sliceA, CtImageVolume b, int sliceB, double xMm, double yMm, double radiusMm)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Rows != b.Rows || a.Columns != b.Columns) throw new ArgumentException("The two volumes must have the same grid.", nameof(b));
        var d = new List<double>();
        foreach ((int row, int col) in Pixels(a, xMm, yMm, radiusMm)) d.Add(a.At(sliceA, row, col) - b.At(sliceB, row, col));
        if (d.Count < 2) return double.NaN;
        double mean = d.Average();
        return Math.Sqrt(d.Sum(x => (x - mean) * (x - mean)) / (d.Count - 1));
    }

    /// <summary>Bilinear sample of <paramref name="slice"/> at (x, y) mm; NaN outside the image.</summary>
    public static double Sample(CtImageVolume volume, int slice, double xMm, double yMm)
    {
        ArgumentNullException.ThrowIfNull(volume);
        double u = (xMm - volume.FirstPixelCentreMm.X) / volume.PixelSpacingMm, w = (yMm - volume.FirstPixelCentreMm.Y) / volume.PixelSpacingMm;
        int j = (int)Math.Floor(u), i = (int)Math.Floor(w);
        if (i < 0 || j < 0 || i + 1 >= volume.Rows || j + 1 >= volume.Columns) return double.NaN;
        double fx = u - j, fy = w - i;
        return (1 - fy) * ((1 - fx) * volume.At(slice, i, j) + fx * volume.At(slice, i, j + 1))
               + fy * ((1 - fx) * volume.At(slice, i + 1, j) + fx * volume.At(slice, i + 1, j + 1));
    }

    /// <summary>The scanner-frame (x, y) of a phantom region's own translation under <paramref name="placement"/>.</summary>
    public static (double X, double Y) RegionCentre(PhantomDefinition phantom, string regionId, PhantomPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(placement);
        PhantomRegion region = phantom.AllRegions.FirstOrDefault(r => r.Id == regionId)
                               ?? throw new ArgumentException($"The phantom has no region '{regionId}'.", nameof(regionId));
        Vec3 t = region.Solid.Transform?.TranslationMm ?? Vec3.Zero;
        Vec3 p = placement.ToTransform().TransformPoint(t);
        return (p.X, p.Y);
    }

    /// <summary>A phantom-frame (x, y, z) point in the scanner frame under <paramref name="placement"/>.</summary>
    public static (double X, double Y) ToScanner(PhantomPlacement placement, double xMm, double yMm, double zMm)
    {
        ArgumentNullException.ThrowIfNull(placement);
        Vec3 p = placement.ToTransform().TransformPoint(new Vec3(xMm, yMm, zMm));
        return (p.X, p.Y);
    }

    private static IEnumerable<(int Row, int Col)> Pixels(CtImageVolume v, double x, double y, double radiusMm)
    {
        double r2 = radiusMm * radiusMm;
        for (int row = 0; row < v.Rows; row++)
        {
            double dy = Y(v, row) - y;
            if (dy * dy >= r2) continue;
            for (int col = 0; col < v.Columns; col++)
            {
                double dx = X(v, col) - x;
                if (dx * dx + dy * dy < r2) yield return (row, col);
            }
        }
    }
}
