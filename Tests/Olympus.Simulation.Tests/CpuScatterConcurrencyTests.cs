using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// 2.6.1: the CPU Monte Carlo runs its sparse views concurrently (it used about 5 of 16 cores with one view at a time). A view's result
/// depends only on its own batches, so the scatter maps, noise widths, histories and noise proxies are bit-identical to one view at a time.
/// </summary>
public class CpuScatterConcurrencyTests
{
    [Fact]
    public void Concurrent_views_give_bit_identical_results_to_one_view_at_a_time()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = FanBeamGeometry.FromUnit(Unit);
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        CompiledPhantom acr = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"), PhantomPlacement.Default);
        TransportGrid grid = TransportGrid.FromPhantom(acr, PhantomMaterialLibrary.BuiltIn, 4.0, 0, ct);
        var o = new CtScatterOptions
        {
            // a stopping rule that stops views at different rounds, so the views really finish out of order
            SparseViews = 6, MinHistoriesPerView = 4096, MaxHistoriesPerView = 32768, BatchesPerRound = 2, TargetHu = 2.0,
            Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 1024, ForcedDetectionBins = 4 },
        };
        int rows = Unit.Ct!.Detector.Rows;
        Assert.True(new CpuScatterBatchRunner([], 0).ConcurrentViews > 1 || Environment.ProcessorCount == 1);

        CtScatterResult concurrent = CtScatterSimulation.Run(grid, g, rows, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, 5, o,
            cancellationToken: ct);
        CtScatterResult serial = CtScatterSimulation.Run(grid, g, rows, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, 5, o, null, null, ct,
            null, 0.0, (views, seed, _) => new OneViewAtATime(new CpuScatterBatchRunner(views, seed)));

        Assert.Equal(serial.HistoriesPerView, concurrent.HistoriesPerView);
        Assert.Equal(serial.SigmaBins, concurrent.SigmaBins);
        Assert.Equal(serial.ProxyHu, concurrent.ProxyHu);
        for (int v = 0; v < o.SparseViews; v++)
        {
            Assert.Equal(serial.ScatterToBlank[v], concurrent.ScatterToBlank[v]);
            Assert.Equal(serial.PrimaryTransmission[v], concurrent.PrimaryTransmission[v]);
        }
    }

    /// <summary>The CPU runner as it was before 2.6.1: one view at a time.</summary>
    private sealed class OneViewAtATime(IScatterBatchRunner inner) : IScatterBatchRunner
    {
        public void AddBatches(int view, int firstBatch, int count, ScatterTally even, ScatterTally odd, CancellationToken cancellationToken) =>
            inner.AddBatches(view, firstBatch, count, even, odd, cancellationToken);

        public int ConcurrentViews => 1;
    }
}
