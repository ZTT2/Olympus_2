using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>Step 3.2a: the analytic projector against closed-form sinograms, priority resolution, spectra, sub-ray MTF and determinism.</summary>
public class AnalyticProjectorTests
{
    private const double Kev = 60.0;
    private static readonly SimulatedUnitDefinition Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
    private static readonly FanBeamGeometry UnitGeometry = FanBeamGeometry.FromUnit(Unit);
    private static readonly ProjectorOptions NoSubRays = new() { DetectorSubRays = 1, FocalSpotSubRays = 1 };

    private static FanBeamGeometry Views(int views) => new(UnitGeometry.SourceToIsocentreMm, UnitGeometry.SourceToDetectorMm, UnitGeometry.Channels,
        UnitGeometry.ChannelPitchRad, UnitGeometry.QuarterDetectorOffset, views, UnitGeometry.FocalSpotFwhmMm);

    private static PhantomDefinition Phantom(params PhantomRegion[] regions) => new(1, "projector-test", 1, "Projector test", "", [new PhantomModule("m", regions)]);

    private static double MuPerMm(PhantomMaterial m, double kev) => MaterialMixing.LinearAttenuationPerCm(m, kev) / 10.0;

    private static AnalyticProjector Projector(PhantomDefinition p, FanBeamGeometry g, ProjectorSpectrum s, ProjectorOptions? o = null, PhantomPlacement? placement = null) =>
        new(CompiledPhantom.Compile(p, placement ?? PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, g, s, o ?? NoSubRays);

    /// <summary>Chord (mm) of a line through an in-plane ellipse (centre, unit axis e1, semi-axes a along e1 and b across), independent of the library's solids.</summary>
    private static double EllipseChord(Vec3 o, Vec3 d, Vec3 centre, Vec3 e1, double a, double b)
    {
        var e2 = new Vec3(-e1.Y, e1.X, 0);
        Vec3 r = o - centre;
        double x = r.Dot(e1) / a, y = r.Dot(e2) / b, dx = d.Dot(e1) / a, dy = d.Dot(e2) / b;
        double qa = dx * dx + dy * dy, qb = x * dx + y * dy, qc = x * x + y * y - 1.0, disc = qb * qb - qa * qc;
        return disc > 0.0 ? 2.0 * Math.Sqrt(disc) / qa : 0.0;
    }

    private static void AssertClose(double expected, double actual, string where) =>
        Assert.True(Math.Abs(actual - expected) <= 1e-6 * Math.Abs(expected) + 1e-12, $"{where}: expected {expected:R}, got {actual:R}");

    [Fact]
    public void Centred_cylinder_projection_is_mu_times_the_analytic_chord()
    {
        const double r = 100.0;
        FanBeamGeometry g = Views(12);
        var p = Phantom(new PhantomRegion("m/water", CylinderSpec.Circular(2 * r, 200), "water", 0));
        Sinogram sino = Projector(p, g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels)).Project([0.0], TestContext.Current.CancellationToken);
        double dmu = MuPerMm(BuiltInMaterials.Water, Kev) - MuPerMm(BuiltInMaterials.Air, Kev);
        int hit = 0;
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                double d = g.SourceToIsocentreMm * Math.Abs(Math.Sin(g.ChannelAngleRad(c)));
                double chord = d < r ? 2.0 * Math.Sqrt(r * r - d * d) : 0.0;
                if (chord > 0) hit++;
                AssertClose(dmu * chord, sino[0, v, c], $"view {v} channel {c}");
            }
        Assert.True(hit > 3000);
    }

    [Fact]
    public void Off_centre_ellipsoid_with_a_placement_matches_the_analytic_chord()
    {
        // Ellipsoid at phantom (20, 15, 0), turned 25° about z; placement HFS, rotated 10° and offset (5, −8, 0) mm.
        var solid = new EllipsoidSpec(new Vec3(60, 35, 40)) { Transform = TransformSpec.RotZ(25, 20, 15, 0) };
        var placement = new PhantomPlacement(5, -8, 0, 10, PatientOrientation.HeadFirst);
        FanBeamGeometry g = Views(9);
        AnalyticProjector proj = Projector(Phantom(new PhantomRegion("m/ell", solid, "pmma", 0)), g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels), placement: placement);
        Sinogram sino = proj.Project([0.0], TestContext.Current.CancellationToken);
        // Hand transform phantom → scanner (HFS: y → −y, then 10° about z, then the offset).
        static Vec3 ToScanner(Vec3 q)
        {
            double t = 10.0 * Math.PI / 180.0, x = q.X, y = -q.Y;
            return new Vec3(x * Math.Cos(t) - y * Math.Sin(t) + 5, x * Math.Sin(t) + y * Math.Cos(t) - 8, q.Z);
        }
        double a25 = 25.0 * Math.PI / 180.0;
        Vec3 centre = ToScanner(new Vec3(20, 15, 0));
        Vec3 e1 = ToScanner(new Vec3(20 + Math.Cos(a25), 15 + Math.Sin(a25), 0)) - centre;
        double dmu = MuPerMm(BuiltInMaterials.Pmma, Kev) - MuPerMm(BuiltInMaterials.Air, Kev);
        int hit = 0;
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(v, c, 0.0);
                double chord = EllipseChord(ray.Origin, ray.Direction, centre, e1, 60, 35);
                if (chord > 0) hit++;
                AssertClose(dmu * chord, sino[0, v, c], $"view {v} channel {c}");
            }
        Assert.True(hit > 1000);
    }

    [Fact]
    public void Higher_priority_insert_replaces_the_body_on_its_chord()
    {
        // ACR-like: water body, a 25 mm bone insert at phantom (44.3, 44.3) → scanner (44.3, −44.3) for HFS.
        var body = new PhantomRegion("m/body", CylinderSpec.Circular(200, 40), "water", 0);
        var insert = new PhantomRegion("m/insert", CylinderSpec.Circular(25, 40, TransformSpec.At(44.3, 44.3, 0)), "acr-bone-mimic", 10);
        FanBeamGeometry g = Views(8);
        AnalyticProjector proj = Projector(Phantom(insert, body), g, ProjectorSpectrum.Monoenergetic(Kev, g.Channels));
        Sinogram sino = proj.Project([0.0], TestContext.Current.CancellationToken);
        double air = MuPerMm(BuiltInMaterials.Air, Kev), water = MuPerMm(BuiltInMaterials.Water, Kev), bone = MuPerMm(CtPhantomMaterials.BoneMimic, Kev);
        var ins = new Vec3(44.3, -44.3, 0);
        int through = 0;
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, double len) = g.NominalRay(v, c, 0.0);
                double lb = EllipseChord(ray.Origin, ray.Direction, Vec3.Zero, new Vec3(1, 0, 0), 100, 100);
                double li = EllipseChord(ray.Origin, ray.Direction, ins, new Vec3(1, 0, 0), 12.5, 12.5);
                AssertClose((water - air) * (lb - li) + (bone - air) * li, sino[0, v, c], $"view {v} channel {c}");
                if (li > 5.0)
                {
                    through++;
                    var chords = proj.MaterialChords(ray, len).ToDictionary(m => m.MaterialKey, m => m.LengthMm);
                    Assert.Equal(li, chords["acr-bone-mimic"], 9);
                    Assert.Equal(lb - li, chords["water"], 9);
                }
            }
        Assert.True(through > 100);
    }

    [Fact]
    public void Two_energy_spectrum_matches_the_hand_computed_log_of_the_weighted_transmission()
    {
        const double r = 80.0;
        FanBeamGeometry g = Views(4);
        var p = Phantom(new PhantomRegion("m/water", CylinderSpec.Circular(2 * r, 100), "water", 0));
        Sinogram sino = Projector(p, g, ProjectorSpectrum.Shared([40.0, 80.0], [3.0, 7.0], g.Channels)).Project([0.0], TestContext.Current.CancellationToken);
        double d40 = MuPerMm(BuiltInMaterials.Water, 40) - MuPerMm(BuiltInMaterials.Air, 40);
        double d80 = MuPerMm(BuiltInMaterials.Water, 80) - MuPerMm(BuiltInMaterials.Air, 80);
        for (int c = 0; c < g.Channels; c += 7)
        {
            double d = g.SourceToIsocentreMm * Math.Abs(Math.Sin(g.ChannelAngleRad(c)));
            double l = d < r ? 2.0 * Math.Sqrt(r * r - d * d) : 0.0;
            AssertClose(-Math.Log(0.3 * Math.Exp(-d40 * l) + 0.7 * Math.Exp(-d80 * l)), sino[0, 1, c], $"channel {c}");
        }
        // Beam hardening: the polychromatic value is below the mean-mu line integral through the centre.
        Assert.True(sino[0, 0, g.Channels / 2] < (0.3 * d40 + 0.7 * d80) * 2 * r);
    }

    [Fact]
    public void Output_is_bit_identical_for_one_thread_and_all_threads()
    {
        var body = new PhantomRegion("m/body", CylinderSpec.Circular(200, 40), "water", 0);
        var insert = new PhantomRegion("m/insert", CylinderSpec.Circular(25, 40, TransformSpec.At(44.3, 44.3, 0)), "acr-bone-mimic", 10);
        FanBeamGeometry g = Views(16);
        ProjectorSpectrum s = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120));
        var one = Projector(Phantom(body, insert), g, s, new ProjectorOptions { DetectorSubRays = 2, FocalSpotSubRays = 2, MaxDegreeOfParallelism = 1 });
        var all = Projector(Phantom(body, insert), g, s, new ProjectorOptions { DetectorSubRays = 2, FocalSpotSubRays = 2, ViewsPerChunk = 1 });
        float[] a = one.Project([-5.0, 5.0], TestContext.Current.CancellationToken).Values;
        float[] b = all.Project([-5.0, 5.0], TestContext.Current.CancellationToken).Values;
        Assert.Equal(a.Length, b.Length);
        Assert.True(a.AsSpan().SequenceEqual(b));
        Assert.Contains(a, x => x > 1.0f);
    }

    [Fact]
    public void Gauss_hermite_rule_integrates_normal_moments()
    {
        (double[] x, double[] w) = SubRayPattern.GaussHermite(5);
        Assert.Equal(1.0, w.Sum(), 12);
        Assert.Equal(0.0, x.Zip(w, (a, b) => a * b).Sum(), 12);
        Assert.Equal(1.0, x.Zip(w, (a, b) => a * a * b).Sum(), 10);
        Assert.Equal(3.0, x.Zip(w, (a, b) => Math.Pow(a, 4) * b).Sum(), 9);
        Assert.Equal(15.0, x.Zip(w, (a, b) => Math.Pow(a, 6) * b).Sum(), 8);
    }
}
