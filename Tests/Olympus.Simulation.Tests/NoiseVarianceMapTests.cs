using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Rng;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9a (fast): the noise variance map is the exact propagation of independent fan-ray variances through rebinning, filter and
/// backprojection (checked against a per-pixel sum over every fan ray), and its copy of the rebinner's weights matches the rebinner.
/// </summary>
public class NoiseVarianceMapTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A coarse fan geometry (128 channels over 50°) so the exact per-ray oracle stays fast.</summary>
    private static FanBeamGeometry Coarse(int views, bool quarterOffset) =>
        new(570.0, 1040.0, 128, 50.0 * Math.PI / 180.0 / 128, quarterOffset, views, 0.7);

    private static Sinogram RandomSinogram(FanBeamGeometry g, ulong seed, double low, double high, int rows = 1)
    {
        var s = new Sinogram(Enumerable.Range(0, rows).Select(r => (double)r).ToArray(), g.ViewsPerRotation, g.Channels);
        var rng = new PhiloxStream(seed, 0);
        for (int i = 0; i < s.Values.Length; i++) s.Values[i] = (float)(low + (high - low) * rng.NextDouble());
        return s;
    }

    public static TheoryData<int, bool, bool> RebinCases => new()
    {
        { 64, true, true },   // the generic unit: quarter offset, even views
        { 63, true, true },   // odd views: half a fan view per parallel view
        { 64, false, true },  // no offset: coincident samples averaged
        { 96, true, false },  // the coarse test geometry
    };

    [Theory]
    [MemberData(nameof(RebinCases))]
    public void Rebin_weights_reproduce_the_rebinner(int views, bool quarterOffset, bool unit)
    {
        FanBeamGeometry u = UnitGeometry(views);
        FanBeamGeometry g = unit
            ? new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, quarterOffset, views, u.FocalSpotFwhmMm)
            : Coarse(views, quarterOffset);
        Sinogram fan = RandomSinogram(g, 7, 0.0, 1.0);
        ParallelSinogram par = FanToParallelRebinning.Rebin(fan, g, 0, Ct);
        var w = RebinWeights.For(g);
        Assert.Equal(par.Bins, w.Bins);
        Assert.Equal(par.Views, w.ParallelViews);
        Assert.Equal(par.BinSpacingMm, w.BinSpacingMm, 12);
        Assert.Equal(RebinWeights.FirstAngleRad, par.FirstAngleRad, 12);
        var keys = new int[w.MaxRaysPerBin];
        var weights = new double[w.MaxRaysPerBin];
        double worst = 0.0;
        for (int j = 0; j < par.Views; j++)
            for (int i = 0; i < par.Bins; i++)
            {
                int n = w.Rays(j, i, keys, weights);
                double sum = 0.0;
                for (int r = 0; r < n; r++) sum += weights[r] * fan.Values[keys[r]];
                worst = Math.Max(worst, Math.Abs(sum - par[0, j, i]));
            }
        Assert.True(worst < 2e-6, $"largest difference {worst:E2} (values in [0, 1], float storage)");
    }

    public static TheoryData<int, bool, double, double> ExactCases => new()
    {
        { 96, true, 0.0, 0.0 },
        { 95, true, 0.0, 0.0 },
        { 96, false, 0.0, 0.0 },
        { 96, true, 40.0, -25.0 },
    };

    [Theory]
    [MemberData(nameof(ExactCases))]
    public void Map_equals_the_exact_sum_over_fan_rays(int views, bool quarterOffset, double centreX, double centreY)
    {
        FanBeamGeometry g = Coarse(views, quarterOffset);
        var grid = new ReconstructionGrid(24, 200.0 / 24, centreX, centreY);
        Sinogram variance = RandomSinogram(g, 11, 0.5, 2.0);
        (int bins, double ds) = NoiseVarianceMap.ParallelSampling(g);
        double[] response = RampFilter.Response(bins, ds, FbpKernel.Standard);
        float[] map = NoiseVarianceMap.Compute(variance, g, response, grid, 0, Ct);
        double[] gTilde = NoiseVarianceMap.ImpulseResponse(response, bins);
        var w = RebinWeights.For(g);
        foreach ((int row, int col) in new[] { (12, 12), (0, 0), (23, 23), (3, 19), (17, 6), (23, 0) })
        {
            double exact = ExactVariance(variance, w, gTilde, grid, row, col);
            double got = map[row * grid.Matrix + col];
            Assert.True(Math.Abs(got - exact) <= 1e-5 * exact, $"pixel ({row}, {col}): map {got:E6}, exact {exact:E6}");
        }
    }

    [Fact]
    public void Dropping_the_covariances_moves_the_map()
    {
        // The rebinner's halfway interpolation (quarter offset) and the backprojector's interpolation both correlate the noise; the
        // exact map must differ from the uncorrelated one by more than rounding (sizes on the real unit: NoiseVarianceMapPhysicsTests).
        FanBeamGeometry g = Coarse(96, true);
        var grid = new ReconstructionGrid(16, 6.0);
        Sinogram variance = RandomSinogram(g, 3, 1.0, 1.0);
        (int bins, double ds) = NoiseVarianceMap.ParallelSampling(g);
        double[] response = RampFilter.Response(bins, ds, FbpKernel.Standard);
        double Mean(NoiseMapTerms t) => NoiseVarianceMap.Compute(variance, g, response, grid, t, 0, Ct).Average(v => (double)v);
        double all = Mean(NoiseMapTerms.All);
        Assert.True(Math.Abs(Mean(new NoiseMapTerms(false, true)) / all - 1.0) > 0.05);
        Assert.True(Math.Abs(Mean(new NoiseMapTerms(true, false)) / all - 1.0) > 0.01);
    }

    [Fact]
    public void Map_is_the_same_for_any_thread_count_and_per_slice()
    {
        FanBeamGeometry g = Coarse(96, true);
        var grid = new ReconstructionGrid(16, 8.0);
        Sinogram variance = RandomSinogram(g, 5, 0.5, 2.0, rows: 2);
        float[] one = NoiseVarianceMap.Compute(variance, g, FbpKernel.Bone, grid, 1, Ct);
        float[] many = NoiseVarianceMap.Compute(variance, g, FbpKernel.Bone, grid, 8, Ct);
        Assert.Equal(one, many);
        Assert.NotEqual(one.AsSpan(0, 256).ToArray(), one.AsSpan(256, 256).ToArray());
        Assert.All(one, v => Assert.True(v > 0f));
    }

    [Fact]
    public void Fan_variance_is_one_over_quanta_plus_the_electronic_term()
    {
        DetectorQuanta q = DetectorQuanta.Build(CtBeam.ForUnit(Unit, 120), UnitGeometry(100), EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0));
        var mean = new Sinogram([0.0], 1, q.Channels);
        Array.Fill(mean.Values, 5.0f);
        var settings = new NoiseSettings(50, 2.5, 1, 4.0);
        Sinogram v = NoiseVarianceMap.FanVariance(mean, q, settings, 0, Ct);
        int c = q.Channels / 2;
        double incident = q.IncidentPhotonsPerMasPerMm(c) * 50 * 2.5;
        double quanta = incident * q.QuantaPerIncidentPhoton(c, 5.0), signal = incident * q.QuantaPerIncidentPhoton(c, 0.0) * Math.Exp(-5.0);
        Assert.Equal(1.0 / quanta + 16.0 / (signal * signal), v.Values[c], 1e-6 * v.Values[c]);
        // Monte Carlo: the noise operator's spread over 4,000 seeds (SE of the variance about 2.2 %)
        var draws = Enumerable.Range(0, 4000).Select(s => QuantumNoise.NoisyValue(5.0, quanta, incident * q.QuantaPerIncidentPhoton(c, 0.0),
            settings with { Seed = (ulong)s + 100 }, 0, 0, c)).ToArray();
        double m = draws.Average(), empirical = draws.Sum(x => (x - m) * (x - m)) / (draws.Length - 1);
        Assert.InRange(empirical / v.Values[c], 0.92, 1.08);
    }

    /// <summary>Var(x) of one pixel as Σ over fan rays of (∂x/∂ray)²·Var(ray), built ray by ray from the parallel samples it feeds.</summary>
    private static double ExactVariance(Sinogram variance, RebinWeights w, double[] gTilde, ReconstructionGrid grid, int row, int col)
    {
        int bins = w.Bins;
        var sensitivity = new Dictionary<int, double>();
        var keys = new int[w.MaxRaysPerBin];
        var weights = new double[w.MaxRaysPerBin];
        double scale = Math.PI / w.ParallelViews, x = grid.X(col), y = grid.Y(row);
        double G(int m) => Math.Abs(m) < bins ? gTilde[m + bins - 1] : 0.0;
        for (int j = 0; j < w.ParallelViews; j++)
        {
            double theta = w.AngleRad(j);
            double u = (x * Math.Cos(theta) + y * Math.Sin(theta) - w.FirstBinMm) / w.BinSpacingMm, fl = Math.Floor(u);
            int lower = (int)fl;
            if ((uint)lower >= (uint)(bins - 1)) continue;
            double t = u - fl;
            for (int k = 0; k < bins; k++)
            {
                double a = scale * ((1.0 - t) * G(lower - k) + t * G(lower + 1 - k));
                int n = w.Rays(j, k, keys, weights);
                for (int r = 0; r < n; r++) sensitivity[keys[r]] = sensitivity.GetValueOrDefault(keys[r]) + a * weights[r];
            }
        }
        return sensitivity.Sum(kv => kv.Value * kv.Value * variance.Values[kv.Key]);
    }
}
