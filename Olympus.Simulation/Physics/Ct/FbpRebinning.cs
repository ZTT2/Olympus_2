namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Parallel-beam projections over a half turn: the line {x : x·n(θ) = s} with n(θ) = (cos θ, sin θ) in the scanner frame (mm), for
/// θ_j = <see cref="FirstAngleRad"/> + π·j/<see cref="Views"/> and s_i = (i − (Bins − 1)/2)·<see cref="BinSpacingMm"/>. Each line
/// appears once (the complementary (θ + π, −s) samples are merged in by <see cref="FanToParallelRebinning"/>).
/// Index = (row · Views + view) · Bins + bin.
/// </summary>
public sealed class ParallelSinogram
{
    private const double HalfTurnRad = Math.PI;

    /// <summary>Creates an all-zero parallel sinogram.</summary>
    public ParallelSinogram(IReadOnlyList<double> rowZMm, int views, int bins, double binSpacingMm, double firstAngleRad)
    {
        ArgumentNullException.ThrowIfNull(rowZMm);
        if (rowZMm.Count == 0 || views < 1 || bins < 2) throw new ArgumentException("Need at least one row and view and two bins.", nameof(bins));
        if (!(binSpacingMm > 0.0)) throw new ArgumentOutOfRangeException(nameof(binSpacingMm), "Bin spacing must be positive (mm).");
        RowZMm = rowZMm.ToArray();
        Views = views;
        Bins = bins;
        BinSpacingMm = binSpacingMm;
        FirstAngleRad = firstAngleRad;
        Values = new float[(long)RowZMm.Count * views * bins];
    }

    /// <summary>Isocentre z of each row (slice), mm.</summary>
    public IReadOnlyList<double> RowZMm { get; }

    /// <summary>Views over the half turn.</summary>
    public int Views { get; }

    /// <summary>Bins per view.</summary>
    public int Bins { get; }

    /// <summary>Bin spacing Δs, mm.</summary>
    public double BinSpacingMm { get; }

    /// <summary>θ of view 0, radians.</summary>
    public double FirstAngleRad { get; }

    /// <summary>s of bin 0, mm.</summary>
    public double FirstBinMm => -(Bins - 1) / 2.0 * BinSpacingMm;

    /// <summary>All values, as described on the type.</summary>
    public float[] Values { get; }

    /// <summary>θ of view <paramref name="view"/>, radians.</summary>
    public double AngleRad(int view) => FirstAngleRad + HalfTurnRad * view / Views;

    /// <summary>The flat index of (row, view, bin).</summary>
    public long Index(int row, int view, int bin) => ((long)row * Views + view) * Bins + bin;

    /// <summary>The value at (row, view, bin).</summary>
    public float this[int row, int view, int bin] => Values[Index(row, view, bin)];

    /// <summary>An all-zero sinogram with the same layout.</summary>
    public ParallelSinogram EmptyLike() => new(RowZMm, Views, Bins, BinSpacingMm, FirstAngleRad);

    /// <summary>A copy of the <paramref name="count"/> rows from row <paramref name="first"/> (their z kept).</summary>
    public ParallelSinogram Rows(int first, int count)
    {
        if (first < 0 || count < 1 || first + count > RowZMm.Count) throw new ArgumentOutOfRangeException(nameof(count), count, "The rows must lie inside the sinogram.");
        var part = new ParallelSinogram(RowZMm.Skip(first).Take(count).ToArray(), Views, Bins, BinSpacingMm, FirstAngleRad);
        long rowLength = (long)Views * Bins;
        Array.Copy(Values, first * rowLength, part.Values, 0, count * rowLength);
        return part;
    }
}

/// <summary>
/// Fan-to-parallel rebinning onto a half turn with the direct and complementary rays interleaved. A fan ray at view angle β and fan
/// angle γ (<see cref="FanBeamGeometry"/>) is the parallel line θ = β − γ + π/2, s = SID·sin γ; the same line is also measured as
/// (θ + π, −s) half a turn later (the complementary ray, fan angle −γ). With a quarter-detector offset the true channel angles
/// (<see cref="FanBeamGeometry.ChannelAngleRad"/>) of the direct rays and the mirrored angles of the complementary rays interleave on a
/// uniform grid of half the channel pitch, so each view θ_j ∈ [π/2, 3π/2) gets the merged samples on bins of Δs/2 = SID·Δγ/2 and the
/// Nyquist frequency at the isocentre doubles (≈ 17 lp/cm for the generic unit instead of ≈ 8.7). Without the offset the two sets
/// coincide; they are averaged onto bins of Δs = SID·Δγ. Each target (θ_j, s_i), γ_i = asin(s_i/SID), is linear in γ between the two
/// nearest merged samples, and each merged sample is linear in β between the two nearest views at its own channel (no channel
/// interpolation). Views: N/2 over the half turn for an even number N of fan views (θ_j = β_j + π/2, so the views line up), else N.
/// Because γ_i and the merged samples are the same for every view, the taps are computed once per bin.
/// </summary>
public static class FanToParallelRebinning
{
    /// <summary>Two merged samples closer than this fraction of the channel pitch are the same line (no quarter offset).</summary>
    private const double CoincidentFraction = 1e-6;

