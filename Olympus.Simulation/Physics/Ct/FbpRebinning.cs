namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Parallel-beam projections over a full turn: the line {x : x·n(θ) = s} with n(θ) = (cos θ, sin θ) in the scanner frame (mm), for
/// θ_j = <see cref="FirstAngleRad"/> + 2π·j/<see cref="Views"/> and s_i = (i − (Bins − 1)/2)·<see cref="BinSpacingMm"/>. Each line
/// appears twice (θ, s) and (θ + π, −s); reconstruction weights both by ½. Index = (row · Views + view) · Bins + bin.
/// </summary>
public sealed class ParallelSinogram
{
    private const double FullTurnRad = 2.0 * Math.PI;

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

    /// <summary>Views over the full turn.</summary>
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
    public double AngleRad(int view) => FirstAngleRad + FullTurnRad * view / Views;

    /// <summary>The flat index of (row, view, bin).</summary>
    public long Index(int row, int view, int bin) => ((long)row * Views + view) * Bins + bin;

    /// <summary>The value at (row, view, bin).</summary>
    public float this[int row, int view, int bin] => Values[Index(row, view, bin)];

    /// <summary>An all-zero sinogram with the same layout.</summary>
    public ParallelSinogram EmptyLike() => new(RowZMm, Views, Bins, BinSpacingMm, FirstAngleRad);
}

/// <summary>
/// Fan-to-parallel rebinning. A fan ray at view angle β and fan angle γ (<see cref="FanBeamGeometry"/>) is the parallel line
/// θ = β − γ + π/2, s = SID·sin γ. Each target (θ_j, s_i) is rebinned from its own fan ray: γ_i = asin(s_i/SID) and β = θ_j + γ_i − π/2,
/// bilinear in (β, γ) between the two nearest views and the two nearest channels. The channel position uses the true channel angles
/// (<see cref="FanBeamGeometry.ChannelAngleRad"/>, including the quarter-detector offset), so the offset is honoured exactly; the
/// direct and complementary samples of each line (offset by half a channel) are both kept and averaged by the full-turn
/// backprojection rather than interleaved. Targets: θ_j = β_j + π/2 (the central ray of every view lands on a target view exactly),
/// Δs = SID·Δγ, and |s| up to the smaller of the two edge channels' SID·|sin γ|. Because γ_i is the same for every view, the weights are
/// computed once per bin.
/// </summary>
public static class FanToParallelRebinning
{
    /// <summary>Rebins <paramref name="fan"/> (acquired with <paramref name="geometry"/>) to a full-turn <see cref="ParallelSinogram"/>.</summary>
    public static ParallelSinogram Rebin(Sinogram fan, FanBeamGeometry geometry, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fan);
        ArgumentNullException.ThrowIfNull(geometry);
        if (fan.Channels != geometry.Channels || fan.Views != geometry.ViewsPerRotation)
            throw new ArgumentException("The sinogram does not match the geometry's views and channels.", nameof(fan));
        double r = geometry.SourceToIsocentreMm, dGamma = geometry.ChannelPitchRad, dBeta = 2.0 * Math.PI / fan.Views;
        double gamma0 = geometry.ChannelAngleRad(0), gammaLast = geometry.ChannelAngleRad(fan.Channels - 1);
        double sMax = r * Math.Sin(Math.Min(Math.Abs(gamma0), Math.Abs(gammaLast)));
        double ds = r * dGamma;
        int half = (int)Math.Floor(sMax / ds);
        int bins = 2 * half + 1;
        var channel0 = new int[bins];
        var channelFrac = new double[bins];
        var viewOffset = new int[bins];
        var viewFrac = new double[bins];
        for (int i = 0; i < bins; i++)
        {
            double gamma = Math.Asin((i - half) * ds / r);
            double c = (gamma - gamma0) / dGamma;
            int c0 = Math.Clamp((int)Math.Floor(c), 0, fan.Channels - 2);
            channel0[i] = c0;
            channelFrac[i] = Math.Clamp(c - c0, 0.0, 1.0);
            double v = gamma / dBeta;
            int v0 = (int)Math.Floor(v);
            viewOffset[i] = v0;
            viewFrac[i] = v - v0;
        }
        var par = new ParallelSinogram(fan.RowZMm, fan.Views, bins, ds, Math.PI / 2.0);
        var po = new ParallelOptions { MaxDegreeOfParallelism = maxThreads > 0 ? maxThreads : Environment.ProcessorCount, CancellationToken = cancellationToken };
        int views = fan.Views;
        Parallel.For(0, fan.RowZMm.Count * views, po, rv =>
        {
            int row = rv / views, j = rv % views;
            float[] src = fan.Values;
            long dst = par.Index(row, j, 0);
            for (int i = 0; i < bins; i++)
            {
                int va = Mod(j + viewOffset[i], views), vb = Mod(va + 1, views);
                long a = fan.Index(row, va, channel0[i]), b = fan.Index(row, vb, channel0[i]);
                double fc = channelFrac[i], fv = viewFrac[i];
                double pa = src[a] + fc * (src[a + 1] - src[a]);
                double pb = src[b] + fc * (src[b + 1] - src[b]);
                par.Values[dst + i] = (float)(pa + fv * (pb - pa));
            }
        });
        return par;
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;
}
