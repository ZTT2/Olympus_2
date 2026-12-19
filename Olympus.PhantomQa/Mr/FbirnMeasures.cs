namespace Olympus.PhantomQa.Mr;

/// <summary>The fBIRN stability measures of one slice's time series (<see cref="FbirnMeasures.Measure"/>).</summary>
public sealed record FbirnResult(int Volumes, int RoiWidth, double SignalSummary, double SfnrSummary, double Snr, double PercentFluctuation, double PercentDrift,
    double RadiusOfDecorrelation, bool DecorrelationBeyondRange, IReadOnlyList<(int Width, double CvPercent)> Curve, float[] SignalImage, float[] NoiseImage, double FitRadiusOfDecorrelation = 0);

/// <summary>
/// The fBIRN quality-assurance measures of an EPI time series of a uniform (gel) phantom: Friedman L, Glover GH. Report on a multicenter
/// fMRI quality assurance protocol. J Magn Reson Imaging 2006;23:827-839; the radius of decorrelation is Weisskoff RM. Simple analysis of
/// noise in fMRI. Magn Reson Med 1996;36:643-645. On a square ROI of 21 × 21 pixels at the centre of the slice:
/// <list type="bullet">
/// <item>signal image: the mean of each voxel over time; its mean over the ROI is the signal summary value;</item>
/// <item>temporal fluctuation noise image: the SD over time of each voxel after a second-order polynomial is removed
/// (residual sum of squares over N − 3); SFNR image = signal ÷ fluctuation noise; the SFNR summary is its mean over the ROI;</item>
/// <item>static spatial noise: the difference of the sum of the odd-numbered and the sum of the even-numbered images; SNR = signal
/// summary ÷ √(variance of the difference over the ROI ÷ N), N the number of images used (the variance of a difference of two sums of
/// N/2 images is Nσ²);</item>
/// <item>percent fluctuation: 100 × SD of the second-order-detrended ROI-mean time series ÷ its mean; percent drift: 100 × (max − min)
/// of the fitted polynomial ÷ the mean;</item>
/// <item>Weisskoff: the same percent fluctuation (coefficient of variation CV) for square ROIs of width w = 1 to 21 pixels (the 21 × 21 region tiled
/// by non-overlapping boxes, RMS of their CVs). Independent noise gives CV(w) = CV(1)/w; coherent fluctuation adds a floor: CV²(w) = a/w² + b
/// (a weighted least-squares fit). The radius of decorrelation reported is the fBIRN one, CV(1) ÷ CV(N<sub>max</sub>) of the single pixels over the
/// centred ROI (N<sub>max</sub> = 21; it equals 21 for independent noise); the fit's √(a/b), the width where the two curves meet, is kept as the
/// "fit estimate" (<see cref="FbirnResult.FitRadiusOfDecorrelation"/>), not the fBIRN number. With no floor (b ≤ 0) the fit is beyond the ROI range.</item>
/// </list>
/// </summary>
public static class FbirnMeasures
{
    /// <summary>The ROI the fBIRN protocol measures, pixels on a side.</summary>
    public const int RoiWidthPixels = 21;

    /// <summary>
    /// Measures <paramref name="frames"/> (one slice over time: each frame rows × cols, values row by row) over the central ROI at
    /// (<paramref name="centreCol"/>, <paramref name="centreRow"/>), after discarding <paramref name="discard"/> frames.
    /// </summary>
    public static FbirnResult Measure(IReadOnlyList<float[]> frames, int rows, int cols, int centreCol, int centreRow, int discard, int roiWidth = RoiWidthPixels)
    {
        ArgumentNullException.ThrowIfNull(frames);
        int total = frames.Count - Math.Max(0, discard);
        if (total % 2 == 1) total--;   // odd and even sums need equal numbers of images
        if (total < 10) throw new PhantomAnalysisException("The time series is too short: at least 10 images are needed after the first ones are discarded.");
        int start = frames.Count - total;
        int w = Math.Min(roiWidth, Math.Min(rows, cols));
        int r0 = Math.Clamp(centreRow - w / 2, 0, rows - w), c0 = Math.Clamp(centreCol - w / 2, 0, cols - w);
        var basis = Detrend.Basis(total);

        // per voxel of the ROI: signal, fluctuation noise, static spatial difference
        var signal = new double[w * w];
        var noise = new double[w * w];
        var diff = new double[w * w];
        var series = new double[total];
        for (int v = 0; v < w * w; v++)
        {
            int idx = (r0 + v / w) * cols + c0 + v % w;
            double sum = 0, odd = 0, even = 0;
            for (int t = 0; t < total; t++)
            {
                double x = frames[start + t][idx];
                series[t] = x;
                sum += x;
                if (t % 2 == 0) odd += x; else even += x;   // images 1, 3, 5… are the odd-numbered
            }
            signal[v] = sum / total;
            noise[v] = Math.Sqrt(Detrend.ResidualSumSquares(series, basis) / (total - 3));
            diff[v] = odd - even;
        }
        double signalSummary = signal.Average();
        double sfnr = Enumerable.Range(0, w * w).Where(v => noise[v] > 0).Average(v => signal[v] / noise[v]);
        double diffMean = diff.Average(), diffVar = diff.Sum(d => (d - diffMean) * (d - diffMean)) / (w * w - 1);
        double snr = diffVar > 0 ? signalSummary / Math.Sqrt(diffVar / total) : double.PositiveInfinity;

        // the ROI-mean time series: fluctuation and drift
        var roiMean = new double[total];
        for (int t = 0; t < total; t++)
        {
            double s = 0;
            for (int v = 0; v < w * w; v++) s += frames[start + t][(r0 + v / w) * cols + c0 + v % w];
            roiMean[t] = s / (w * w);
        }
        double mean = roiMean.Average();
        var fitted = Detrend.Fit(roiMean, basis);
        double fluctuation = 100 * Math.Sqrt(Detrend.ResidualSumSquares(roiMean, basis) / (total - 3)) / mean;
        double drift = 100 * (fitted.Max() - fitted.Min()) / mean;

        var curve = Curve(frames, start, total, rows, cols, r0, c0, w, basis);
        var (fitRadius, beyond) = Decorrelation(curve, w);
        double rdc = curve[^1].CvPercent > 0 ? curve[0].CvPercent / curve[^1].CvPercent : w;

        // images for the viewer: the whole slice's signal and fluctuation noise are not needed, the ROI's are enough
        var signalImage = new float[w * w];
        var noiseImage = new float[w * w];
        for (int v = 0; v < w * w; v++) (signalImage[v], noiseImage[v]) = ((float)signal[v], (float)noise[v]);
        return new FbirnResult(total, w, signalSummary, sfnr, snr, fluctuation, drift, rdc, beyond, curve, signalImage, noiseImage, fitRadius);
    }