    /// <summary>One contribution to a target bin: fan channel, view position addend (in fan views) and weight.</summary>
    private readonly record struct Tap(int Channel, double ViewAddend, double Weight);

    /// <summary>One merged sample in γ (radians) and the fan rays it is read from.</summary>
    private sealed record Sample(double GammaRad, List<Tap> Taps);

    /// <summary>
    /// The rebinner's linear weights for <paramref name="geometry"/> (its channels, pitch, offset and views): the one place they are
    /// built, so <see cref="Rebin"/> and any model of its noise or blur read the same taps.
    /// </summary>
    public static FanToParallelTaps Taps(FanBeamGeometry geometry) => Taps(geometry, RebinInterpolation.Linear);

    /// <summary>
    /// The rebinner's weights in γ for <paramref name="geometry"/> with <paramref name="interpolation"/>: linear (two merged samples per bin, the
    /// default, read by the noise and blur models) or Keys cubic (four, D185; linear at the fan's two outermost samples).
    /// </summary>
    public static FanToParallelTaps Taps(FanBeamGeometry geometry, RebinInterpolation interpolation)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        double r = geometry.SourceToIsocentreMm, dGamma = geometry.ChannelPitchRad, dBeta = 2.0 * Math.PI / geometry.ViewsPerRotation;
        List<Sample> merged = MergedSamples(geometry, dBeta);
        bool interleaved = merged.Count > geometry.Channels;
        double ds = interleaved ? r * dGamma / 2.0 : r * dGamma;
        double gammaEdge = Math.Min(Math.Abs(merged[0].GammaRad), Math.Abs(merged[^1].GammaRad));
        int half = (int)Math.Floor(r * Math.Sin(gammaEdge) / ds);
        int bins = 2 * half + 1;

