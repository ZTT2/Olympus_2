using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

public class RadiographMonteCarloTests
{
    private static readonly XraySpectrum Beam = TubeBeam.PerMasAt1m(new TubeTechnique(80, 12, 2.7));

    /// <summary>A water slab 400 × <paramref name="thicknessMm"/> × 400 mm centred at the origin, 10 mm voxels.</summary>
    private static TransportGrid Slab(double thicknessMm)
    {
        int ny = (int)Math.Round(thicknessMm / 10);
        return TransportGrid.FromFunction(new Vec3(-200, -thicknessMm / 2, -200), 10, 40, ny, 40, [BuiltInMaterials.Water],
            (_, _, _) => (0, BuiltInMaterials.Water.DensityGPerCm3.Value));
    }

    [Fact]
    public void Blank_signal_in_tally_units_matches_the_analytic_primary()
    {
        var g = ProjectionGeometry.AnteriorPosterior(Vec3.Zero, panelY: 300, sourceToImageMm: 1000, pitchMm: 1, columns: 101, rows: 101);
        CsiReceptor receptor = CsiReceptor.Reference();
        var detector = new PlanarScatterDetector(g.PanelCentre, -g.Normal, g.U, g.V, 10, 10, 9, 9);
        var mc = new MonteCarloScatter(Slab(100), RadiographMonteCarlo.SourceFor(g, Beam), detector, receptor.AbsorbedKeV);
        double blank = mc.BlankSignal()[40] * RadiographMonteCarlo.PhotonsPerSteradianPerMas(Beam); // per mm², centre bin
        double analytic = 0.0;
        for (int i = 0; i < Beam.EnergiesKeV.Count; i++) analytic += Beam.Fluence[i] * receptor.AbsorbedKeV(Beam.EnergiesKeV[i]); // 1 m, normal incidence
        Assert.Equal(analytic, blank, analytic * 0.01);
    }

    [Fact]
    public void Focused_grid_passes_primary_and_stops_oblique_scatter()
    {
        FocusedLinearGrid grid = FocusedLinearGrid.TableGrid;
        double tp = grid.Transmission(0.0, 50);
        Assert.InRange(tp, 0.55, 0.85); // open fraction 0.8 times the aluminium interspace
        Assert.True(grid.Transmission(0.1, 50) < 0.25 * tp, "a ray 5.7° off the strips crosses several lead strips");
        Assert.True(grid.Transmission(0.02, 50) < tp);
        Assert.Equal(grid.Transmission(0.05, 60), grid.Transmission(-0.05, 60), 12);
        // On the panel edge the strips lean towards the focus: a ray from the focus is aligned with them.
        var n = new Vec3(0, 1, 0);
        Vec3 fromFocus = new Vec3(150, grid.FocusMm, 0).Normalized();
        Assert.Equal(0.0, grid.TanDelta(fromFocus, 150, new Vec3(1, 0, 0), n), 12);
    }

    [Fact]
    public void Grid_lowers_the_scatter_reaching_the_panel()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var g = ProjectionGeometry.AnteriorPosterior(Vec3.Zero, panelY: 120, sourceToImageMm: 1100, pitchMm: 4, columns: 60, rows: 60);
        TransportGrid slab = Slab(200);
        CsiReceptor receptor = CsiReceptor.Reference();
        ScatterImage open = RadiographMonteCarlo.Scatter(slab, g, Beam, receptor, null, 20, 60_000, 7, cancellationToken: ct);
        ScatterImage gridded = RadiographMonteCarlo.Scatter(slab, g, Beam, receptor, FocusedLinearGrid.TableGrid, 20, 60_000, 7, cancellationToken: ct);
        int centre = 30 * 60 + 30;
        Assert.True(open.EnergyKeVPerMas[centre] > 0);
        Assert.InRange(gridded.EnergyKeVPerMas[centre] / open.EnergyKeVPerMas[centre], 0.03, 0.4);
    }
}
