using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9b2: the iterative engine as a job. A fake operator set (optionally gated: it blocks inside one chosen call until released)
/// shows that the engine reports progress after every loop and, once cancelled, finishes at most the loop it is in and starts no other;
/// a tiny real problem shows the same through the public entry point, and that the operator calls per slice do not depend on strength.
/// </summary>
public class SiemensStyleIrJobTests
{
    private const int Pixels = 16;
    private const int ResidualLength = 24;
    // Only a ceiling for a hang: a passing run returns the moment the gated call is entered (a loaded machine can starve the pool for seconds).
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(120);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly IrLoopPlan Plan = new(RawLoops: 2, ImageLoops: 8, PriorWeight: 0.01);

    private static float[] UnitVariance => Enumerable.Repeat(1f, Pixels).ToArray();

    [Fact]
    public void Progress_is_reported_once_after_every_loop()
    {
        var fake = new FakeIrOperators(Pixels, ResidualLength);
        var calls = new List<string>();
        int loops = 0;
        SiemensStyleIr.RunSlice(fake, Plan, UnitVariance, new double[Pixels], () => calls.Add($"loop {++loops} after {fake.Log.Count} calls"), Ct);
        Assert.Equal(Plan.LoopsPerSlice, loops);
        // seed; raw (projector + backprojector); 4 image loops; raw; 4 image loops
        string[] expected = ["Seed", "Residual", "AddFiltered", "Prior", "Prior", "Prior", "Prior", "Residual", "AddFiltered", "Prior", "Prior", "Prior", "Prior"];
        Assert.Equal(expected, fake.Log);
        Assert.Equal(["loop 1 after 1 calls", "loop 2 after 3 calls", "loop 3 after 4 calls"], calls.Take(3));
    }

    [Fact]
    public async Task Cancelling_inside_a_raw_data_loop_finishes_that_loop_and_starts_no_other()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var fake = new FakeIrOperators(Pixels, ResidualLength, gateAtCall: 2); // the first projector call (raw-data loop 1)
        int loops = 0;
        Task run = Task.Run(() => SiemensStyleIr.RunSlice(fake, Plan, UnitVariance, new double[Pixels], () => loops++, cts.Token), Ct);
        Assert.True(fake.Entered.Wait(Wait, Ct), "the gated call was never reached");
        int loopsAtCancel = loops, callsAtCancel = fake.Log.Count;
        cts.Cancel();
        fake.Gate.Release();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Equal(1, loopsAtCancel); // the seed
        Assert.Equal(["Seed", "Residual", "AddFiltered"], fake.Log); // the raw-data loop in progress ends; no image loop starts
        Assert.Equal(callsAtCancel + 1, fake.Log.Count);
        Assert.Equal(2, loops);
    }

    [Fact]
    public async Task Cancelling_inside_an_image_loop_starts_no_other_loop()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var fake = new FakeIrOperators(Pixels, ResidualLength, gateAtCall: 5); // the second image loop after raw-data loop 1
        int loops = 0;
        Task run = Task.Run(() => SiemensStyleIr.RunSlice(fake, Plan, UnitVariance, new double[Pixels], () => loops++, cts.Token), Ct);
        Assert.True(fake.Entered.Wait(Wait, Ct), "the gated call was never reached");
        cts.Cancel();
        fake.Gate.Release();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Equal(5, fake.Log.Count);
        Assert.Equal(4, loops); // seed, raw, two image loops
    }

    [Fact]
    public void A_cancelled_token_calls_no_operator()
    {
        var fake = new FakeIrOperators(Pixels, ResidualLength);
        Assert.ThrowsAny<OperationCanceledException>(() =>
            SiemensStyleIr.RunSlice(fake, Plan, UnitVariance, new double[Pixels], () => { }, new CancellationToken(canceled: true)));
        Assert.Empty(fake.Log);
    }

    [Fact]
    public void The_public_entry_reports_every_loop_of_every_slice_and_ends_at_one()
    {
        (ParallelSinogram data, ReconstructionGrid grid, KernelCalibration kernel, float[] variance) = TinyProblem(slices: 2);
        var settings = new SiemensStyleIrSettings();
        IrLoopPlan plan = SiemensStyleIr.Plan(kernel, grid, settings);
        var reports = new List<double>();
        SiemensStyleIr.ReconstructMu(data, variance, grid, kernel, settings, 1, new CtTestHelpers.SyncProgress<double>(reports.Add), Ct);
        Assert.Equal(2 * plan.LoopsPerSlice, reports.Count);
        Assert.True(reports.Zip(reports.Skip(1)).All(p => p.Second > p.First));
        Assert.Equal(1.0, reports[^1], 12);
    }

    [Fact]
    public void Operator_calls_per_slice_do_not_depend_on_strength()
    {
        (ParallelSinogram data, ReconstructionGrid grid, KernelCalibration kernel, float[] variance) = TinyProblem(slices: 1);
        (int, int, int) Calls(int strength)
        {
            CountingIrOperators? counter = null;
            SiemensStyleIr.ReconstructMu(data, variance, grid, kernel, new SiemensStyleIrSettings(strength), 1, null, Ct, ops => counter = new CountingIrOperators(ops));
            return (counter!.Projector, counter.Backprojector, counter.Prior);
        }
        IrLoopPlan plan = SiemensStyleIr.Plan(kernel, grid, new SiemensStyleIrSettings());
        Assert.Equal((plan.RawLoops, plan.RawLoops + 1, plan.ImageLoops), Calls(1));
        Assert.Equal(Calls(1), Calls(5));
    }

    /// <summary>A disc on a coarse 256-channel unit with 48 views (bins ≈ 1 mm), rebinned, on a 40² grid of 2 mm; Br40 calibrated analytically to that unit; a flat noise map.</summary>
    internal static (ParallelSinogram Data, ReconstructionGrid Grid, KernelCalibration Kernel, float[] Variance) TinyProblem(int slices)
    {
        var g = new FanBeamGeometry(570.0, 1040.0, 256, 50.0 * Math.PI / 180.0 / 256, true, 48, 0.7);
        var fan = new Sinogram(Enumerable.Range(0, slices).Select(r => (double)r).ToArray(), g.ViewsPerRotation, g.Channels);
        Sinogram one = CtTestHelpers.FanSinogram(g, new Disc(5, -3, 30, 0.02));
        for (int r = 0; r < slices; r++) Array.Copy(one.Values, 0, fan.Values, fan.Index(r, 0, 0), one.Values.Length);
        var grid = new ReconstructionGrid(40, 2.0);
        KernelCalibration kernel = KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br40"), SystemMtf.For(g, 1, 1));
        float[] variance = Enumerable.Repeat(1e-6f, slices * grid.Matrix * grid.Matrix).ToArray();
        return (FanToParallelRebinning.Rebin(fan, g, 1, Ct), grid, kernel, variance);
    }
}