        // Taps per bin: linear in γ between the two merged samples around γ_i.
        var tapStart = new int[bins + 1];
        var taps = new List<Tap>(bins * 4);
        double[] gammas = merged.Select(m => m.GammaRad).ToArray();
        double centreFraction = 0.0;
        for (int i = 0; i < bins; i++)
        {
            tapStart[i] = taps.Count;
            double gamma = Math.Asin(Math.Clamp((i - half) * ds / r, -1.0, 1.0));
            int k = Array.BinarySearch(gammas, gamma);
            int k0 = Math.Clamp(k >= 0 ? k : ~k - 1, 0, gammas.Length - 2);
            double f = Math.Clamp((gamma - gammas[k0]) / (gammas[k0 + 1] - gammas[k0]), 0.0, 1.0);
            if (i == half) centreFraction = f;
            if (interpolation == RebinInterpolation.Cubic && k0 >= 1 && k0 + 2 < merged.Count)
            {
                double[] w = Keys(f);
                for (int n = 0; n < 4; n++)
                    foreach (Tap t in merged[k0 - 1 + n].Taps) taps.Add(t with { Weight = t.Weight * w[n] });
                continue;
            }
            foreach (Tap t in merged[k0].Taps) taps.Add(t with { Weight = t.Weight * (1.0 - f) });
            foreach (Tap t in merged[k0 + 1].Taps) taps.Add(t with { Weight = t.Weight * f });
        }
        tapStart[bins] = taps.Count;
        return new FanToParallelTaps(bins, ds, geometry.ViewsPerRotation, geometry.Channels, tapStart,
            taps.Select(t => t.Channel).ToArray(), taps.Select(t => t.ViewAddend).ToArray(), taps.Select(t => t.Weight).ToArray())
        {
            CentreFraction = centreFraction,
        };
    }

    /// <summary>
    /// Rebins <paramref name="fan"/> (acquired with <paramref name="geometry"/>) to a half-turn <see cref="ParallelSinogram"/>, linear in γ
    /// and β by default; <see cref="RebinInterpolation.Cubic"/> is Keys cubic (a = −½) in both (D185).
    /// </summary>
    public static ParallelSinogram Rebin(Sinogram fan, FanBeamGeometry geometry, int maxThreads = 0, CancellationToken cancellationToken = default,
        RebinInterpolation interpolation = RebinInterpolation.Linear)
    {
        ArgumentNullException.ThrowIfNull(fan);
        ArgumentNullException.ThrowIfNull(geometry);
        if (fan.Channels != geometry.Channels || fan.Views != geometry.ViewsPerRotation)
            throw new ArgumentException("The sinogram does not match the geometry's views and channels.", nameof(fan));
        FanToParallelTaps w = Taps(geometry, interpolation);
        int bins = w.Bins;
        double ds = w.BinSpacingMm;
        int[] tapStart = w.Start, tapChannel = w.Channel;
        double[] tapAddend = w.ViewAddend, tapWeight = w.Weight;

        int views = fan.Views, parViews = w.ParallelViews;
        bool cubicBeta = interpolation == RebinInterpolation.Cubic;
        double viewStep = w.ViewStep; // fan views per parallel view (1 for an even view count)
        var par = new ParallelSinogram(fan.RowZMm, parViews, bins, ds, FanToParallelTaps.FirstAngleRad);
        var po = Compute.ParallelLimits.Options(maxThreads, cancellationToken);
        Parallel.For(0, fan.RowZMm.Count * parViews, po, rv =>
        {
            int row = rv / parViews, j = rv % parViews;
            float[] src = fan.Values;
            long dst = par.Index(row, j, 0), rowStart = fan.Index(row, 0, 0);
            int channels = fan.Channels;
            for (int i = 0; i < bins; i++)
            {
                double sum = 0.0;
                for (int t = tapStart[i]; t < tapStart[i + 1]; t++)
                {
                    double p = j * viewStep + tapAddend[t];
                    int k = Numerics.FastFloor.ToInt(p); // p lies within a few turns of views: its floor is an int
                    double fl = k;
                    int va = Mod(k, views), vb = va + 1 == views ? 0 : va + 1;
                    double a = src[rowStart + (long)va * channels + tapChannel[t]], b = src[rowStart + (long)vb * channels + tapChannel[t]];
                    if (!cubicBeta)
                    {
                        sum += tapWeight[t] * (a + (p - fl) * (b - a));
                        continue;
                    }
                    int vp = va == 0 ? views - 1 : va - 1, vn = vb + 1 == views ? 0 : vb + 1;
                    double before = src[rowStart + (long)vp * channels + tapChannel[t]], after = src[rowStart + (long)vn * channels + tapChannel[t]];
                    double k0 = KeysOuter(p - fl + 1.0), k1 = KeysInner(p - fl), k2 = KeysInner(1.0 - (p - fl)), k3 = KeysOuter(2.0 - (p - fl));
                    sum += tapWeight[t] * (k0 * before + k1 * a + k2 * b + k3 * after);
                }
                par.Values[dst + i] = (float)sum;
            }
        });
        return par;
    }

    /// <summary>
    /// The direct samples (γ_c, read at β = β_j + γ_c) and complementary samples (−γ_c, read at β = β_j + π + γ_c) of every channel,
    /// sorted by γ; coincident ones (no quarter offset) become one sample averaging both.
    /// </summary>
    private static List<Sample> MergedSamples(FanBeamGeometry geometry, double dBeta)
    {
        var all = new List<(double Gamma, Tap Tap)>(2 * geometry.Channels);
        for (int c = 0; c < geometry.Channels; c++)
        {
            double g = geometry.ChannelAngleRad(c);
            all.Add((g, new Tap(c, g / dBeta, 1.0)));
            all.Add((-g, new Tap(c, (Math.PI + g) / dBeta, 1.0)));
        }
        all.Sort((x, y) => x.Gamma.CompareTo(y.Gamma));
        var merged = new List<Sample>(all.Count);
        double tolerance = CoincidentFraction * geometry.ChannelPitchRad;
        foreach ((double gamma, Tap tap) in all)
        {
            if (merged.Count > 0 && gamma - merged[^1].GammaRad < tolerance) merged[^1].Taps.Add(tap);
            else merged.Add(new Sample(gamma, [tap]));
        }
        foreach (Sample s in merged)
            if (s.Taps.Count > 1)
                for (int t = 0; t < s.Taps.Count; t++) s.Taps[t] = s.Taps[t] with { Weight = 1.0 / s.Taps.Count };
        return merged;
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;

    /// <summary>Keys' cubic convolution weights (a = −½) of the samples at −1, 0, 1, 2 for a point at fraction <paramref name="f"/> past 0.</summary>
    internal static double[] Keys(double f) => [KeysOuter(f + 1.0), KeysInner(f), KeysInner(1.0 - f), KeysOuter(2.0 - f)];

    /// <summary>Keys' kernel for |x| ≤ 1 (a = −½).</summary>
    private static double KeysInner(double x) => (1.5 * x - 2.5) * x * x + 1.0;

    /// <summary>Keys' kernel for 1 ≤ |x| ≤ 2 (a = −½).</summary>
    private static double KeysOuter(double x) => ((-0.5 * x + 2.5) * x - 4.0) * x + 2.0;
}

