using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

public class PrimaryImageTests
{
    private static readonly TubeTechnique Technique = new(80, 12, 2.7);

    private static PhantomDefinition WaterSlab(double thicknessMm) => new(1, "slab", 1, "Water slab", "",
        [new PhantomModule("m", [new PhantomRegion("m/water", new BoxSpec(new Vec3(400, thicknessMm, 400)), "water", 0)])]);

    [Fact]
    public void Centre_pixel_matches_beer_lambert_summed_over_the_spectrum()
    {
        CompiledPhantom compiled = CompiledPhantom.Compile(WaterSlab(200), PhantomPlacement.Default);
        var g = ProjectionGeometry.AnteriorPosterior(Vec3.Zero, panelY: 150, sourceToImageMm: 1000, pitchMm: 1.0, columns: 5, rows: 5);
        XraySpectrum beam = TubeBeam.PerMasAt1m(Technique);
        CsiReceptor receptor = CsiReceptor.Reference();
        PrimarySignal s = PrimaryImage.Compute(new RadiographTracer(compiled), PhantomMaterialLibrary.BuiltIn, g, beam, receptor, groupKeV: 1.0,
            cancellationToken: TestContext.Current.CancellationToken);

        PhantomMaterial water = PhantomMaterialLibrary.BuiltIn.Resolve("water"), air = PhantomMaterialLibrary.BuiltIn.Resolve("air-dry");
        double expected = 0.0;
        for (int i = 0; i < beam.EnergiesKeV.Count; i++)
        {
            double e = beam.EnergiesKeV[i];
            if (beam.Fluence[i] <= 0) continue;
            double li = MaterialMixing.LinearAttenuationPerCm(water, e) * 20.0 + MaterialMixing.LinearAttenuationPerCm(air, e) * 80.0;
            expected += beam.Fluence[i] * Math.Exp(-li) * receptor.AbsorbedKeV(e);
        }
        expected *= 1.0; // 1 m, 1 mm² pixel, normal incidence
        Assert.Equal(expected, s.EnergyKeVPerMas[12], expected * 1e-4);
        Assert.True(s.EnergySquaredPerMas[12] > s.EnergyKeVPerMas[12] * 10, "the second moment is in keV²");
    }

    [Fact]
    public void Signal_falls_with_the_inverse_square_of_the_distance()
    {
        var empty = new PhantomDefinition(1, "none", 1, "Nothing", "", [new PhantomModule("m", [new PhantomRegion("m/dot", new SphereSpec(0.1) { Transform = TransformSpec.At(0, 0, 5000) }, "water", 0)])]);
        CompiledPhantom compiled = CompiledPhantom.Compile(empty, PhantomPlacement.Default);
        var tracer = new RadiographTracer(compiled);
        XraySpectrum beam = TubeBeam.PerMasAt1m(Technique);
        CsiReceptor receptor = CsiReceptor.Reference();
        double At(double sid)
        {
            var g = ProjectionGeometry.AnteriorPosterior(Vec3.Zero, panelY: 0, sourceToImageMm: sid, pitchMm: 1.0, columns: 1, rows: 1);
            return PrimaryImage.Compute(tracer, PhantomMaterialLibrary.BuiltIn, g, beam, receptor, cancellationToken: TestContext.Current.CancellationToken).EnergyKeVPerMas[0];
        }
        PhantomMaterial air = PhantomMaterialLibrary.BuiltIn.Resolve("air-dry");
        double Through(double mm)
        {
            (double[] e, double[] n) = PrimaryImage.Group(beam, 2.0);
            double sum = 0.0;
            for (int i = 0; i < e.Length; i++) sum += n[i] * receptor.AbsorbedKeV(e[i]) * Math.Exp(-MaterialMixing.LinearAttenuationPerCm(air, e[i]) * mm / 10.0);
            return sum;
        }
        double expected = 4.0 * Through(1000) / Through(2000); // 1/r², and the extra metre of air
        Assert.Equal(expected, At(1000) / At(2000), expected * 1e-6);
    }

    [Fact]
    public void Tube_output_is_tens_of_microgray_per_mas_at_one_metre()
    {
        double k = TubeBeam.AirKermaMicroGray(TubeBeam.PerMasAt1m(Technique));
        Assert.InRange(k, 20, 120); // order of magnitude only: radiographic tubes give tens of µGy/mAs at 1 m at 80 kV
        Assert.True(TubeBeam.AirKermaMicroGray(TubeBeam.PerMasAt1m(Technique with { Kvp = 100 })) > k);
    }

    [Fact]
    public void Anode_angle_between_tables_interpolates_the_spectra()
    {
        XraySpectrum a = TubeBeam.Unfiltered(80, 12), b = TubeBeam.Unfiltered(80, 16), m = TubeBeam.Unfiltered(80, 14);
        for (int i = 20; i < 70; i += 7) Assert.Equal((a.Fluence[i] + b.Fluence[i]) / 2, m.Fluence[i], Math.Abs(m.Fluence[i]) * 1e-12 + 1e-9);
    }

    [Fact]
    public void Every_dx_constant_names_its_source()
    {
        Assert.NotEmpty(DxReference.All);
        foreach ((string name, CitedValue v) in DxReference.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(v.Source), name);
            Assert.False(string.IsNullOrWhiteSpace(v.Where), name);
            Assert.Contains(v.Basis, new[] { "measured", "specification", "reference", "proxy", "generic" });
            if (v.Basis is "proxy" or "generic") Assert.False(string.IsNullOrWhiteSpace(v.Note), $"{name}: a {v.Basis} value says why");
        }
    }
}
