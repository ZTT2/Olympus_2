using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// The histogram of the pixel values inside an ROI (DCM.04): equal-width bins from the lowest to the highest value, with the
/// mean, sample SD and skewness. Shows streaks, bubbles or a bimodal region that a mean and SD alone hide.
/// </summary>
public sealed record RoiHistogram(double Min, double Max, IReadOnlyList<int> Counts, double Mean, double StandardDeviation, double Skewness)
{
    public const int DefaultBins = 24;

    /// <summary>The tallest bin (for drawing).</summary>
    public int Peak => Counts.Count == 0 ? 0 : Counts.Max();

    /// <summary>The bins as fractions of the tallest one, for a bar drawing.</summary>
    public IReadOnlyList<double> Heights => Counts.Select(c => Peak == 0 ? 0 : c / (double)Peak).ToList();

    /// <summary>
    /// The histogram of <paramref name="values"/>; null for fewer than two values. Skewness is the adjusted Fisher–Pearson
    /// coefficient (0 for a symmetric distribution; 0 when the SD is 0).
    /// </summary>
    public static RoiHistogram? Of(IReadOnlyList<float> values, int bins = DefaultBins)
    {
        var n = values.Count;
        if (n < 2 || bins < 1) return null;
        double min = double.MaxValue, max = double.MinValue, sum = 0;
        foreach (var v in values) { if (v < min) min = v; if (v > max) max = v; sum += v; }
        var mean = sum / n;
        double m2 = 0, m3 = 0;
        foreach (var v in values) { var d = v - mean; m2 += d * d; m3 += d * d * d; }
        var sd = Math.Sqrt(m2 / (n - 1));
        var pop2 = m2 / n; var pop3 = m3 / n;
        var skew = pop2 <= 0 || n < 3 ? 0 : pop3 / Math.Pow(pop2, 1.5) * Math.Sqrt(n * (n - 1.0)) / (n - 2.0);
        var counts = new int[bins];
        var width = max - min;
        foreach (var v in values)
        {
            var i = width <= 0 ? 0 : (int)((v - min) / width * bins);
            counts[Math.Clamp(i, 0, bins - 1)]++;
        }
        return new RoiHistogram(min, max, counts, mean, sd, skew);
    }
}
