using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.5: the matched Joseph projector pair, OS-SART on a small closed-form disc, determinism, progress, cancellation and the pipeline switch.</summary>
public class OsSartTests
{
    private const double MuWater = 0.02;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ParallelSinogram Layout(int views, int bins, double ds) => new([0.0], views, bins, ds, Math.PI / 2.0);

    /// <summary>The closed-form parallel sinogram of <paramref name="discs"/> on <paramref name="layout"/>.</summary>
    private static ParallelSinogram Analytic(ParallelSinogram layout, params Disc[] discs)
    {
        ParallelSinogram s = layout.EmptyLike();
        for (int j = 0; j < s.Views; j++)
            for (int i = 0; i < s.Bins; i++)
                s.Values[s.Index(0, j, i)] = (float)ParallelValue(s.AngleRad(j), s.FirstBinMm + i * s.BinSpacingMm, discs);
        return s;
    }

    [Theory]
    [InlineData(48, 64, 1.0, 0.7)]
    [InlineData(37, 90, 0.5, 1.3)]
    public void Forward_and_back_projection_are_exact_transposes(int views, int bins, double ds, double pixelMm)
    {
        const int m = 40;
        var grid = new ReconstructionGrid(m, pixelMm, 1.3, -0.8);
        ParallelSinogram layout = Layout(views, bins, ds);
        var projector = new ParallelJosephProjector(layout, grid, cancellationToken: Ct);
        var rng = new Random(5);
        var x = Enumerable.Range(0, m * m).Select(_ => rng.NextDouble() - 0.5).ToArray();
        double lhs = 0.0, rhs = 0.0, norm = 0.0;
        var ax = new double[bins];
        var aty = new double[m * m];
        var ys = new double[views][];
        for (int j = 0; j < views; j++)
        {
            ys[j] = Enumerable.Range(0, bins).Select(_ => rng.NextDouble() - 0.5).ToArray();
            projector.ForwardView(x, j, ax);
            for (int i = 0; i < bins; i++) { lhs += ax[i] * ys[j][i]; norm += Math.Abs(ax[i] * ys[j][i]); }
            projector.BackView(ys[j], j, aty);
        }
        for (int p = 0; p < x.Length; p++) rhs += x[p] * aty[p];
        Assert.True(norm > 0.0 && Math.Abs(lhs) > 0.0);
        Assert.True(Math.Abs(lhs - rhs) <= 1e-6 * Math.Abs(lhs), $"<Ax,y> = {lhs:R}, <x,A'y> = {rhs:R}");
    }

    [Fact]
    public void Forward_projection_of_a_uniform_image_is_the_chord_length()
    {
        const int m = 64;
        var grid = new ReconstructionGrid(m, 1.0);
        ParallelSinogram layout = Layout(8, 80, 1.0);
        var projector = new ParallelJosephProjector(layout, grid, cancellationToken: Ct);
        var ones = Enumerable.Repeat(1.0, m * m).ToArray();
        var row = new double[80];
        projector.ForwardView(ones, 0, row); // θ = 90°: horizontal lines at y = s, length 64 mm inside the 64 mm square
        Assert.Equal(64.0, row[40 + 5], 6);
        Assert.Equal(0.0, row[0], 12);
    }

    [Fact]
    public void Subset_order_is_a_permutation_with_distant_neighbours()
    {
        foreach (int n in new[] { 1, 2, 5, 12, 20, 24 })
            Assert.Equal(Enumerable.Range(0, n), SubsetOrderSorted(n));
        int[] order = OsSart.SubsetOrder(20);
        Assert.All(order.Zip(order.Skip(1)), p => Assert.True(Math.Abs(p.First - p.Second) >= 3));
    }

    private static int[] SubsetOrderSorted(int n) => OsSart.SubsetOrder(n).Order().ToArray();

    private static (ParallelSinogram Data, ReconstructionGrid Grid) SmallDisc()
    {
        var grid = ReconstructionGrid.ForFieldOfView(96, 96.0);
        return (Analytic(Layout(90, 121, 1.0), new Disc(5, -3, 25, MuWater)), grid);
    }

    [Fact]
    public void A_disc_is_recovered_and_the_residual_falls_every_iteration()
    {
        (ParallelSinogram data, ReconstructionGrid grid) = SmallDisc();
        var residuals = new List<double>();
        float[] mu = OsSart.ReconstructMu(data, grid, new OsSartSettings(Subsets: 6, Iterations: 8, Relaxation: 0.8), residuals: residuals, cancellationToken: Ct);
        Assert.Equal(9, residuals.Count);
        for (int k = 1; k < residuals.Count; k++) Assert.True(residuals[k] < residuals[k - 1], $"iteration {k}: {residuals[k - 1]:E4} -> {residuals[k]:E4}");
        Assert.True(residuals[^1] < 0.1 * residuals[0], $"residual {residuals[0]:E3} -> {residuals[^1]:E3}");
        Assert.InRange(RoiMean(mu, grid, 5, -3, 15), 0.97 * MuWater, 1.03 * MuWater);
        Assert.InRange(RoiMean(mu, grid, -35, 30, 8), -0.03 * MuWater, 0.03 * MuWater);
    }

