using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Iodine as a voxel material (D217): its CT number per mg/mL, its projection and the contrast phases of a labelled body.</summary>
public sealed class VoxelIodineTests
{
    private const double WaterRadiusMm = 80.0, InsertRadiusMm = 25.0, IodineMgPerMl = 10.0;
    private static readonly Vec3 InsertCentre = new(35, 20, 0);

    [Fact]
    public void One_mg_per_ml_adds_the_quoted_ct_number_and_more_at_low_kv()
    {
        // ~25-30 HU per mg I/mL at 120 kVp is the usual figure; the body's anchors (175 mm water) give 27.5.
        double k80 = VoxelIodine.HuPerMgPerMl(80, 175), k120 = VoxelIodine.HuPerMgPerMl(120, 175), k140 = VoxelIodine.HuPerMgPerMl(140, 175);
        Assert.InRange(k120, 25.0, 30.0);
        Assert.InRange(k80 / k120, 1.4, 1.75);
        Assert.InRange(k140 / k120, 0.8, 0.9);
        Assert.True(VoxelIodine.HuPerMgPerMl(120) > k120, "a softer (head-sized) reference beam reads iodine higher");
        // The K edge (33.17 keV) is in the tables.
        Assert.True(VoxelIodine.MuPerMmPerMgPerMl(33.3) > 4 * VoxelIodine.MuPerMmPerMgPerMl(33.0));
    }

    /// <summary>A water cylinder (radius 80 mm) whose insert is water with 10 mg I/mL, 0.5 mm voxels, 3 slices; and that insert's iodine map.</summary>
    private static (CtVoxelVolume Volume, IodineMap Iodine) IodinatedCylinder(double k)
    {
        const double d = 0.5;
        const int n = 380, nz = 3;
        var hu = new short[n * n * nz];
        var steps = new ushort[hu.Length];
        var origin = new Vec3(-(n - 1) * d / 2, -(n - 1) * d / 2, -1.0);
        for (int kz = 0; kz < nz; kz++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double cw = 0, ci = 0;
                    for (int sj = 0; sj < 4; sj++)
                        for (int si = 0; si < 4; si++)
                        {
                            double x = origin.X + (i + (si - 1.5) / 4) * d, y = origin.Y + (j + (sj - 1.5) / 4) * d;
                            if (x * x + y * y <= WaterRadiusMm * WaterRadiusMm) cw += 1.0 / 16;
                            double ix = x - InsertCentre.X, iy = y - InsertCentre.Y;
                            if (ix * ix + iy * iy <= InsertRadiusMm * InsertRadiusMm) ci += 1.0 / 16;
                        }
                    long o = (kz * n + j) * n + i;
                    ushort s = (ushort)Math.Round(ci * IodineMgPerMl / IodineMap.StepMgPerMl);
                    steps[o] = s;
                    hu[o] = (short)Math.Round(CtVoxelVolume.AirHu * (1 - cw) + k * s * IodineMap.StepMgPerMl);
                }
        return (new CtVoxelVolume("test-iodine-cylinder", 1, n, n, nz, d, d, 1.0, origin, 120, hu), new IodineMap(n, n, nz, k, steps));
    }

