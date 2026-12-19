using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Ct;

/// <summary>The measured insert: its table row, its place in the slice (patient-frame mm) and the mean and SD of its ROI.</summary>
public sealed record InsertReading(CatphanInsert Insert, double XMm, double YMm, double Mean, double Sd);

/// <summary>Where the inserts lie: the rotation of the phantom about z (degrees, added to the table's angles), whether the table's angles run the other way (the phantom scanned end over end), the RMS misfit of the nominal CT numbers (HU) and the readings.</summary>
public sealed record InsertFit(double RotationDeg, bool Mirrored, double RmsHu, IReadOnlyList<InsertReading> Inserts);

/// <summary>The four geometry holes: their centres and the distances between neighbours (mm), around the square.</summary>
public sealed record NodeFit(IReadOnlyList<(double X, double Y)> Nodes, IReadOnlyList<double> SidesMm)
{
    public double MeanMm => SidesMm.Average();
}

/// <summary>One slice-thickness ramp: the full width at half maximum of the wire's line in the slice (mm), the thickness it gives (FWHM × tan of the ramp angle) and the line's peak above its surround (HU).</summary>
public sealed record RampReading(int Number, double FwhmMm, double ThicknessMm, double PeakHu);

/// <summary>The bead's point-spread function as an MTF: the bead's place, its peak (HU above the surround), and the frequencies (lp/mm) at which the MTF falls to 50 % and 10 % (null when it does not within the Nyquist frequency).</summary>
public sealed record BeadMtf(double XMm, double YMm, double PeakHu, double? Mtf50LpPerMm, double? Mtf10LpPerMm, IReadOnlyList<(double LpPerMm, double Mtf)> Curve);

/// <summary>One low-contrast target: its ROI's place and mean, the difference from the background (HU), the CNR (|difference| ÷ background pixel SD) and the Rose SNR of the object (|difference| × √pixels ÷ background SD).</summary>
public sealed record TargetReading(CatphanTarget Target, double XMm, double YMm, double Mean, double ContrastHu, double Cnr, double Rose, int Pixels);