/// <summary>Counts the engine's projector, backprojector and prior calls on the way to the real operators.</summary>
internal sealed class CountingIrOperators(IIrOperators inner) : IIrOperators
{
    public int Projector { get; private set; }

    public int Backprojector { get; private set; }

    public int Prior { get; private set; }

    public int Pixels => inner.Pixels;

    public int ResidualLength => inner.ResidualLength;

    public void Seed(double[] image, CancellationToken cancellationToken)
    {
        Backprojector++;
        inner.Seed(image, cancellationToken);
    }

    public void Residual(double[] image, double[] residual, CancellationToken cancellationToken)
    {
        Projector++;
        inner.Residual(image, residual, cancellationToken);
    }

    public void AddFiltered(double[] residual, double[] image, CancellationToken cancellationToken)
    {
        Backprojector++;
        inner.AddFiltered(residual, image, cancellationToken);
    }

    public void PriorGradient(double[] image, float[] variance, double[] gradient, CancellationToken cancellationToken)
    {
        Prior++;
        inner.PriorGradient(image, variance, gradient, cancellationToken);
    }
}

/// <summary>Operators that do nothing but log their calls; with a gate, call number <c>gateAtCall</c> (1-based) signals and waits for release.</summary>
internal sealed class FakeIrOperators(int pixels, int residualLength, int gateAtCall = 0) : IIrOperators
{
    public List<string> Log { get; } = [];

    public ManualResetEventSlim Entered { get; } = new();

    public SemaphoreSlim Gate { get; } = new(0);

    public int Pixels => pixels;

    public int ResidualLength => residualLength;

    public void Seed(double[] image, CancellationToken cancellationToken) => Call("Seed");

    public void Residual(double[] image, double[] residual, CancellationToken cancellationToken) => Call("Residual");

    public void AddFiltered(double[] residual, double[] image, CancellationToken cancellationToken) => Call("AddFiltered");

    public void PriorGradient(double[] image, float[] variance, double[] gradient, CancellationToken cancellationToken)
    {
        Array.Clear(gradient);
        Call("Prior");
    }

    private void Call(string name)
    {
        lock (Log) Log.Add(name);
        if (Log.Count != gateAtCall) return;
        Entered.Set();
        Gate.Wait(TimeSpan.FromSeconds(180));
    }
}