    [Fact]
    public void Iodine_voxels_give_their_exact_line_integrals_with_one_energy()
    {
        const double keV = 60.0;
        double k = VoxelIodine.HuPerMgPerMl(120);
        (CtVoxelVolume v, IodineMap iodine) = IodinatedCylinder(k);
        FanBeamGeometry g = UnitGeometry(24);
        Sinogram s = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, ProjectorSpectrum.Monoenergetic(keV, g.Channels),
            PhantomMaterialLibrary.BuiltIn, iodine: iodine).Project([0.0], TestContext.Current.CancellationToken);
        double muAir = MaterialMixing.LinearAttenuationPerCm(PhantomMaterialLibrary.BuiltIn.Resolve("air-dry"), keV) / 10.0;
        double muW = MaterialMixing.LinearAttenuationPerCm(BuiltInMaterials.Water, keV) / 10.0 - muAir;
        double muI = IodineMgPerMl * VoxelIodine.MuPerMmPerMgPerMl(keV);
        var water = new Disc(0, 0, WaterRadiusMm, 0);
        var insert = new Disc(InsertCentre.X, -InsertCentre.Y, InsertRadiusMm, 0);
        int compared = 0, throughIodine = 0;
        double worst = 0;
        for (int view = 0; view < g.ViewsPerRotation; view++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(view, c, 0.0);
                double lw = Chord(ray.Origin, ray.Direction, water), li = Chord(ray.Origin, ray.Direction, insert);
                if (lw == 0 || Math.Min(Math.Abs(Dist(ray, water)), Math.Abs(Dist(ray, insert))) < 5.0) continue;
                double expected = muW * lw + muI * li;
                worst = Math.Max(worst, Math.Abs(s[0, view, c] - expected) / expected);
                compared++;
                if (li > 0) throughIodine++;
            }
        Assert.True(compared > 5000 && throughIodine > 1000, $"{compared} rays, {throughIodine} through iodine");
        Assert.True(worst < 0.005, $"worst relative error {worst:P2}");
    }

    private static double Dist(Ray ray, Disc d) =>
        Math.Abs((d.X - ray.Origin.X) * ray.Direction.Y - (d.Y - ray.Origin.Y) * ray.Direction.X) - d.RadiusMm;

    [Fact]
    public void An_empty_iodine_map_projects_exactly_as_no_map()
    {
        (CtVoxelVolume v, IodineMap full) = IodinatedCylinder(VoxelIodine.HuPerMgPerMl(120));
        FanBeamGeometry g = UnitGeometry(12);
        ProjectorSpectrum spectrum = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, 120));
        var empty = new IodineMap(full.Nx, full.Ny, full.Nz, full.SourceHuPerMgPerMl, new ushort[full.Steps.Length]);
        Sinogram without = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, spectrum, PhantomMaterialLibrary.BuiltIn)
            .Project([0.0], TestContext.Current.CancellationToken);
        Sinogram with = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, spectrum, PhantomMaterialLibrary.BuiltIn, iodine: empty)
            .Project([0.0], TestContext.Current.CancellationToken);
        Assert.Equal(without.Values, with.Values);
    }

    [Fact]
    public void Polyenergetic_iodine_hardens_unlike_its_water_and_bone_stand_in()
    {
        // The same CT numbers with and without the map: at the source kV through a body-sized cylinder the iodine attenuates differently from
        // the water + bone the anchors would make of it (the D208 enhanced-organ error), and more so at 80 kV.
        double k = VoxelIodine.HuPerMgPerMl(120);
        (CtVoxelVolume v, IodineMap iodine) = IodinatedCylinder(k);
        FanBeamGeometry g = UnitGeometry(12);
        foreach (double kv in new[] { 80.0, 120.0 })
        {
            ProjectorSpectrum spectrum = ProjectorSpectrum.EnergyIntegrating(CtBeam.ForUnit(Unit, kv));
            Sinogram asBone = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, spectrum, PhantomMaterialLibrary.BuiltIn)
                .Project([0.0], TestContext.Current.CancellationToken);
            Sinogram asIodine = new VoxelProjector(v, PhantomPlacement.Default.ToTransform(), g, spectrum, PhantomMaterialLibrary.BuiltIn, iodine: iodine)
                .Project([0.0], TestContext.Current.CancellationToken);
            double diff = asIodine.Values.Zip(asBone.Values, (a, b) => Math.Abs(a - b)).Max();
            Assert.True(diff > 1e-3, $"{kv} kV: iodine and its stand-in differ by only {diff:E2}");
        }
    }

    // A small labelled body: 0.75 mm voxels, 1.5 mm labels. Fat everywhere, a liver block, an aorta block, a vertebra, an unlabelled vessel
    // far from bone and an unlabelled bright voxel next to the vertebra.
    private const int N = 64, Nz = 4;
    private static readonly Dictionary<int, string> Classes = new() { [5] = "liver", [52] = "aorta", [27] = "vertebrae_L5" };

    private static (CtVoxelVolume Volume, BodyLabels Labels) Body()
    {
        var hu = new short[N * N * Nz];
        var ids = new byte[(N / 2) * (N / 2) * (Nz / 2)];
        for (int k = 0; k < Nz; k++)
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    (short h, byte id) = (i, j) switch
                    {
                        ( >= 4 and < 24, >= 4 and < 24) => ((short)97, (byte)5),
                        ( >= 40 and < 48, >= 8 and < 16) => ((short)257, (byte)52),
                        ( >= 40 and < 56, >= 40 and < 56) => ((short)700, (byte)27),
                        ( >= 8 and < 12, >= 44 and < 48) => ((short)200, (byte)0),   // a mesenteric vessel
                        ( >= 56 and < 58, >= 44 and < 48) => ((short)300, (byte)0),  // bone edge the labels missed
                        _ => ((short)-100, (byte)0),
                    };
                    hu[(k * N + j) * N + i] = h;
                    if (i % 2 == 0 && j % 2 == 0 && k % 2 == 0) ids[((k / 2) * (N / 2) + j / 2) * (N / 2) + i / 2] = id;
                }
        return (new CtVoxelVolume("test-body", 1, N, N, Nz, 0.75, 0.75, 0.75, new Vec3(0, 0, 0), 120, hu),
            new BodyLabels(N / 2, N / 2, Nz / 2, 1.5, 1.5, 1.5, ids, Classes));
    }

    private static short Hu(CtVoxelVolume v, int i, int j) => v.Hu[(1 * N + j) * N + i];

    [Fact]
    public void Contrast_phases_remove_and_rescale_the_iodine_of_each_class()
    {
        (CtVoxelVolume body, BodyLabels labels) = Body();
        const double water = 175.0;
        double k = VoxelIodine.HuPerMgPerMl(120, water);

        // Iodine reads below the reference HU per mg/mL in a body (IodineReading), so the decomposition finds more of it than k alone says.
        double liverReading = ContrastPhases.Rows.Single(r => r.Name == "liver").IodineReading, vessel = ContrastPhases.VesselReading;
        ContrastPhantom pv = ContrastPhases.At(body, labels, ContrastPhase.PortalVenous, water);
        Assert.Equal((97 - 60.8) / (k * liverReading), pv.Iodine.At(10, 10, 1), 3);
        Assert.Equal((257 - 41.6) / (k * vessel), pv.Iodine.At(44, 12, 1), 3);
        Assert.Equal(Math.Round(41.6 + (257 - 41.6) / vessel), Hu(pv.Volume, 44, 12));   // the reference beam's CT number
        Assert.Equal(0.0, pv.Iodine.At(48, 48, 1));                     // bone
        Assert.Equal(0.0, pv.Iodine.At(56, 46, 1));                     // unlabelled, next to bone
        Assert.Equal((200 - 40.8) / (k * vessel), pv.Iodine.At(10, 46, 1), 3);   // unlabelled vessel
        Assert.Equal(0.0, pv.Iodine.At(30, 30, 1));                     // fat

        ContrastPhantom nc = ContrastPhases.At(body, labels, ContrastPhase.NonContrast, water);
        Assert.Equal(61, Hu(nc.Volume, 10, 10));
        Assert.Equal(42, Hu(nc.Volume, 44, 12));
        Assert.Equal(41, Hu(nc.Volume, 10, 46));
        Assert.Equal(700, Hu(nc.Volume, 48, 48));
        Assert.Equal(300, Hu(nc.Volume, 56, 46));
        Assert.Equal(-100, Hu(nc.Volume, 30, 30));
        Assert.All(nc.Iodine.Steps, s => Assert.Equal(0, s));

        ContrastPhantom art = ContrastPhases.At(body, labels, ContrastPhase.Arterial, water);
        // aorta read at 41.6 + 317 (Taguchi 2018) in the body, i.e. 317 / reading above unenhanced on the reference beam
        Assert.Equal(Math.Round(41.6 + 317.0 / vessel), Hu(art.Volume, 44, 12));
        Assert.Equal(Math.Round(60.8 + (97 - 60.8) * 25.0 / 55.9 / liverReading), Hu(art.Volume, 10, 10));
        Assert.Equal(317.0 / (k * vessel), art.Iodine.At(44, 12, 1), 0.002);
        // The tissue under the iodine is the same at every phase.
        foreach ((int i, int j) in new[] { (10, 10), (44, 12), (10, 46), (30, 30) })
            Assert.Equal(Hu(nc.Volume, i, j), Hu(art.Volume, i, j) - k * art.Iodine.At(i, j, 1), 1.0);

        Assert.Same(art, ContrastPhases.At(body, labels, ContrastPhase.Arterial, water));   // cached
        Assert.Equal(pv.Iodine.Steps, ContrastPhases.Decompose(body, labels, water).Steps); // deterministic
    }
}
