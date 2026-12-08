using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Ct;

/// <summary>The two module-3 beads found on one slice (scanner-frame centres, mm) and their distance.</summary>
public sealed record BeadPair(double X1Mm, double Y1Mm, double X2Mm, double Y2Mm, double DistanceMm);

/// <summary>
/// Finds the two tungsten carbide beads of the ACR CT phantom's module 3 (0.28 mm, nominally 100 mm apart) on the module-3 slice, for the
/// in-plane distance accuracy test. A bead is far smaller than a pixel, so it shows as a faint bright spot: the two brightest local maxima
/// that stand clear of the uniform water-equivalent background and lie far enough apart are taken, each refined to the centroid of its
/// spot above the background. Nothing is returned when two such spots are not there (a slice away from the beads, or a smooth kernel).
/// </summary>
public static class BeadDistance
{
    /// <summary>A spot must exceed the background mean by this many background SDs…</summary>
    public const double ContrastSds = 6.0;

    /// <summary>…and by at least this many HU.</summary>
    public const double MinimumContrastHu = 40.0;

    /// <summary>The beads are looked for inside this radius from the phantom centre, mm (the outer 10 mm holds the shell and its edge).</summary>
    public const double SearchRadiusMm = 90.0;

    /// <summary>Two spots closer than this are one bead (or a bead and its ringing), mm.</summary>
    public const double MinimumSeparationMm = 50.0;

    /// <summary>A pair further from the nominal 100 mm than this is not the beads, mm.</summary>
    public const double PlausibleErrorMm = 20.0;

    /// <summary>The two beads on <paramref name="slice"/> of <paramref name="volume"/>, the phantom's edge circle being <paramref name="phantom"/>; null when not found.</summary>
    public static BeadPair? Find(CtImageVolume volume, int slice, Circle phantom)
    {
        ArgumentNullException.ThrowIfNull(volume);
        double px = volume.PixelSpacingMm;
        int Col(double x) => (int)Math.Round((x - volume.FirstPixelCentreMm.X) / px);
        int Row(double y) => (int)Math.Round((y - volume.FirstPixelCentreMm.Y) / px);
        double X(int c) => volume.FirstPixelCentreMm.X + c * px;
        double Y(int r) => volume.FirstPixelCentreMm.Y + r * px;
        bool Inside(int r, int c) => r >= 1 && c >= 1 && r < volume.Rows - 1 && c < volume.Columns - 1
                                     && Math.Pow(X(c) - phantom.XMm, 2) + Math.Pow(Y(r) - phantom.YMm, 2) <= SearchRadiusMm * SearchRadiusMm;

        // the uniform background: median and robust SD (1.4826 × the median absolute deviation) over the search disc, so a bright
        // bead, however bright, does not raise the threshold above the other one
        int r0 = Math.Max(1, Row(phantom.YMm - SearchRadiusMm)), r1 = Math.Min(volume.Rows - 2, Row(phantom.YMm + SearchRadiusMm));
        int c0 = Math.Max(1, Col(phantom.XMm - SearchRadiusMm)), c1 = Math.Min(volume.Columns - 2, Col(phantom.XMm + SearchRadiusMm));
        var values = new List<float>();
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
                if (Inside(r, c)) values.Add(volume.At(slice, r, c));
        if (values.Count < 100) return null;
        double mean = Median(values);
        double sd = 1.4826 * Median(values.Select(v => (float)Math.Abs(v - mean)).ToList());
        double threshold = mean + Math.Max(ContrastSds * sd, MinimumContrastHu);

        // local maxima above the threshold, brightest first
        var peaks = new List<(int R, int C, double H)>();
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                if (!Inside(r, c)) continue;
                double h = volume.At(slice, r, c);
                if (h < threshold) continue;
                bool max = true;
                for (int dr = -1; dr <= 1 && max; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                        if ((dr != 0 || dc != 0) && volume.At(slice, r + dr, c + dc) > h) { max = false; break; }
                if (max) peaks.Add((r, c, h));
            }
        peaks.Sort((a, b) => b.H.CompareTo(a.H));
        for (int i = 0; i < peaks.Count && i < 8; i++)
            for (int j = i + 1; j < peaks.Count && j < 8; j++)
            {
                var (a, b) = (Centroid(peaks[i]), Centroid(peaks[j]));
                double d = Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
                if (d < MinimumSeparationMm) continue;
                if (Math.Abs(d - Olympus.Simulation.Phantoms.BuiltIns.AcrCt464.BeadSeparationMm) > PlausibleErrorMm) continue;
                return new BeadPair(a.X, a.Y, b.X, b.Y, d);
            }
        return null;

        // the centroid of the 3 × 3 pixels around a peak, weighted by how far each stands above the background
        (double X, double Y) Centroid((int R, int C, double H) p)
        {
            double w = 0, wx = 0, wy = 0;
            for (int dr = -1; dr <= 1; dr++)
                for (int dc = -1; dc <= 1; dc++)
                {
                    double v = Math.Max(0, volume.At(slice, p.R + dr, p.C + dc) - mean);
                    w += v;
                    wx += v * X(p.C + dc);
                    wy += v * Y(p.R + dr);
                }
            return w > 0 ? (wx / w, wy / w) : (X(p.C), Y(p.R));
        }
    }

    private static double Median(List<float> values)
    {
        values.Sort();
        int n = values.Count;
        return n % 2 == 1 ? values[n / 2] : (values[n / 2 - 1] + values[n / 2]) / 2.0;
    }
}
