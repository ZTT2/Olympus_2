namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The linear weights of <see cref="FanToParallelRebinning"/>, rebuilt so the variance of each fan ray can be carried to the parallel
/// samples (<see cref="NoiseVarianceMap"/>): each parallel sample (view j, bin i) is Σ weight · fan(view, channel) over at most
/// <see cref="MaxRaysPerBin"/> fan rays. The construction (merged direct and complementary samples sorted by γ, linear in γ between
/// the two around γ_i = asin(s_i/SID), linear in β between the two nearest fan views at each sample's own channel) repeats the
/// rebinner's step by step; NoiseVarianceMapTests pins the two together, so a change to the rebinner fails that test until this
/// class follows it.
/// </summary>
internal sealed class RebinWeights
{
    /// <summary>Two merged samples closer than this fraction of the channel pitch are the same line (the rebinner's own constant).</summary>
    private const double CoincidentFraction = 1e-6;

    /// <summary>θ of parallel view 0, radians (the rebinner starts the half turn at π/2).</summary>
    public const double FirstAngleRad = Math.PI / 2.0;

    /// <summary>Fan rays read per merged-sample tap: the two nearest fan views.</summary>
    private const int RaysPerTap = 2;

    /// <summary>A parallel view and another one this many views later share a fan view only while Δv·(fan views per parallel view) &lt; 2.</summary>
    private const double SharedViewSpan = 2.0;

    private const double RoundingSlack = 1e-9;

    private readonly int[] _tapStart;
    private readonly int[] _tapChannel;
    private readonly double[] _tapAddend;
    private readonly double[] _tapWeight;

    private RebinWeights(int bins, double binSpacingMm, int fanViews, int channels, int[] tapStart, int[] tapChannel, double[] tapAddend, double[] tapWeight)
    {
        Bins = bins;
        BinSpacingMm = binSpacingMm;
        FanViews = fanViews;
        Channels = channels;
        ParallelViews = fanViews % 2 == 0 ? fanViews / 2 : fanViews;
        ViewStep = Math.PI / ParallelViews / (2.0 * Math.PI / fanViews);
        _tapStart = tapStart;
        _tapChannel = tapChannel;
        _tapAddend = tapAddend;
        _tapWeight = tapWeight;
        int maxTaps = 0;
        for (int i = 0; i < bins; i++) maxTaps = Math.Max(maxTaps, tapStart[i + 1] - tapStart[i]);
        MaxRaysPerBin = RaysPerTap * maxTaps;
        double span = SharedViewSpan / ViewStep;
        double whole = Math.Round(span);
        ViewLagsSharingRays = (Math.Abs(span - whole) < RoundingSlack ? (int)whole : (int)Math.Ceiling(span)) - 1;
    }

    /// <summary>Bins per parallel view.</summary>
    public int Bins { get; }

    /// <summary>Bin spacing Δs, mm.</summary>
    public double BinSpacingMm { get; }

    /// <summary>Fan views per rotation.</summary>
    public int FanViews { get; }

    /// <summary>Channels per fan view.</summary>
    public int Channels { get; }

    /// <summary>Parallel views over the half turn (J).</summary>
    public int ParallelViews { get; }

    /// <summary>Fan views per parallel view (1 for an even fan view count, ½ for an odd one).</summary>
    public double ViewStep { get; }

    /// <summary>The most fan rays one parallel sample reads.</summary>
    public int MaxRaysPerBin { get; }

    /// <summary>The largest Δv for which parallel views j and j + Δv can read the same fan ray (1 for an even fan view count).</summary>
    public int ViewLagsSharingRays { get; }

    /// <summary>s of bin 0, mm.</summary>
    public double FirstBinMm => -(Bins - 1) / 2.0 * BinSpacingMm;

    /// <summary>θ of parallel view <paramref name="view"/>, radians.</summary>
    public double AngleRad(int view) => FirstAngleRad + Math.PI * view / ParallelViews;

