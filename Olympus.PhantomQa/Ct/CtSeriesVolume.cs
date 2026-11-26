using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Ct;

/// <summary>
/// A CT series as a library <see cref="CtImageVolume"/> (HU, patient frame) sorted by z, with the viewer index of each of its slices.
/// Duplicate images (the same z twice, e.g. a folder exported twice) are kept once.
/// </summary>
public sealed record CtSeriesVolume(CtImageVolume Volume, IReadOnlyList<int> ViewerIndices)
{
    /// <summary>Axial means the row and column directions are within this of +x and +y.</summary>
    public const double AxialTolerance = 1e-3;

    /// <summary>Slices closer than this in z are the same slice, mm.</summary>
    public const double SameZToleranceMm = 0.01;

    /// <summary>Spacings agree within this, mm.</summary>
    public const double SpacingToleranceMm = 1e-3;

    public const string NotAxialText = "Phantom analysis needs axial images (gantry tilt 0°, image rows along x and columns along y).";
    public const string MixedGridText = "The images of this series do not share one grid (size or pixel spacing).";
    public const string NotSquareText = "Phantom analysis needs square pixels.";
    public const string NoSlicesText = "The series holds no images.";
    public const string TiltedText = "Phantom analysis needs a gantry tilt of 0°.";

    /// <summary>Null when <paramref name="series"/> can become a volume, otherwise why not.</summary>
    public static string? Check(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Slices.Count == 0) return NoSlicesText;
        if (series.Number(QaAttributes.GantryTiltDeg) is { } tilt && Math.Abs(tilt) > AxialTolerance) return TiltedText;
        var first = series.Slices[0];
        foreach (var s in series.Slices)
        {
            if (!IsAxial(s.Orientation)) return NotAxialText;
            if (s.Rows != first.Rows || s.Columns != first.Columns || Math.Abs(s.ColumnSpacingMm - first.ColumnSpacingMm) > SpacingToleranceMm
                || Math.Abs(s.RowSpacingMm - first.RowSpacingMm) > SpacingToleranceMm)
                return MixedGridText;
            if (Math.Abs(s.RowSpacingMm - s.ColumnSpacingMm) > SpacingToleranceMm) return NotSquareText;
            if (s.PositionMm.Length < 3) return NotAxialText;
        }
        return null;
    }

    /// <summary>The volume of <paramref name="series"/>.</summary>
    /// <exception cref="PhantomAnalysisException">The series cannot become a volume (<see cref="Check"/>).</exception>
    public static CtSeriesVolume From(QaSeries series)
    {
        if (Check(series) is { } reason) throw new PhantomAnalysisException(reason);
        var sorted = new List<QaSlice>();
        foreach (var s in series.Slices.OrderBy(s => s.PositionMm[2]).ThenBy(s => s.ViewerIndex))
            if (sorted.Count == 0 || Math.Abs(sorted[^1].PositionMm[2] - s.PositionMm[2]) > SameZToleranceMm) sorted.Add(s);
        var first = sorted[0];
        int n = first.Rows * first.Columns;
        var hu = new float[sorted.Count * n];
        for (int i = 0; i < sorted.Count; i++) sorted[i].Values.AsSpan(0, n).CopyTo(hu.AsSpan(i * n, n));
        var volume = new CtImageVolume
        {
            Columns = first.Columns, Rows = first.Rows, PixelSpacingMm = first.ColumnSpacingMm,
            SliceThicknessMm = series.Number(QaAttributes.SliceThicknessMm) ?? SliceSpacing(sorted),
            FirstPixelCentreMm = (first.PositionMm[0], first.PositionMm[1]), SliceCentresZMm = sorted.Select(s => s.PositionMm[2]).ToArray(),
            Hu = hu, Method = string.Empty, Kernel = series.Attributes.GetValueOrDefault(QaAttributes.Kernel) ?? string.Empty,
        };
        return new CtSeriesVolume(volume, sorted.Select(s => s.ViewerIndex).ToArray());
    }

    /// <summary>The slice index of viewer index <paramref name="viewerIndex"/>, or null (not in the volume, e.g. a dropped duplicate).</summary>
    public int? SliceOf(int viewerIndex)
    {
        for (int i = 0; i < ViewerIndices.Count; i++) if (ViewerIndices[i] == viewerIndex) return i;
        return null;
    }

    private static bool IsAxial(double[] o) => o.Length >= 6
        && Math.Abs(o[0] - 1) < AxialTolerance && Math.Abs(o[1]) < AxialTolerance && Math.Abs(o[2]) < AxialTolerance
        && Math.Abs(o[3]) < AxialTolerance && Math.Abs(o[4] - 1) < AxialTolerance && Math.Abs(o[5]) < AxialTolerance;

    private static double SliceSpacing(List<QaSlice> s) => s.Count < 2 ? 0 : Math.Abs(s[1].PositionMm[2] - s[0].PositionMm[2]);
}

/// <summary>Whole-volume helpers.</summary>
public static class CtVolumes
{
    /// <summary>
    /// The volume seen end over end: x → −x and z → −z (a 180° turn about y, so a phantom scanned reversed looks the right way round).
    /// Slice i becomes slice n − 1 − i. Applying it twice gives the volume back.
    /// </summary>
    public static CtImageVolume Reverse(CtImageVolume v)
    {
        ArgumentNullException.ThrowIfNull(v);
        int c = v.Columns, r = v.Rows, n = v.SliceCentresZMm.Count, plane = c * r;
        var hu = new float[v.Hu.Length];
        for (int s = 0; s < n; s++)
        {
            int src = (n - 1 - s) * plane, dst = s * plane;
            for (int row = 0; row < r; row++)
                for (int col = 0; col < c; col++)
                    hu[dst + row * c + col] = v.Hu[src + row * c + (c - 1 - col)];
        }
        double lastX = v.FirstPixelCentreMm.X + (c - 1) * v.PixelSpacingMm;
        return v with
        {
            Hu = hu, FirstPixelCentreMm = (-lastX, v.FirstPixelCentreMm.Y),
            SliceCentresZMm = v.SliceCentresZMm.Reverse().Select(z => -z).ToArray(),
        };
    }
}
