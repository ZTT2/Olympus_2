using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

public class RadiographTracerTests
{
    [Fact]
    public void Anterior_posterior_geometry_puts_the_source_in_front_and_the_head_at_the_top()
    {
        var g = ProjectionGeometry.AnteriorPosterior(new Vec3(0, 0, 0), panelY: 150, sourceToImageMm: 1000, pitchMm: 1, columns: 11, rows: 21);
        Assert.Equal(1000, g.SourceToImageMm, 9);
        Assert.True(g.Source.Y < 0);                               // anterior is −y in LPS
        Assert.True(g.PixelCentre(0, 0).Z > g.PixelCentre(0, 20).Z);  // row 0 is towards the head
        Assert.True(g.PixelCentre(10, 0).X > g.PixelCentre(0, 0).X);  // columns towards the patient's left
        (double c, double r) = g.ProjectToPixels(new Vec3(0, 0, 0))!.Value;
        Assert.Equal(5, c, 9);
        Assert.Equal(10, r, 9);
    }

    [Fact]
    public void Projection_magnifies_by_the_source_distances()
    {
        var g = ProjectionGeometry.AnteriorPosterior(new Vec3(0, 0, 0), panelY: 500, sourceToImageMm: 1000, pitchMm: 1, columns: 101, rows: 101);
        // A point 10 mm off axis at y = 0 is 500 mm from the source: magnification 1000 / 500 = 2.
        (double c, _) = g.ProjectToPixels(new Vec3(10, 0, 0))!.Value;
        Assert.Equal(50 + 20, c, 9);
        Assert.Null(g.ProjectToPixels(g.Source - new Vec3(0, 1, 0)));
    }

    [Fact]
    public void Tile_culling_gives_the_same_chords_as_the_ct_projector()
    {
        CompiledPhantom compiled = CompiledPhantom.Compile(AnalyticProjectorGpuTests.CsgPhantom(), PhantomPlacement.Default);
        var reference = new AnalyticProjector(compiled, PhantomMaterialLibrary.BuiltIn, UnitGeometry(16),
            ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120)));
        var tracer = new RadiographTracer(compiled);
        // A small, oblique-ish view through the CSG test phantom (the panel at +y, source at −y, slightly off the phantom axis).
        var g = ProjectionGeometry.AnteriorPosterior(new Vec3(5, 0, 3), panelY: 160, sourceToImageMm: 900, pitchMm: 2.7, columns: 97, rows: 41);
        var got = new double[g.PixelCount][];
        tracer.TraceAll(g, (pixel, _, _, _, weighted) => got[pixel] = weighted.ToArray(),
            cancellationToken: TestContext.Current.CancellationToken);

        int checkedRays = 0, hitRays = 0;
        for (int pixel = 0; pixel < g.PixelCount; pixel += 7)
        {
            Vec3 to = g.PixelCentre(pixel % g.Columns, pixel / g.Columns);
            Vec3 d = to - g.Source;
            IReadOnlyList<MaterialChord> expected = reference.MaterialChords(new Ray(g.Source, d.Normalized()), d.Length);
            for (int m = 0; m < tracer.MaterialKeys.Count; m++)
            {
                double want = expected.Where(c => c.MaterialKey == tracer.MaterialKeys[m]).Sum(c => c.DensityWeightedLengthMm);
                Assert.Equal(want, got[pixel][m], 6);
            }
            checkedRays++;
            if (expected.Count > 0) hitRays++;
        }
        Assert.True(hitRays > checkedRays / 4, $"only {hitRays} of {checkedRays} rays hit the phantom");
    }
}
