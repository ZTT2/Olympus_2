namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The linear weights of <see cref="FanToParallelRebinning"/> seen ray by ray, so the variance of each fan ray can be carried to the
/// parallel samples (<see cref="NoiseVarianceMap"/>): each parallel sample (view j, bin i) is Σ weight · fan(view, channel) over at most
/// <see cref="MaxRaysPerBin"/> fan rays. A thin view over the rebinner's own taps (<see cref="FanToParallelRebinning.Taps"/>, built in one
/// place): every tap is read linearly in β between the two nearest fan views. NoiseVarianceMapTests pins the two together.
/// </summary>
internal sealed class RebinWeights
{
    /// <summary>θ of parallel view 0, radians (the rebinner starts the half turn at π/2).</summary>
    public const double FirstAngleRad = FanToParallelTaps.FirstAngleRad;

    /// <summary>Fan rays read per tap: the two nearest fan views.</summary>
    private const int RaysPerTap = 2;

    /// <summary>A parallel view and another one this many views later share a fan view only while Δv·(fan views per parallel view) &lt; 2.</summary>
    private const double SharedViewSpan = 2.0;

    private const double RoundingSlack = 1e-9;

    private readonly FanToParallelTaps _taps;

    private RebinWeights(FanToParallelTaps taps)
    {
        _taps = taps;
        int maxTaps = 0;
        for (int i = 0; i < taps.Bins; i++) maxTaps = Math.Max(maxTaps, taps.Start[i + 1] - taps.Start[i]);
        MaxRaysPerBin = RaysPerTap * maxTaps;
        double span = SharedViewSpan / taps.ViewStep;
        double whole = Math.Round(span);
        ViewLagsSharingRays = (Math.Abs(span - whole) < RoundingSlack ? (int)whole : (int)Math.Ceiling(span)) - 1;
    }

    /// <summary>Bins per parallel view.</summary>
    public int Bins => _taps.Bins;

    /// <summary>Bin spacing Δs, mm.</summary>
    public double BinSpacingMm => _taps.BinSpacingMm;

    /// <summary>Fan views per rotation.</summary>
    public int FanViews => _taps.FanViews;

    /// <summary>Channels per fan view.</summary>
    public int Channels => _taps.Channels;

    /// <summary>Parallel views over the half turn (J).</summary>
    public int ParallelViews => _taps.ParallelViews;

    /// <summary>Fan views per parallel view (1 for an even fan view count, ½ for an odd one).</summary>
    public double ViewStep => _taps.ViewStep;

    /// <summary>The most fan rays one parallel sample reads.</summary>
    public int MaxRaysPerBin { get; }

    /// <summary>The largest Δv for which parallel views j and j + Δv can read the same fan ray (1 for an even fan view count).</summary>
    public int ViewLagsSharingRays { get; }

    /// <summary>s of bin 0, mm.</summary>
    public double FirstBinMm => _taps.FirstBinMm;

    /// <summary>θ of parallel view <paramref name="view"/>, radians.</summary>
    public double AngleRad(int view) => FirstAngleRad + Math.PI * view / ParallelViews;

    /// <summary>The weights for <paramref name="geometry"/>, as <see cref="FanToParallelRebinning.Rebin"/> uses them.</summary>
    public static RebinWeights For(FanBeamGeometry geometry) => new(FanToParallelRebinning.Taps(geometry));

    /// <summary>
    /// The fan rays of parallel sample (<paramref name="view"/>, <paramref name="bin"/>): keys (fan view · <see cref="Channels"/> +
    /// channel, the offset in a sinogram row) and weights; returns the count. A ray may appear more than once.
    /// </summary>
    public int Rays(int view, int bin, Span<int> keys, Span<double> weights)
    {
        int n = 0;
        int[] start = _taps.Start, channel = _taps.Channel;
        double[] addend = _taps.ViewAddend, weight = _taps.Weight;
        for (int t = start[bin]; t < start[bin + 1]; t++)
        {
            double p = view * ViewStep + addend[t];
            double fl = Math.Floor(p);
            int va = Mod((int)fl, FanViews), vb = va + 1 == FanViews ? 0 : va + 1;
            double f = p - fl;
            keys[n] = va * Channels + channel[t];
            weights[n++] = weight[t] * (1.0 - f);
            keys[n] = vb * Channels + channel[t];
            weights[n++] = weight[t] * f;
        }
        return n;
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;
}