/// <summary>How the fan-to-parallel rebinner interpolates between fan samples, in fan angle γ and view angle β.</summary>
public enum RebinInterpolation
{
    /// <summary>Linear in both (the default; the noise, blur and kernel models are built on it).</summary>
    Linear,

    /// <summary>
    /// Keys cubic (a = −½) in both (D185): linear smooths a sample by an amount that changes with its fraction, and on the interleaved direct
    /// and complementary samples that pattern draws fine fringes in the image of a detailed object (a voxel head's posterior fossa).
    /// </summary>
    Cubic,
}

/// <summary>
/// The linear weights of <see cref="FanToParallelRebinning"/> for one geometry (<see cref="FanToParallelRebinning.Taps"/>): parallel
/// sample (view j, bin i) = Σ over taps t of bin i of weight_t · fan(row, β, channel_t), with the fan read linearly in β at fan-view
/// position j·<see cref="ViewStep"/> + addend_t (wrapping over the turn). Each bin's taps are <see cref="TapStart"/>[i] up to
/// <see cref="TapStart"/>[i + 1].
/// </summary>
public sealed class FanToParallelTaps
{
    /// <summary>θ of parallel view 0, radians (the half turn starts at π/2).</summary>
    public const double FirstAngleRad = Math.PI / 2.0;

    internal FanToParallelTaps(int bins, double binSpacingMm, int fanViews, int channels, int[] start, int[] channel, double[] viewAddend, double[] weight)
    {
        Bins = bins;
        BinSpacingMm = binSpacingMm;
        FanViews = fanViews;
        Channels = channels;
        ParallelViews = fanViews % 2 == 0 ? fanViews / 2 : fanViews;
        ViewStep = Math.PI / ParallelViews / (2.0 * Math.PI / fanViews);
        Start = start;
        Channel = channel;
        ViewAddend = viewAddend;
        Weight = weight;
    }

    /// <summary>Bins per parallel view.</summary>
    public int Bins { get; }

    /// <summary>Parallel bin spacing Δs at the isocentre, mm (half the channel pitch there with a quarter-detector offset).</summary>
    public double BinSpacingMm { get; }

    /// <summary>Fan views per rotation.</summary>
    public int FanViews { get; }

    /// <summary>Channels per fan view.</summary>
    public int Channels { get; }

    /// <summary>Parallel views over the half turn: N/2 for an even number N of fan views, else N.</summary>
    public int ParallelViews { get; }

    /// <summary>Fan views per parallel view (1 for an even fan view count, ½ for an odd one).</summary>
    public double ViewStep { get; }

    /// <summary>Index of each bin's first tap (length <see cref="Bins"/> + 1).</summary>
    public IReadOnlyList<int> TapStart => Start;

    /// <summary>Fan channel of each tap.</summary>
    public IReadOnlyList<int> TapChannel => Channel;

    /// <summary>Fan-view position addend of each tap, in fan views.</summary>
    public IReadOnlyList<double> TapViewAddend => ViewAddend;

    /// <summary>Weight of each tap (a bin's weights sum to 1).</summary>
    public IReadOnlyList<double> TapWeight => Weight;

    /// <summary>s of bin 0, mm.</summary>
    public double FirstBinMm => -(Bins - 1) / 2.0 * BinSpacingMm;

    /// <summary>
    /// The linear-interpolation fraction in γ of the centre bin (s = 0) between its two merged samples: ½ with a quarter-detector offset
    /// (the merged samples sit at ±¼, ±¾ … of the pitch, every bin near the isocentre midway between two), ½ or 0 without one (even or
    /// odd channel count). Every bin within a few cm of the isocentre has the same fraction (γ_i = asin(s_i/SID) ≈ s_i/SID there), so the
    /// rebinning there is a fixed two-point average, not an interpolation at a random offset.
    /// </summary>
    public double CentreFraction { get; internal init; }

    internal int[] Start { get; }

    internal int[] Channel { get; }

    internal double[] ViewAddend { get; }

    internal double[] Weight { get; }
}