/// <summary>
/// The measurements of the Catphan modules (B5.01), on one slice each. The module layout comes from a <see cref="CatphanModel"/>; where a
/// location is not certain the measure searches near it (the inserts are matched to the nominal CT numbers over every rotation and both
/// handednesses; the geometry holes and the ramps are found, not placed). The approach follows the published checks of the Catphan
/// (The Phantom Laboratory manuals) and the pylinac project (MIT licence), for which the module layouts and the idea of reading the
/// slice width from the ramp's FWHM × tan 23° are cited; the code is written for Olympus.
/// </summary>
public static class CatphanMeasures
{
    /// <summary>Fits the sensitometry inserts of slice <paramref name="s"/> about the body circle <paramref name="c"/>.</summary>
    public static InsertFit FitInserts(CtImageVolume v, int s, Circle c, CatphanModel m)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(m);
        var ring = new double[360];
        for (int a = 0; a < 360; a++)
        {
            double t = a * Math.PI / 180;
            double mean = CtImageMeasure.Roi(v, s, c.XMm + m.InsertRingRadiusMm * Math.Cos(t), c.YMm + m.InsertRingRadiusMm * Math.Sin(t), m.InsertRoiRadiusMm).MeanHu;
            ring[a] = double.IsNaN(mean) ? 0 : mean;
        }
        double best = double.MaxValue;
        int bestTheta = 0;
        bool bestMirror = false;
        foreach (bool mirror in new[] { false, true })
            for (int theta = 0; theta < 360; theta++)
            {
                double cost = 0;
                foreach (var i in m.Inserts)
                {
                    double d = ring[Index((mirror ? -i.AngleDeg : i.AngleDeg) + theta)] - i.NominalHu;
                    cost += d * d;
                }
                if (cost < best) (best, bestTheta, bestMirror) = (cost, theta, mirror);
            }
        var readings = new List<InsertReading>();
        foreach (var i in m.Inserts)
        {
            double t = ((bestMirror ? -i.AngleDeg : i.AngleDeg) + bestTheta) * Math.PI / 180;
            double x = c.XMm + m.InsertRingRadiusMm * Math.Cos(t), y = c.YMm + m.InsertRingRadiusMm * Math.Sin(t);
            var r = CtImageMeasure.Roi(v, s, x, y, m.InsertRoiRadiusMm);
            readings.Add(new InsertReading(i, x, y, r.MeanHu, r.SdHu));
        }
        return new InsertFit(bestTheta, bestMirror, Math.Sqrt(best / m.Inserts.Count), readings);
    }

    private static int Index(double degrees) => ((int)Math.Round(degrees) % 360 + 360) % 360;

    /// <summary>
    /// The four geometry holes: the four darkest places (3 mm smoothing, at least 12 mm apart) in the band of ±8 mm about the node radius,
    /// each located by the centroid of its depth above half. Null when fewer than four holes stand out from the surround by 60 HU.
    /// </summary>
    public static NodeFit? FindNodes(CtImageVolume v, int s, Circle c, CatphanModel m)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(m);
        var smooth = SliceGeometry.BoxFiltered(v, s, 3.0);
        double lo = m.GeometryNodeRadiusMm - 8, hi = m.GeometryNodeRadiusMm + 8;
        var band = new List<int>();
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double r = Radius(v, c, row, col);
                if (r >= lo && r <= hi) band.Add(row * v.Columns + col);
            }
        if (band.Count < 50) return null;
        var sorted = band.Select(i => (double)smooth[i]).OrderBy(x => x).ToArray();
        double background = sorted[sorted.Length / 2];
        var taken = new List<(double X, double Y)>();
        var nodes = new List<(double X, double Y)>();
        for (int n = 0; n < 4; n++)
        {
            int best = -1;
            foreach (int i in band)
            {
                double x = v.FirstPixelCentreMm.X + (i % v.Columns) * v.PixelSpacingMm, y = v.FirstPixelCentreMm.Y + (i / v.Columns) * v.PixelSpacingMm;
                if (taken.Any(t => (t.X - x) * (t.X - x) + (t.Y - y) * (t.Y - y) < 144)) continue;
                if (best < 0 || smooth[i] < smooth[best]) best = i;
            }
            if (best < 0) return null;
            double depth = background - smooth[best];
            if (depth < 60) return null;
            double bx = v.FirstPixelCentreMm.X + (best % v.Columns) * v.PixelSpacingMm, by = v.FirstPixelCentreMm.Y + (best / v.Columns) * v.PixelSpacingMm;
            taken.Add((bx, by));
            // centroid of the depth above half, within 5 mm
            double sw = 0, sx = 0, sy = 0;
            foreach (int i in band)
            {
                double x = v.FirstPixelCentreMm.X + (i % v.Columns) * v.PixelSpacingMm, y = v.FirstPixelCentreMm.Y + (i / v.Columns) * v.PixelSpacingMm;
                if ((x - bx) * (x - bx) + (y - by) * (y - by) > 25) continue;
                double w = background - smooth[i] - depth / 2;
                if (w <= 0) continue;
                sw += w;
                sx += w * x;
                sy += w * y;
            }
            nodes.Add(sw > 0 ? (sx / sw, sy / sw) : (bx, by));
        }
        double cx = nodes.Average(p => p.X), cy = nodes.Average(p => p.Y);
        var around = nodes.OrderBy(p => Math.Atan2(p.Y - cy, p.X - cx)).ToList();
        var sides = Enumerable.Range(0, 4).Select(k => Dist(around[k], around[(k + 1) % 4])).ToList();
        return new NodeFit(around, sides);
    }

    private static double Radius(CtImageVolume v, Circle c, int row, int col)
    {
        double x = v.FirstPixelCentreMm.X + col * v.PixelSpacingMm - c.XMm, y = v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm - c.YMm;
        return Math.Sqrt(x * x + y * y);
    }

    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>The distance in mm from the phantom's centre of the nearest and furthest of the ramps searched, and of the half-length of each profile.</summary>
    public const double RampNearMm = 15, RampFarMm = 45, RampHalfLengthMm = 22;

    /// <summary>
    /// The four slice-thickness ramps. A wire tilted by the ramp angle (23°) to the slice plane lies in a thin slice over a length
    /// of thickness ÷ tan(angle): a bright line, along the tangent, at the top, bottom, left and right of the centre. For each of the four
    /// directions (the phantom's rotation <paramref name="rotationDeg"/> from the inserts) the profile is taken along the tangent at every
    /// distance from the centre, and the one with the highest peak over its median is the ramp: its FWHM times tan(angle) is the thickness.
    /// A line must stand 30 HU and 6 robust SDs above its profile to count.
    /// </summary>
    public static IReadOnlyList<RampReading> Ramps(CtImageVolume v, int s, Circle c, CatphanModel m, double rotationDeg)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(m);
        var result = new List<RampReading>();
        double dt = v.PixelSpacingMm / 2;
        int count = (int)(2 * RampHalfLengthMm / dt) + 1;
        for (int k = 0; k < 4; k++)
        {
            double a = (rotationDeg + 90 * k) * Math.PI / 180;
            double ux = Math.Cos(a), uy = Math.Sin(a), tx = -uy, ty = ux;
            double[]? bestProfile = null;
            double bestContrast = 0;
            for (double rho = RampNearMm; rho <= RampFarMm; rho += v.PixelSpacingMm)
            {
                var p = new double[count];
                for (int i = 0; i < count; i++)
                {
                    double t = -RampHalfLengthMm + i * dt;
                    p[i] = SliceGeometry.Sample(v, s, c.XMm + rho * ux + t * tx, c.YMm + rho * uy + t * ty);
                }
                if (p.Any(double.IsNaN)) continue;
                var smooth = Smooth3(p);
                double median = Median(smooth), contrast = smooth.Max() - median;
                if (contrast > bestContrast)
                {
                    bestContrast = contrast;
                    bestProfile = smooth;
                }
            }
            if (bestProfile is null) continue;
            double noise = RingFinder.RobustSd(bestProfile);
            if (bestContrast < 30 || bestContrast < 6 * noise) continue;
            double baseline = Median(bestProfile), peak = bestProfile.Max(), half = baseline + (peak - baseline) / 2;
            int top = Array.IndexOf(bestProfile, peak);
            int left = top, right = top;
            while (left > 0 && bestProfile[left] > half) left--;
            while (right < bestProfile.Length - 1 && bestProfile[right] > half) right++;
            if (left == 0 || right == bestProfile.Length - 1) continue;
            double l = left + (half - bestProfile[left]) / (bestProfile[left + 1] - bestProfile[left]);
            double r = right - (half - bestProfile[right]) / (bestProfile[right - 1] - bestProfile[right]);
            double fwhm = (r - l) * dt;
            result.Add(new RampReading(k + 1, fwhm, fwhm * Math.Tan(m.RampAngleDeg * Math.PI / 180), peak - baseline));
        }
        return result;
    }

    private static double[] Smooth3(double[] p)
    {
        var s = new double[p.Length];
        for (int i = 0; i < p.Length; i++) s[i] = (p[Math.Max(0, i - 1)] + p[i] + p[Math.Min(p.Length - 1, i + 1)]) / 3;
        return s;
    }

    private static double Median(IReadOnlyList<double> x)
    {
        var sorted = x.OrderBy(y => y).ToArray();
        return sorted[sorted.Length / 2];
    }

    /// <summary>
    /// The point-spread function of a bead (the CTP528's point source) as an MTF: the strongest compact bright spot within
    /// <paramref name="searchRadiusMm"/> of the centre (3 × 3 smoothing; at least 8 SDs and 50 HU over its surround at 6 to 9 mm), its
    /// centroid, and the discrete Fourier transform of the surround-subtracted pixels within 5 mm of it along x and y, averaged and normalised to
    /// the zero frequency. The bead's own size (0.28 mm; verify against the phantom manual) is far below a pixel and is not corrected. Null when there is no such spot.
    /// </summary>
    public static BeadMtf? Bead(CtImageVolume v, int s, Circle c, double searchRadiusMm)
    {
        ArgumentNullException.ThrowIfNull(v);
        double px = v.PixelSpacingMm;
        var smooth = SliceGeometry.BoxFiltered(v, s, 2 * px);
        int best = -1;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
                if (Radius(v, c, row, col) <= searchRadiusMm && (best < 0 || smooth[row * v.Columns + col] > smooth[best])) best = row * v.Columns + col;
        if (best < 0) return null;
        double px0 = v.FirstPixelCentreMm.X + (best % v.Columns) * px, py0 = v.FirstPixelCentreMm.Y + (best / v.Columns) * px;
        var surround = new List<double>();
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double dx = v.FirstPixelCentreMm.X + col * px - px0, dy = v.FirstPixelCentreMm.Y + row * px - py0, d = Math.Sqrt(dx * dx + dy * dy);
                if (d is >= 6 and <= 9) surround.Add(v.Hu[s * v.Rows * v.Columns + row * v.Columns + col]);
            }
        if (surround.Count < 20) return null;
        double bg = Median(surround), sd = RingFinder.RobustSd(surround);
        double peakOver = smooth[best] - bg;
        if (peakOver < 50 || peakOver < 8 * Math.Max(sd, 1e-6) / 3) return null;
        // centroid of the positive part within 3 mm, then the patch within 5 mm of it
        double sw = 0, sx = 0, sy = 0;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double x = v.FirstPixelCentreMm.X + col * px, y = v.FirstPixelCentreMm.Y + row * px;
                if ((x - px0) * (x - px0) + (y - py0) * (y - py0) > 9) continue;
                double w = v.Hu[s * v.Rows * v.Columns + row * v.Columns + col] - bg;
                if (w <= 0) continue;
                sw += w;
                sx += w * x;
                sy += w * y;
            }
        if (sw <= 0) return null;
        double xc = sx / sw, yc = sy / sw;
        var patch = new List<(double X, double Y, double V)>();
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double x = v.FirstPixelCentreMm.X + col * px - xc, y = v.FirstPixelCentreMm.Y + row * px - yc;
                if (x * x + y * y <= 25) patch.Add((x, y, v.Hu[s * v.Rows * v.Columns + row * v.Columns + col] - bg));
            }
        double total = patch.Sum(p => p.V);
        if (!(total > 0)) return null;
        double nyquist = 1 / (2 * px), df = 0.02;
        var curve = new List<(double, double)>();
        for (double f = 0; f <= nyquist + 1e-9; f += df)
        {
            double mx = Magnitude(patch, f, true), my = Magnitude(patch, f, false);
            curve.Add((f, (mx + my) / 2 / total));
        }
        return new BeadMtf(xc, yc, peakOver, Crossing(curve, 0.5), Crossing(curve, 0.1), curve);
    }

    private static double Magnitude(List<(double X, double Y, double V)> patch, double f, bool alongX)
    {
        double re = 0, im = 0;
        foreach (var p in patch)
        {
            double phase = 2 * Math.PI * f * (alongX ? p.X : p.Y);
            re += p.V * Math.Cos(phase);
            im += p.V * Math.Sin(phase);
        }
        return Math.Sqrt(re * re + im * im);
    }

    private static double? Crossing(List<(double F, double Mtf)> curve, double level)
    {
        for (int i = 1; i < curve.Count; i++)
            if (curve[i].Mtf <= level && curve[i - 1].Mtf > level)
                return curve[i - 1].F + (curve[i - 1].Mtf - level) / (curve[i - 1].Mtf - curve[i].Mtf) * (curve[i].F - curve[i - 1].F);
        return null;
    }

    /// <summary>
    /// The low-contrast targets (CTP515): each target's ROI (radius 0.4 of its diameter, at least 0.8 pixel), the background (the pixels
    /// within 8 mm of the ring the targets lie on, at least half a diameter plus 3 mm from every target), and per target the contrast, the CNR
    /// = |mean − background mean| ÷ background SD, and the object SNR of the Rose model = |difference| × √(ROI pixels) ÷ background SD. The target positions are
    /// the table's, turned by the phantom's rotation (and mirrored when the inserts were).
    /// </summary>
    public static (IReadOnlyList<TargetReading> Targets, double BackgroundMean, double BackgroundSd) LowContrast(CtImageVolume v, int s, Circle c, CatphanModel m, double rotationDeg, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(m);
        var places = m.Targets.Select(t =>
        {
            double a = ((mirrored ? -t.AngleDeg : t.AngleDeg) + rotationDeg) * Math.PI / 180;
            return (Target: t, X: c.XMm + t.RadiusMm * Math.Cos(a), Y: c.YMm + t.RadiusMm * Math.Sin(a));
        }).ToList();
        if (places.Count == 0) return ([], double.NaN, double.NaN);
        double ringLo = places.Min(p => p.Target.RadiusMm) - 8, ringHi = places.Max(p => p.Target.RadiusMm) + 8;
        double sum = 0, sum2 = 0;
        int n = 0;
        int plane = s * v.Rows * v.Columns;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double r = Radius(v, c, row, col);
                if (r < ringLo || r > ringHi) continue;
                double x = v.FirstPixelCentreMm.X + col * v.PixelSpacingMm, y = v.FirstPixelCentreMm.Y + row * v.PixelSpacingMm;
                if (places.Any(p => (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) < Math.Pow(p.Target.DiameterMm / 2 + 3, 2))) continue;
                double h = v.Hu[plane + row * v.Columns + col];
                sum += h;
                sum2 += h * h;
                n++;
            }
        if (n < 20) return ([], double.NaN, double.NaN);
        double mean = sum / n, sd = Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1)));
        var readings = new List<TargetReading>();
        foreach (var p in places)
        {
            double radius = Math.Max(0.4 * p.Target.DiameterMm, 0.8 * v.PixelSpacingMm);
            var roi = CtImageMeasure.Roi(v, s, p.X, p.Y, radius);
            if (roi.Pixels == 0) continue;
            double diff = roi.MeanHu - mean;
            readings.Add(new TargetReading(p.Target, p.X, p.Y, roi.MeanHu, diff, sd > 0 ? Math.Abs(diff) / sd : double.NaN,
                sd > 0 ? Math.Abs(diff) * Math.Sqrt(roi.Pixels) / sd : double.NaN, roi.Pixels));
        }
        return (readings, mean, sd);
    }

    /// <summary>The SD of the slice's pixels in the annulus between <paramref name="innerMm"/> and <paramref name="outerMm"/> of the centre: high on the high-contrast module (bars), noise only on a uniform one.</summary>
    public static double BandSd(CtImageVolume v, int s, Circle c, double innerMm, double outerMm)
    {
        ArgumentNullException.ThrowIfNull(v);
        double sum = 0, sum2 = 0;
        int n = 0, plane = s * v.Rows * v.Columns;
        for (int row = 0; row < v.Rows; row++)
            for (int col = 0; col < v.Columns; col++)
            {
                double r = Radius(v, c, row, col);
                if (r < innerMm || r > outerMm) continue;
                double h = v.Hu[plane + row * v.Columns + col];
                sum += h;
                sum2 += h * h;
                n++;
            }
        if (n < 2) return 0;
        double mean = sum / n;
        return Math.Sqrt(Math.Max(0, (sum2 - n * mean * mean) / (n - 1)));
    }

    /// <summary>How strongly slice <paramref name="s"/> shows the sensitometry module: the span of the ring of the inserts' radius (5 mm smoothing over 360 angles), HU. Teflon and air on the ring make about 1000 HU; other modules about the noise.</summary>
    public static double SensitometryScore(CtImageVolume v, int s, Circle c, CatphanModel m)
    {
        ArgumentNullException.ThrowIfNull(v);
        var ring = new double[360];
        for (int a = 0; a < 360; a++)
        {
            double t = a * Math.PI / 180;
            ring[a] = SliceGeometry.Sample(v, s, c.XMm + m.InsertRingRadiusMm * Math.Cos(t), c.YMm + m.InsertRingRadiusMm * Math.Sin(t));
            if (double.IsNaN(ring[a])) return 0;
        }
        int w = Math.Max(1, (int)Math.Round(5 / (2 * Math.PI * m.InsertRingRadiusMm / 360)));
        var smooth = new double[360];
        for (int a = 0; a < 360; a++)
        {
            double sum = 0;
            for (int k = -w; k <= w; k++) sum += ring[((a + k) % 360 + 360) % 360];
            smooth[a] = sum / (2 * w + 1);
        }
        return smooth.Max() - smooth.Min();
    }
}
