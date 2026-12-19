namespace Olympus.PhantomQa.Xray;

/// <summary>Finds a sharp edge in an image: the strongest step between blocks of pixels, and where it is.</summary>
internal static class EdgeFinder
{
    /// <summary>The step's score (its gradient over the image's typical gradient) and where it lies (pixel row and column).</summary>
    public readonly record struct Location(double Score, double Row, double Column);

    /// <summary>
    /// The image as a coarse grid of block means (about 200 blocks across), the gradient between neighbouring blocks, and the strongest
    /// step's gradient over the median gradient (a flat's noise gives about 6, an edge image far more), with the centroid of the blocks near
    /// the strongest one's strength in a window around it.
    /// </summary>
    public static Location Locate(QaSlice slice)
    {
        var image = new ProjectionImage(slice);
        int block = Math.Max(2, Math.Min(slice.Rows, slice.Columns) / 200);
        int gr = slice.Rows / block, gc = slice.Columns / block;
        if (gr < 8 || gc < 8) return new Location(0, slice.Rows / 2.0, slice.Columns / 2.0);
        var coarse = new double[gr * gc];
        for (int r = 0; r < gr; r++)
            for (int c = 0; c < gc; c++)
                coarse[r * gc + c] = image.BoxMean(r * block, c * block, (r + 1) * block - 1, (c + 1) * block - 1);
        var gradient = new double[gr * gc];
        for (int r = 1; r < gr - 1; r++)
            for (int c = 1; c < gc - 1; c++)
            {
                double gx = coarse[r * gc + c + 1] - coarse[r * gc + c - 1], gy = coarse[(r + 1) * gc + c] - coarse[(r - 1) * gc + c];
                gradient[r * gc + c] = Math.Sqrt(gx * gx + gy * gy);
            }
        var inner = new List<double>();
        for (int r = 1; r < gr - 1; r++)
            for (int c = 1; c < gc - 1; c++) inner.Add(gradient[r * gc + c]);
        inner.Sort();
        double median = inner[inner.Count / 2], max = inner[^1];
        double mean = image.BoxMean(0, 0, slice.Rows - 1, slice.Columns - 1);
        // a step must also be a real fraction of the signal: the gradient of a heel effect or noise alone is not an edge
        if (!(max > 0.1 * Math.Abs(mean)) || !(max > 0)) return new Location(0, slice.Rows / 2.0, slice.Columns / 2.0);
        double score = max / Math.Max(median, 1e-12 * Math.Max(1, Math.Abs(mean)));
        int at = Array.IndexOf(gradient, max);
        int ar = at / gc, ac = at % gc;
        double sr = 0, sc = 0, sw = 0;
        for (int r = Math.Max(1, ar - 8); r <= Math.Min(gr - 2, ar + 8); r++)
            for (int c = Math.Max(1, ac - 8); c <= Math.Min(gc - 2, ac + 8); c++)
            {
                double g = gradient[r * gc + c];
                if (g < 0.5 * max) continue;
                sr += g * (r + 0.5);
                sc += g * (c + 0.5);
                sw += g;
            }
        return new Location(score, sr / sw * block, sc / sw * block);
    }
}

/// <summary>
/// A detector's response from flats of known air kerma: pixel value = gain · K + offset by least squares, its largest departure (%), and
/// the map back to kerma. With three or more flats a response that departs by more than <see cref="DetectorDqeAnalyzer.NonLinearPercent"/>
/// (or a LOG image) is mapped piecewise-linearly through the measured points instead.
/// </summary>
internal sealed class Response
{
    private readonly (double Kerma, double Value)[] _points;

    private Response((double Kerma, double Value)[] points, double gain, double offset, double maxDeviation, bool piecewise, bool known)
    {
        _points = points;
        Gain = gain;
        Offset = offset;
        MaxDeviationPercent = maxDeviation;
        Piecewise = piecewise;
        Known = known;
    }

    public int Points => _points.Length;
    public double Gain { get; }
    public double Offset { get; }
    public double MaxDeviationPercent { get; }
    public bool Piecewise { get; }