    [Fact]
    public void The_result_does_not_depend_on_the_thread_count()
    {
        (ParallelSinogram data, ReconstructionGrid grid) = SmallDisc();
        var s = new OsSartSettings(Subsets: 5, Iterations: 2, TvWeight: 0.5, NonNegative: true);
        float[] one = OsSart.ReconstructMu(data, grid, s, maxThreads: 1, cancellationToken: Ct);
        float[] many = OsSart.ReconstructMu(data, grid, s, maxThreads: 4, cancellationToken: Ct);
        Assert.Equal(one, many);
    }

    [Fact]
    public void Total_variation_smooths_noise_but_keeps_a_step()
    {
        const int m = 40;
        var rng = new Random(3);
        var x = new double[m * m];
        for (int r = 0; r < m; r++)
            for (int c = 0; c < m; c++) x[r * m + c] = (c < m / 2 ? 0.0 : 0.02) + 2e-5 * (rng.NextDouble() - 0.5) * 2.0;
        double Sd(int c0, int c1) => Math.Sqrt(Enumerable.Range(5, 30).SelectMany(r => Enumerable.Range(c0, c1 - c0).Select(c => x[r * m + c])).Select((v, _) => v).Variance());
        double before = Sd(2, 15);
        TotalVariation.Smooth(x, m, 0.125 * 2e-4, 2e-4, 20);
        Assert.True(Sd(2, 15) < 0.7 * before);
        Assert.InRange(x[20 * m + 25] - x[20 * m + 14], 0.0198, 0.0202); // the 0.02 step survives
    }

    [Fact]
    public void Progress_never_decreases_and_cancellation_stops_the_run()
    {
        (ParallelSinogram data, ReconstructionGrid grid) = SmallDisc();
        var seen = new List<double>();
        OsSart.ReconstructMu(data, grid, new OsSartSettings(Subsets: 4, Iterations: 2), progress: new SyncProgress<double>(seen.Add), cancellationToken: Ct);
        Assert.NotEmpty(seen);
        Assert.Equal(1.0, seen[^1]);
        for (int k = 1; k < seen.Count; k++) Assert.True(seen[k] >= seen[k - 1]);
        using var cts = new CancellationTokenSource();
        var cancelOnFirst = new SyncProgress<double>(_ => cts.Cancel());
        Assert.ThrowsAny<OperationCanceledException>(() =>
            OsSart.ReconstructMu(data, grid, new OsSartSettings(Subsets: 4, Iterations: 5), progress: cancelOnFirst, cancellationToken: cts.Token));
    }

    [Fact]
    public void Invalid_settings_are_rejected()
    {
        (ParallelSinogram data, ReconstructionGrid grid) = SmallDisc();
        foreach (OsSartSettings bad in new[] { new OsSartSettings(Subsets: 0), new OsSartSettings(Iterations: 0), new OsSartSettings(Relaxation: 2.0), new OsSartSettings(TvWeight: 1.5) })
            Assert.Throws<ArgumentOutOfRangeException>(() => OsSart.ReconstructMu(data, grid, bad, cancellationToken: Ct));
    }

    [Fact]
    public void The_pipeline_runs_os_sart_and_labels_the_volume()
    {
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        SimulationRecipe recipe = SimulationRecipe.Preview with { QuantumNoise = false };
        var request = new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), Unit = Unit, Kv = 120, MAs = 200, Recipe = recipe, Kernel = FbpKernel.Standard,
        };
        CtAcquisitionResult fbp = pipeline.Run(request, null, Ct);
        CtAcquisitionResult it = pipeline.Run(request with { Recipe = recipe with { Method = ReconstructionMethod.OsSart, OsSart = new OsSartSettings(10, 6, 0.8) } }, null, Ct);
        Assert.Equal("FBP", fbp.Volume.Method);
        Assert.Equal("OS-SART", it.Volume.Method);
        Assert.Equal("", it.Volume.Kernel);
        Assert.NotEqual(fbp.Fingerprint.Stages[^1].CacheKey, it.Fingerprint.Stages[^1].CacheKey);
        var grid = ReconstructionGrid.ForFieldOfView(it.Volume.Columns, Fbp.DefaultFieldOfViewMm);
        double water = RoiMean(it.Volume.Hu, grid, 0, 0, 30), acrylic = RoiMean(it.Volume.Hu, grid, -44.3, 44.3, 6), reference = RoiMean(fbp.Volume.Hu, grid, -44.3, 44.3, 6);
        Assert.InRange(water, -20.0, 20.0);
        Assert.InRange(acrylic - reference, -20.0, 20.0);
    }
}

internal static class StatsExtensions
{
    /// <summary>Population variance.</summary>
    public static double Variance(this IEnumerable<double> values)
    {
        double[] v = values.ToArray();
        double mean = v.Average();
        return v.Sum(d => (d - mean) * (d - mean)) / v.Length;
    }
}
