using System;
using System.Globalization;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// How the global noise level is measured (B4.06): the soft-tissue CT number window, the side of the square kernel the local SD is taken
/// over, and the histogram bin. Defaults follow Christianson et al. 2015 (soft tissue 0 to 100 HU); every value is editable because the
/// paper's exact kernel is a choice of the practice, and a change is kept with each result (<see cref="Key"/>) so trends do not mix methods.
/// </summary>
public sealed record NoiseMethod(double LowHu = 0, double HighHu = 100, double KernelMm = 6, double BinHu = 0.2)
{
    public static NoiseMethod Default { get; } = new();

    /// <summary>"GNL 0–100 HU, 6 mm", stored with each result.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"GNL {LowHu:0.#}–{HighHu:0.#} HU, {KernelMm:0.#} mm");

    /// <summary>Null when the values can be used, otherwise why not.</summary>
    public string? Problem =>
        !(HighHu > LowHu) ? "The soft-tissue window's upper CT number must be above the lower one."
        : KernelMm is < 2 or > 30 ? "The kernel must be 2 to 30 mm."
        : BinHu is <= 0 or > 5 ? "The histogram bin must be above 0 and at most 5 HU."
        : null;
}

/// <summary>
/// The histogram of local SDs that a series' global noise level is read from (B4.06): only counts, never pixels. Bins of
/// <see cref="NoiseMethod.BinHu"/> from 0 to <see cref="MaxSdHu"/>; larger SDs (edges) are counted in no bin.
/// </summary>
public sealed class NoiseHistogram
{
    /// <summary>The largest local SD binned, HU.</summary>
    public const double MaxSdHu = 100;

    /// <summary>A mode needs at least this many local SDs.</summary>
    public const int MinCount = 500;

    private readonly long[] _bins;

    public NoiseHistogram(double binHu)
    {
        if (!(binHu > 0)) throw new ArgumentOutOfRangeException(nameof(binHu));
        BinHu = binHu;
        _bins = new long[(int)Math.Ceiling(MaxSdHu / binHu)];
    }

    public double BinHu { get; }

    /// <summary>The local SDs counted.</summary>
    public long Count { get; private set; }

    public void Add(double sd)
    {
        if (!(sd >= 0) || sd >= MaxSdHu) return;
        _bins[Math.Min(_bins.Length - 1, (int)(sd / BinHu))]++;
        Count++;
    }

    /// <summary>
    /// The mode of the histogram (the global noise level, HU): the centre of the bin with the most counts after a five-bin running mean,
    /// refined by a parabola through it and its neighbours. Null with fewer than <see cref="MinCount"/> SDs.
    /// </summary>
    public double? Mode()
    {
        if (Count < MinCount) return null;
        int n = _bins.Length, best = 0;
        var smooth = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = 0;
            int used = 0;
            for (int j = Math.Max(0, i - 2); j <= Math.Min(n - 1, i + 2); j++)
            {
                sum += _bins[j];
                used++;
            }
            smooth[i] = sum / used;
            if (smooth[i] > smooth[best]) best = i;
        }
        double offset = 0;
        if (best > 0 && best < n - 1)
        {
            double a = smooth[best - 1], b = smooth[best], c = smooth[best + 1], denominator = a - 2 * b + c;
            if (denominator < 0) offset = Math.Clamp(0.5 * (a - c) / denominator, -0.5, 0.5);
        }
        return (best + 0.5 + offset) * BinHu;
    }
}

/// <summary>
/// The global noise level of a clinical CT image (glossary: Clinical image noise, B4.06), after Christianson O, Winslow J, Frush DP,
/// Samei E, "Automated technique to measure noise in clinical CT examinations", AJR 2015;205:W93–W99: pixels in the soft-tissue window
/// are the tissue mask; the SD of every pixel in a square kernel about each of them (the SD map, taken over the whole kernel so the
/// window does not clip the noise) goes into a histogram, and the histogram's mode over every image of the series is its noise: kernels
/// across an edge give large SDs in the tail and do not move the mode. Sums are running sums over the image (integral images), so an
/// image takes a few milliseconds; nothing of the image is kept.
/// </summary>
public static class GlobalNoiseLevel
{
    /// <summary>Adds one image's local SDs to <paramref name="into"/>; returns how many it added.</summary>
    /// <param name="hu">The image in HU, row by row.</param>
    /// <param name="pixelMm">The pixel spacing (square pixels assumed: the mean of the two).</param>
    public static int AddImage(ReadOnlySpan<float> hu, int width, int height, double pixelMm, NoiseMethod method, NoiseHistogram into)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(into);
        if (width < 3 || height < 3 || hu.Length < width * height || !(pixelMm > 0)) return 0;
        int k = Math.Max(3, (int)Math.Round(method.KernelMm / pixelMm) | 1), half = k / 2;
        int w1 = width + 1;
        var sum = new double[w1 * (height + 1)];
        var sum2 = new double[w1 * (height + 1)];
        for (int y = 0; y < height; y++)
        {
            double rowSum = 0, rowSum2 = 0;
            for (int x = 0; x < width; x++)
            {
                double v = hu[y * width + x];
                rowSum += v;
                rowSum2 += v * v;
                int at = (y + 1) * w1 + x + 1, above = y * w1 + x + 1;
                sum[at] = sum[above] + rowSum;
                sum2[at] = sum2[above] + rowSum2;
            }
        }
        int n = k * k, added = 0;
        for (int y = half; y < height - half; y++)
            for (int x = half; x < width - half; x++)
            {
                float v = hu[y * width + x];
                if (!(v >= method.LowHu && v <= method.HighHu)) continue;
                int x0 = x - half, y0 = y - half, x1 = x + half + 1, y1 = y + half + 1;
                int a = y1 * w1 + x1, b = y0 * w1 + x1, c = y1 * w1 + x0, d = y0 * w1 + x0;
                double s = sum[a] - sum[b] - sum[c] + sum[d], s2 = sum2[a] - sum2[b] - sum2[c] + sum2[d];
                double variance = (s2 - s * s / n) / (n - 1);
                into.Add(Math.Sqrt(Math.Max(0, variance)));
                added++;
            }
        return added;
    }
}