    /// <summary>The weights for <paramref name="geometry"/>, as <see cref="FanToParallelRebinning.Rebin"/> builds them.</summary>
    public static RebinWeights For(FanBeamGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        double r = geometry.SourceToIsocentreMm, dGamma = geometry.ChannelPitchRad, dBeta = 2.0 * Math.PI / geometry.ViewsPerRotation;
        List<(double Gamma, List<(int Channel, double Addend, double Weight)> Taps)> merged = MergedSamples(geometry, dBeta);
        bool interleaved = merged.Count > geometry.Channels;
        double ds = interleaved ? r * dGamma / 2.0 : r * dGamma;
        double gammaEdge = Math.Min(Math.Abs(merged[0].Gamma), Math.Abs(merged[^1].Gamma));
        int half = (int)Math.Floor(r * Math.Sin(gammaEdge) / ds);
        int bins = 2 * half + 1;
        var tapStart = new int[bins + 1];
        var taps = new List<(int Channel, double Addend, double Weight)>(bins * 4);
        double[] gammas = merged.Select(s => s.Gamma).ToArray();
        for (int i = 0; i < bins; i++)
        {
            tapStart[i] = taps.Count;
            double gamma = Math.Asin(Math.Clamp((i - half) * ds / r, -1.0, 1.0));
            int k = Array.BinarySearch(gammas, gamma);
            int k0 = Math.Clamp(k >= 0 ? k : ~k - 1, 0, gammas.Length - 2);
            double f = Math.Clamp((gamma - gammas[k0]) / (gammas[k0 + 1] - gammas[k0]), 0.0, 1.0);
            foreach (var t in merged[k0].Taps) taps.Add((t.Channel, t.Addend, t.Weight * (1.0 - f)));
            foreach (var t in merged[k0 + 1].Taps) taps.Add((t.Channel, t.Addend, t.Weight * f));
        }
        tapStart[bins] = taps.Count;
        return new RebinWeights(bins, ds, geometry.ViewsPerRotation, geometry.Channels, tapStart,
            taps.Select(t => t.Channel).ToArray(), taps.Select(t => t.Addend).ToArray(), taps.Select(t => t.Weight).ToArray());
    }

    /// <summary>
    /// The fan rays of parallel sample (<paramref name="view"/>, <paramref name="bin"/>): keys (fan view · <see cref="Channels"/> +
    /// channel, the offset in a sinogram row) and weights; returns the count. A ray may appear more than once.
    /// </summary>
    public int Rays(int view, int bin, Span<int> keys, Span<double> weights)
    {
        int n = 0;
        for (int t = _tapStart[bin]; t < _tapStart[bin + 1]; t++)
        {
            double p = view * ViewStep + _tapAddend[t];
            double fl = Math.Floor(p);
            int va = Mod((int)fl, FanViews), vb = va + 1 == FanViews ? 0 : va + 1;
            double f = p - fl;
            keys[n] = va * Channels + _tapChannel[t];
            weights[n++] = _tapWeight[t] * (1.0 - f);
            keys[n] = vb * Channels + _tapChannel[t];
            weights[n++] = _tapWeight[t] * f;
        }
        return n;
    }

    /// <summary>The direct and complementary samples of every channel sorted by γ; coincident ones become one averaged sample.</summary>
    private static List<(double Gamma, List<(int Channel, double Addend, double Weight)> Taps)> MergedSamples(FanBeamGeometry geometry, double dBeta)
    {
        var all = new List<(double Gamma, (int Channel, double Addend, double Weight) Tap)>(2 * geometry.Channels);
        for (int c = 0; c < geometry.Channels; c++)
        {
            double g = geometry.ChannelAngleRad(c);
            all.Add((g, (c, g / dBeta, 1.0)));
            all.Add((-g, (c, (Math.PI + g) / dBeta, 1.0)));
        }
        all.Sort((x, y) => x.Gamma.CompareTo(y.Gamma));
        var merged = new List<(double Gamma, List<(int Channel, double Addend, double Weight)> Taps)>(all.Count);
        double tolerance = CoincidentFraction * geometry.ChannelPitchRad;
        foreach ((double gamma, var tap) in all)
        {
            if (merged.Count > 0 && gamma - merged[^1].Gamma < tolerance) merged[^1].Taps.Add(tap);
            else merged.Add((gamma, [tap]));
        }
        foreach (var s in merged)
            if (s.Taps.Count > 1)
                for (int t = 0; t < s.Taps.Count; t++) s.Taps[t] = s.Taps[t] with { Weight = 1.0 / s.Taps.Count };
        return merged;
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;
}
