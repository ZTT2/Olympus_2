using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Sim Rad DX on the photon-transport operator (D181): a planar radiograph's Monte Carlo scatter goes through
/// <see cref="IPhotonTransport.Planar"/>, whose default is the CPU run, and the focused grid's acceptance is one data object
/// (<see cref="FocusedGridAcceptance"/>) that the CPU closure and the GPU twin both read.
/// </summary>
public class PlanarScatterTransportTests
{
    private static readonly XraySpectrum Beam = TubeBeam.PerMasAt1m(new TubeTechnique(80, 12, 2.7));

    private static TransportGrid Slab() =>
        TransportGrid.FromFunction(new Vec3(-200, -100, -200), 10, 40, 20, 40, [BuiltInMaterials.Water],
            (_, _, _) => (0, BuiltInMaterials.Water.DensityGPerCm3.Value));

    private static ProjectionGeometry Geometry() =>
        ProjectionGeometry.AnteriorPosterior(Vec3.Zero, panelY: 120, sourceToImageMm: 1100, pitchMm: 4, columns: 60, rows: 60);

    [Fact]
    public void The_focused_grid_acceptance_equals_the_tabulated_grid_at_every_bin_and_direction()
    {
        ProjectionGeometry g = Geometry();
        FocusedLinearGrid grid = FocusedLinearGrid.TableGrid;
        var detector = new PlanarScatterDetector(g.PanelCentre, -g.Normal, g.U, g.V, 20, 20, 12, 12);
        double keV = Beam.MeanEnergyKeV;
        var acceptance = new FocusedGridAcceptance(grid, detector, g, keV);

        // the closure RadiographMonteCarlo built before D181
        Func<double, double> table = grid.Tabulated(keV);
        var rng = new Random(5);
        for (int i = 0; i < 2000; i++)
        {
            int bin = rng.Next(detector.BinCount);
            Vec3 dir = new Vec3(rng.NextDouble() - 0.5, rng.NextDouble() * 1.2 - 0.2, rng.NextDouble() - 0.5).Normalized();
            double offset = (detector.Centre(bin) - g.PanelCentre).Dot(g.U);
            Assert.Equal(table(grid.TanDelta(dir, offset, g.U, g.Normal)), acceptance.At(bin, dir));
        }
    }

    [Fact]
    public void The_default_planar_transport_is_the_CPU_run()
    {
        ProjectionGeometry g = Geometry();
        var detector = new PlanarScatterDetector(g.PanelCentre, -g.Normal, g.U, g.V, 40, 40, 6, 6);
        var mc = new MonteCarloScatter(Slab(), RadiographMonteCarlo.SourceFor(g, Beam), detector, CsiReceptor.Reference().AbsorbedKeV,
            new MonteCarloScatterOptions { HistoriesPerBatch = 256, ForcedDetectionBins = 8 });
        CancellationToken ct = TestContext.Current.CancellationToken;
        ScatterTally direct = mc.Run(9, 0, 3, ct);
        ScatterTally viaOperator = ((IPhotonTransport)new TableOnly()).Planar(new PlanarScatterRequest(mc, 9, 3), ct);
        Assert.Equal(direct.Histories, viaOperator.Histories);
        Assert.Equal(direct.Scatter, viaOperator.Scatter);
    }

    [Fact]
    public void A_radiograph_scatter_runs_through_the_injected_transport_with_its_grid()
    {
        var recorder = new Recorder();
        ScatterImage image = RadiographMonteCarlo.Scatter(Slab(), Geometry(), Beam, CsiReceptor.Reference(), FocusedLinearGrid.TableGrid, 40, 2048, 3,
            cancellationToken: TestContext.Current.CancellationToken, transport: recorder);
        PlanarScatterRequest request = Assert.Single(recorder.Requests);
        Assert.NotNull(request.AcceptanceGrid);
        Assert.NotNull(request.Scatter.Acceptance);
        Assert.Equal(request.Scatter.Options.HistoriesPerBatch * (long)request.Batches, image.Histories);
    }

    /// <summary>An operator with nothing but the default planar run.</summary>
    private sealed class TableOnly : CpuOperator, IPhotonTransport
    {
        public override string Name => "table-only";
        public override string Version => "1";
        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Records each planar request and runs it on the CPU.</summary>
    private sealed class Recorder : CpuOperator, IPhotonTransport
    {
        public List<PlanarScatterRequest> Requests { get; } = [];
        public override string Name => "recorder";
        public override string Version => "1";
        public CtScatterResult Estimate(ScatterRequest request, IProgress<double>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ScatterKernelTable KernelTable(ScatterKernelSpec spec, IProgress<double>? progress, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ScatterTally Planar(PlanarScatterRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return request.RunOnCpu(cancellationToken);
        }
    }
}