    /// <summary>True when values can be turned into air kerma (at least one flat has a kerma, and a LOG image has three).</summary>
    public bool Known { get; }

    public static Response Fit(IReadOnlyList<(double Kerma, double Value)> points, bool mustBePiecewise, List<string> notes)
    {
        var pts = points.Where(p => p.Kerma > 0 && double.IsFinite(p.Value)).OrderBy(p => p.Kerma).ToArray();
        if (pts.Length == 0) return new Response(pts, double.NaN, 0, double.NaN, false, false);
        if (pts.Length == 1)
        {
            if (mustBePiecewise)
            {
                notes.Add("The image is LOG: three or more flats with a kerma are needed to linearise it, so the DQE is relative.");
                return new Response(pts, double.NaN, 0, double.NaN, false, false);
            }
            return new Response(pts, pts[0].Value / pts[0].Kerma, 0, 0, false, true);
        }
        // flats whose kerma values barely differ (the same kerma typed for each, say) leave a straight-line fit with 0 ÷ 0: use the through-origin gain
        double meanK = pts.Average(p => p.Kerma), meanV = pts.Average(p => p.Value);
        if (pts[^1].Kerma - pts[0].Kerma <= 1e-6 * meanK)
        {
            if (mustBePiecewise)
            {
                notes.Add("The image is LOG: three or more flats with different kerma values are needed to linearise it, so the DQE is relative.");
                return new Response(pts, double.NaN, 0, double.NaN, false, false);
            }
            notes.Add("The flats' kerma values do not differ, so the response is taken through the origin (gain = mean value ÷ mean kerma) and its linearity is not checked.");
            double g = meanV / meanK;
            return new Response(pts, g, 0, 0, false, g > 0);
        }
        // least squares value = gain · K + offset
        double n = pts.Length, sk = pts.Sum(p => p.Kerma), sv = pts.Sum(p => p.Value), skk = pts.Sum(p => p.Kerma * p.Kerma), skv = pts.Sum(p => p.Kerma * p.Value);
        double gain = (n * skv - sk * sv) / (n * skk - sk * sk), offset = (sv - gain * sk) / n;
        double dev = pts.Max(p => Math.Abs(p.Value - (gain * p.Kerma + offset)) / Math.Max(Math.Abs(p.Value), 1e-12) * 100);
        bool piecewise = pts.Length >= 3 && (mustBePiecewise || dev > DetectorDqeAnalyzer.NonLinearPercent);
        if (mustBePiecewise && pts.Length < 3)
        {
            notes.Add("The image is LOG: three or more flats with a kerma are needed to linearise it, so the DQE is relative.");
            return new Response(pts, gain, offset, dev, false, false);
        }
        if (piecewise) notes.Add($"The response departs from a straight line by {dev:0.0} %: the images are linearised through the measured points.");
        if (!(gain > 0)) return new Response(pts, gain, offset, dev, false, false);
        return new Response(pts, gain, offset, dev, piecewise, true);
    }

    /// <summary>The values as air kerma (µGy).</summary>
    public float[] Linearise(float[] values)
    {
        var result = new float[values.Length];
        if (!Piecewise)
        {
            for (int i = 0; i < values.Length; i++) result[i] = (float)((values[i] - Offset) / Gain);
            return result;
        }
        // value increases with kerma: interpolate kerma between the measured points, extending the end segments
        var v = _points.Select(p => p.Value).ToArray();
        var k = _points.Select(p => p.Kerma).ToArray();
        for (int i = 0; i < values.Length; i++)
        {
            double x = values[i];
            int j = Array.FindIndex(v, 1, v.Length - 1, vv => x <= vv);
            if (j < 0) j = v.Length - 1;
            double dv = v[j] - v[j - 1];
            result[i] = (float)(dv == 0 ? k[j] : k[j - 1] + (x - v[j - 1]) * (k[j] - k[j - 1]) / dv);
        }
        return result;
    }
}