    /// <summary>CV (%) against ROI width for widths 1 to <paramref name="w"/>: the RMS of the CVs of the non-overlapping boxes that tile the central region.</summary>
    private static List<(int Width, double CvPercent)> Curve(IReadOnlyList<float[]> frames, int start, int total, int rows, int cols, int r0, int c0, int w, double[][] basis)
    {
        var curve = new List<(int, double)>();
        var series = new double[total];
        for (int width = 1; width <= w; width++)
        {
            int per = w / width, inset = (w - per * width) / 2;
            double sumCv2 = 0;
            for (int by = 0; by < per; by++)
                for (int bx = 0; bx < per; bx++)
                {
                    int br = r0 + inset + by * width, bc = c0 + inset + bx * width;
                    for (int t = 0; t < total; t++)
                    {
                        double s = 0;
                        var f = frames[start + t];
                        for (int y = 0; y < width; y++)
                            for (int x = 0; x < width; x++) s += f[(br + y) * cols + bc + x];
                        series[t] = s / (width * width);
                    }
                    double m = series.Average();
                    double cv = Math.Sqrt(Detrend.ResidualSumSquares(series, basis) / (total - 3)) / m;
                    sumCv2 += cv * cv;
                }
            curve.Add((width, 100 * Math.Sqrt(sumCv2 / (per * per))));
        }
        return curve;
    }

    /// <summary>Weighted least squares of CV²(w) = a/w² + b (weights 1/CV⁴: relative errors, as on Weisskoff's log-log plot); the radius is √(a/b).</summary>
    private static (double Radius, bool Beyond) Decorrelation(List<(int Width, double CvPercent)> curve, int max)
    {
        double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
        foreach (var (width, cv) in curve)
        {
            double x = 1.0 / (width * width), y = cv * cv;
            if (!(y > 0)) continue;
            double weight = 1 / (y * y);
            sw += weight;
            sx += weight * x;
            sy += weight * y;
            sxx += weight * x * x;
            sxy += weight * x * y;
        }
        double denominator = sw * sxx - sx * sx;
        if (!(denominator > 0)) return (max, true);
        double a = (sw * sxy - sx * sy) / denominator, b = (sy - a * sx) / sw;
        if (!(a > 0) || !(b > 0)) return (max, true);
        double radius = Math.Sqrt(a / b);
        return radius >= max ? (max, true) : (radius, false);
    }

    /// <summary>Second-order polynomial detrending by an orthonormal basis of {1, t, t²} over N points.</summary>
    internal static class Detrend
    {
        public static double[][] Basis(int n)
        {
            var b = new double[3][];
            for (int k = 0; k < 3; k++)
            {
                var v = new double[n];
                for (int t = 0; t < n; t++) v[t] = Math.Pow((t - (n - 1) / 2.0) / n, k);
                for (int j = 0; j < k; j++)
                {
                    double dot = 0;
                    for (int t = 0; t < n; t++) dot += v[t] * b[j][t];
                    for (int t = 0; t < n; t++) v[t] -= dot * b[j][t];
                }
                double norm = Math.Sqrt(v.Sum(x => x * x));
                for (int t = 0; t < n; t++) v[t] /= norm;
                b[k] = v;
            }
            return b;
        }

        public static double[] Fit(double[] y, double[][] basis)
        {
            var fit = new double[y.Length];
            foreach (var b in basis)
            {
                double dot = 0;
                for (int t = 0; t < y.Length; t++) dot += y[t] * b[t];
                for (int t = 0; t < y.Length; t++) fit[t] += dot * b[t];
            }
            return fit;
        }

        public static double ResidualSumSquares(double[] y, double[][] basis)
        {
            double total = 0, explained = 0;
            for (int t = 0; t < y.Length; t++) total += y[t] * y[t];
            foreach (var b in basis)
            {
                double dot = 0;
                for (int t = 0; t < y.Length; t++) dot += y[t] * b[t];
                explained += dot * dot;
            }
            return Math.Max(0, total - explained);
        }
    }
}
