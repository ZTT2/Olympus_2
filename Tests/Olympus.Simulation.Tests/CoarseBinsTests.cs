using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Units whose channels or rows do not divide into coarse bins: the last bin of the axis is a partial edge bin (900 channels in bins
/// of 8, 6 rows in bins of 4), for the Monte Carlo and the Kernel model.
/// </summary>
public class CoarseBinsTests
{
    private const int Channels = 900, Rows = 6, ChannelsPerBin = 8, RowsPerBin = 4;

    private static readonly SimulatedUnitDefinition OddUnit = Unit with
    {
        Ct = Unit.Ct! with { Detector = Unit.Ct.Detector with { Channels = Channels, Rows = Rows } },
    };

    [Fact]
    public void Partial_edge_bins_have_their_own_width_centre_and_coordinate()
    {
        Assert.Equal(113, CoarseBins.Count(Channels, ChannelsPerBin));
        Assert.Equal(0.5, CoarseBins.LastFraction(Channels, ChannelsPerBin));
        Assert.Equal((896, 4), CoarseBins.Range(112, Channels, ChannelsPerBin));
        // channel centres map to bin coordinates through the bin centres: the partial bin's centre (channel position 898) is bin 112
        Assert.Equal(0.0, CoarseBins.Coordinate(4.0, Channels, ChannelsPerBin), 12);
        Assert.Equal(111.0, CoarseBins.Coordinate(111 * 8 + 4.0, Channels, ChannelsPerBin), 12);
        Assert.Equal(112.0, CoarseBins.Coordinate(898.0, Channels, ChannelsPerBin), 12);
        Assert.Equal(CoarseBins.Coordinate(10.5, 896, 8), CoarseBins.Coordinate(10.5, Channels, ChannelsPerBin), 12); // whole bins unchanged

        FanBeamGeometry g = FanBeamGeometry.FromUnit(OddUnit);
        var det = new ArcScatterDetector(g, 0, Rows, 0.625, ChannelsPerBin, RowsPerBin);
        Assert.Equal((113, 2), (det.Count1, det.Count2));
        Assert.Equal(0.5 * det.BinAreaMm2(0), det.BinAreaMm2(112), 9);
        Assert.Equal(0.25 * det.BinAreaMm2(0), det.BinAreaMm2(det.BinCount - 1), 9);
        // a ray to the partial bin's centre crosses that bin
        Assert.True(det.TryCross(det.SourceMm, (det.Centre(det.BinCount - 1) - det.SourceMm).Normalized(), out int bin));
        Assert.Equal(det.BinCount - 1, bin);
    }

    [Fact]
    public void Monte_carlo_and_kernel_scatter_run_on_900_channels_and_6_rows()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        FanBeamGeometry g = FanBeamGeometry.FromUnit(OddUnit);
        CtBeam beam = CtBeam.ForUnit(OddUnit, 120);
        CompiledPhantom water = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("water-200@1"), PhantomPlacement.Default);
        TransportGrid grid = TransportGrid.FromPhantom(water, PhantomMaterialLibrary.BuiltIn, 4.0, 0, ct);
        var o = new CtScatterOptions
        {
            SparseViews = 2, MinHistoriesPerView = 8192, MaxHistoriesPerView = 8192, BatchesPerRound = 2, FixedSigmaBins = 1.0,
            Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 2048, ForcedDetectionBins = 4 },
        };
        CtScatterResult mc = CtScatterSimulation.Run(grid, g, Rows, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, 5, o, cancellationToken: ct);
        Assert.Equal((113, 2, Rows), (mc.Bins1, mc.Bins2, mc.DetectorRows));
        float[] s = mc.InterpolateAt(g, [-1.5, 0.0, 1.5], 0.625);
        Assert.All(s, v => Assert.True(float.IsFinite(v) && v >= 0f));
        Assert.True(s.Max() > 0f);

        var spec = new ScatterKernelSpec(g, Rows, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, "test-odd")
        {
            WaterEquivalentThicknessMm = [0, 100, 200], HistoriesPerKernel = 8192,
            Transport = new MonteCarloScatterOptions { HistoriesPerBatch = 1024, ForcedDetectionBins = 4 },
        };
        ScatterKernelTable table = KernelScatter.Generate(spec, cancellationToken: ct);
        Assert.Equal((113, 2), (table.Bins1, table.Bins2));
        CtScatterResult kernel = CtScatterSimulation.Kernel(grid, g, Rows, 0.625, beam.AtFanAngle, ScatterResponses.EnergyIntegrating, table,
            o, cancellationToken: ct);
        Assert.Equal(Rows, kernel.DetectorRows);
        Assert.All(kernel.ScatterToBlank, m => Assert.All(m, v => Assert.True(double.IsFinite(v) && v >= 0)));
        double[] corrected = ScatterCorrection.EstimateScatter(table, kernel.PrimaryTransmission[0].Select((t, b) => t + kernel.ScatterToBlank[0][b]).ToArray());
        Assert.All(corrected, v => Assert.True(double.IsFinite(v)));
        Assert.All(kernel.InterpolateAt(g, [0.0], 0.625), v => Assert.True(float.IsFinite(v)));
    }
}
