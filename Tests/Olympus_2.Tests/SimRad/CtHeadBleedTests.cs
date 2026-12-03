using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Bleeds painted into the real voxel head and simulated with Sim Med's head recipe (explicit: needs the downloaded phantom, OLYMPUS_OVOX
/// or the app's data folder). Writes float32 HU slices (row-major, 512 x 512, display rows top = anterior) per bleed set to
/// OLYMPUS_MONTAGE_DIR/tag/slice_+0.0.f32 and the painted volume and thickness per bleed to OLYMPUS_MONTAGE_DIR/tag/bleeds.txt.
/// OLYMPUS_BLEEDS: "tag|kind|side|thicknessMm|azimuthDeg|elevationDeg[;…]", or "tag|Intraparenchymal|side|volumeMl|site[|ageHours]" and
/// "tag|Contusion|side|volumeMl|site[|ageHours]" (several bleeds of one tag paint together); OLYMPUS_MASS_EFFECT=0
/// paints without mass effect (D188). OLYMPUS_FRACTURES: "tag|side|azimuthDeg|elevationDeg|lengthMm|widthMm|orientationDeg|depressionMm[;…]"
/// cuts skull fractures into the set of that tag (CSF kinds: Subarachnoid, SubarachnoidBasal, Intraventricular).
/// </summary>
public class CtHeadBleedTests
{
    /// <summary>A 6 mm bone shell around 30 HU brain (radius 75 mm), 1.5 mm voxels.</summary>
    private static CtVoxelVolume Skull()
    {
        const int n = 116;
        const double d = 1.5, o = -(n - 1) / 2.0 * d;
        var hu = new short[n * n * n];
        for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = o + i * d, y = o + j * d, z = o + k * d, r = Math.Sqrt(x * x + y * y + z * z);
                    hu[((long)k * n + j) * n + i] = (short)(r < 75 ? 30 : r < 81 ? 1000 : -1000);
                }
        return new CtVoxelVolume("test-skull", 1, n, n, n, d, d, d, new Olympus.Simulation.Geometry.Vec3(o, o, o), 120, hu);
    }

    [Fact]
    public void Sim_Med_s_brain_bleed_paints_an_acute_left_subdural_into_the_real_head()
    {
        CtVoxelVolume head = Skull();
        Models.SimMed.SimImagingRequest plain = SimRadImagingTests.Request("ct-head");
        Models.SimMed.SimImagingRequest bleeding = plain with { Complications = [Models.SimMed.ComplicationKind.IntracranialHaemorrhage] };
        Assert.Empty(SimRadCt.BleedsFor(plain));
        IntracranialBleed bleed = Assert.Single(SimRadCt.BleedsFor(bleeding));
        Assert.Equal((BleedKind.AcuteSubdural, BleedSide.Left), (bleed.Kind, bleed.Side));

        var anatomy = Olympus.Simulation.Phantoms.Anatomy.AnatomicalPhantom.AdultMale;
        CtAcquisitionRequest normal = SimRadCt.Acquisition(new SimRadJob(plain, anatomy, Path.GetTempPath()), head);
        CtAcquisitionRequest bled = SimRadCt.Acquisition(new SimRadJob(bleeding, anatomy, Path.GetTempPath()), head);
        Assert.Same(head, normal.VoxelBase);
        Assert.NotSame(head, bled.VoxelBase);
        Assert.NotEqual(head.ContentHash, bled.VoxelBase!.ContentHash);
        Assert.Contains("subdural", SimRadCt.VoxelHeadBleedNoteStart, StringComparison.Ordinal);
    }

    [Fact(Explicit = true)]
    public void Bleeds_painted_into_the_real_head_and_simulated()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_OVOX")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Olympus", "Olympus2", "RealAnatomy", "phantoms", "cq500-ct-98-head-6.ovox");
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? Path.Combine(Path.GetTempPath(), "olympus-head-bleeds");
        string spec = Environment.GetEnvironmentVariable("OLYMPUS_BLEEDS") ?? "sdh|AcuteSubdural|Left|12|80|25;edh|Epidural|Right|18|100|5";
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(ovox)) head = OvoxFormat.Read(f).Volume;
        foreach (IGrouping<string, string[]> set in spec.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split('|')).GroupBy(p => p[0]))
        {
            var bleeds = set.Select(Parse).ToList();
            var fractures = (Environment.GetEnvironmentVariable("OLYMPUS_FRACTURES") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Split('|')).Where(p => p[0] == set.Key).Select(p => new SkullFracture(Enum.Parse<BleedSide>(p[1]),
                    double.Parse(p[2], CultureInfo.InvariantCulture), double.Parse(p[3], CultureInfo.InvariantCulture), double.Parse(p[4], CultureInfo.InvariantCulture),
                    double.Parse(p[5], CultureInfo.InvariantCulture), double.Parse(p[6], CultureInfo.InvariantCulture), double.Parse(p[7], CultureInfo.InvariantCulture))).ToList();
            var clock = Stopwatch.StartNew();
            PaintedHead painted = CtLesions.Paint(head, bleeds, fractures, massEffect: Environment.GetEnvironmentVariable("OLYMPUS_MASS_EFFECT") != "0");
            double paintSeconds = clock.Elapsed.TotalSeconds;
            clock.Restart();
            CtAcquisitionRequest request = SimRadCt.VoxelHeadAcquisition(painted.Volume, 1);
            CtImageVolume v = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, null, ct).Volume;
            string outDir = Path.Combine(dir, set.Key);
            Directory.CreateDirectory(outDir);
            int n = v.Columns * v.Rows;
            for (int s = 0; s < v.SliceCount; s++)
            {
                var bytes = new byte[n * sizeof(float)];
                Buffer.BlockCopy(v.Hu, s * n * sizeof(float), bytes, 0, bytes.Length);
                File.WriteAllBytes(Path.Combine(outDir, string.Create(CultureInfo.InvariantCulture, $"slice_{v.SliceCentresZMm[s]:+0.0;-0.0}.f32")), bytes);
            }
            // the painted phantom itself (raw thin slices nearest each simulated slice; int16 HU, Ny rows x Nx columns, + dims in bleeds.txt)
            CtVoxelVolume pv = painted.Volume;
            foreach (double zc in v.SliceCentresZMm)
            {
                int k = (int)Math.Round((zc - pv.OriginMm.Z) / pv.DzMm);
                if (k < 0 || k >= pv.Nz) continue;
                var raw = new byte[pv.Nx * pv.Ny * 2];
                Buffer.BlockCopy(pv.Hu, k * pv.Nx * pv.Ny * 2, raw, 0, raw.Length);
                File.WriteAllBytes(Path.Combine(outDir, string.Create(CultureInfo.InvariantCulture, $"phantom_{zc:+0.0;-0.0}.i16")), raw);
            }
            File.AppendAllText(Path.Combine(outDir, "dims.txt"), string.Create(CultureInfo.InvariantCulture,
                $"{pv.Nx} {pv.Ny} {pv.Nz} {pv.DxMm} {pv.DyMm} {pv.DzMm} {pv.OriginMm.X} {pv.OriginMm.Y} {pv.OriginMm.Z}"));            File.WriteAllLines(Path.Combine(outDir, "bleeds.txt"), bleeds.Select((b, i) => string.Create(CultureInfo.InvariantCulture,
                $"{b.Kind} {b.Side} asked {b.ThicknessMm} mm: painted {painted.MaxThicknessMm[i]:F1} mm, {painted.VolumesMl[i]:F0} mL; paint {paintSeconds:F1} s, simulate {clock.Elapsed.TotalSeconds:F1} s")));
            Assert.All(painted.VolumesMl, ml => Assert.True(ml > 1.0));
        }
    }

    /// <summary>
    /// One OLYMPUS_BLEEDS entry: "tag|kind|side|thicknessMm|azimuthDeg|elevationDeg" under the table, or
    /// "tag|Intraparenchymal|side|volumeMl|site[|ageHours]" and "tag|Contusion|side|volumeMl|site[|ageHours]" inside the brain
    /// (site a <see cref="ParenchymalSite"/>).
    /// </summary>
    private static IntracranialBleed Parse(string[] p)
    {
        double D(int i) => double.Parse(p[i], CultureInfo.InvariantCulture);
        BleedKind kind = Enum.Parse<BleedKind>(p[1]);
        BleedSide side = Enum.Parse<BleedSide>(p[2]);
        return kind switch
        {
            BleedKind.Intraparenchymal => IntracranialBleed.Intraparenchymal(side, D(3), Enum.Parse<ParenchymalSite>(p[4]), p.Length > 5 ? D(5) : 12.0),
            BleedKind.Contusion => IntracranialBleed.Contusion(side, D(3), Enum.Parse<ParenchymalSite>(p[4]), p.Length > 5 ? D(5) : 24.0),
            _ => new IntracranialBleed(kind, side, D(3), D(4), D(5)),
        };
    }
}
