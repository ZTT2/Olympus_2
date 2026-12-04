using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.Imaging.Render;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.SimRad;
using SkiaSharp;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Iodine as a voxel material and the contrast phases on RATIC 12358's body (D217; explicit: need the phantoms, their labels and the
/// source series on the data drive). Like-for-like as D208's montage: the real 0.8 mm slices averaged to 5 mm with the simulated Gaussian
/// profile, the simulated slices in the source's own field (512 x 0.702 mm), so organ circles placed on the real images apply to both.
/// Output (numbers and PNGs) to OLYMPUS_MONTAGE_DIR, default D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\phases.
/// </summary>
public sealed class ContrastPhaseMontageTests
{
    private const string Phantoms = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\";
    private const string V1 = Phantoms + "ratic-12358-body-1.ovox", V2 = Phantoms + "ratic-12358-body-2.ovox";
    private const string Labels = Phantoms + "ratic-12358-body-1.labels15.nii.gz";
    private const string Series = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\body\ratic-12358-11810";
    private const string DefaultDir = @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\phases";
    private const double SourcePixelMm = 0.702;

    /// <summary>An organ circle on the real 5 mm image at <paramref name="Z"/> (D208's), and whether the organ carries iodine.</summary>
    private sealed record Roi(string Organ, double Z, int Col, int Row, int Radius, bool Enhanced);

    private static readonly Roi[] Rois =
    [
        new("liver", 1650, 110, 290, 14, true), new("spleen", 1650, 400, 305, 10, true), new("aorta", 1650, 290, 266, 6, true),
        new("muscle (paraspinal)", 1650, 225, 365, 8, false), new("kidney", 1600, 368, 295, 10, true),
        new("aorta", 1600, 282, 249, 6, true), new("bone (vertebral body)", 1600, 268, 295, 10, false), new("fat (subcutaneous)", 1530, 33, 256, 7, false),
        new("muscle (gluteal)", 1330, 170, 375, 7, false), new("bladder", 1330, 300, 240, 10, true),
    ];

    /// <summary>Cited CT numbers (120 kV) per organ and phase (NC, arterial, PV, delayed); NaN where none is cited (D217's table).</summary>
    private static readonly Dictionary<string, double[]> Cited = new()
    {
        ["liver"] = [60.8, 60.8 + 25, 60.8 + 55.9, 60.8 + 36.3],
        ["spleen"] = [50.4, double.NaN, 50.4 + 81.2, double.NaN],
        ["kidney"] = [35.4, double.NaN, 35.4 + 158.7, double.NaN],
        ["aorta"] = [41.6, 41.6 + 316.9, double.NaN, 90.0],
    };

    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? DefaultDir;

    private static CtVoxelVolume Load(string path)
    {
        using FileStream f = File.OpenRead(path);
        return OvoxFormat.Read(f).Volume;
    }

    private static CtImageVolume Simulate(CtAcquisitionRequest request) =>
        new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, null, TestContext.Current.CancellationToken).Volume;

    private static CtAcquisitionRequest Request(CtVoxelVolume body, double[] zs, IodineMap? iodine) =>
        SimRadCt.VoxelBodyAcquisition(body, 12358) with { SliceZMm = zs, FieldOfViewMm = 512 * SourcePixelMm, VoxelIodine = iodine };

    [Fact(Explicit = true)]
    public void Iodine_closes_the_enhanced_organs_on_the_real_series()
    {
        CtVoxelVolume body = Load(V1);
        BodyLabels labels = BodyLabels.Load(Labels);
        double[] zs = [.. Rois.Select(r => r.Z).Distinct().Order()];
        List<float[]> real = RealFiveMm(Series, zs);
        ContrastPhantom pv = ContrastPhases.At(body, labels, ContrastPhase.PortalVenous, SimRadCt.VoxelBodyAnchorWaterMm);
        CtImageVolume asBone = Simulate(Request(body, zs, null)), asIodine = Simulate(Request(pv.Volume, zs, pv.Iodine));
        var lines = new List<string>
        {
            "Like-for-like on RATIC 12358 series 11810 (v1 phantom, 120 kV, D208 technique): sim with iodine as water + bone (D208) and as iodine (D217)",
            "organ | z mm | real | sim water+bone | sim iodine | iodine - real | water+bone - real",
        };
        var misses = new List<string>();
        foreach (Roi roi in Rois)
        {
            int s = Array.IndexOf(zs, roi.Z);
            double r = Mean(roi, real[s]), b = Mean(roi, Slice(asBone, s)), i = Mean(roi, Slice(asIodine, s));
            string line = F($"{roi.Organ} | {roi.Z:F0} | {r:F1} | {b:F1} | {i:F1} | {i - r:+0.0;-0.0} | {b - r:+0.0;-0.0}");
            lines.Add(line);
            // enhanced within 5 HU of the real series; unenhanced within D208's tolerances (5 HU, bone 10: the iodine now hardens the beam
            // through the spine as iodine does, which lowers the vertebral body by ~5 HU against the water + bone stand-in)
            if (Math.Abs(i - r) > (roi.Organ.StartsWith("bone", StringComparison.Ordinal) ? 10.0 : 5.0)) misses.Add(line);
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "closure.txt"), lines);
        Assert.True(misses.Count == 0, string.Join("; ", misses));
    }

    [Fact(Explicit = true)]
    public void The_body_at_each_contrast_phase()
    {
        CtVoxelVolume body = Load(V2);
        BodyLabels labels = BodyLabels.Load(Labels);
        double[] montageZ = [1690, 1650, 1600, 1330];
        double[] zs = [.. montageZ.Concat(Rois.Select(r => r.Z)).Distinct().Order()];
        ContrastPhase[] phases = Enum.GetValues<ContrastPhase>();
        var images = new List<CtImageVolume>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (ContrastPhase phase in phases)
        {
            ContrastPhantom p = ContrastPhases.At(body, labels, phase, SimRadCt.VoxelBodyAnchorWaterMm);
            images.Add(Simulate(Request(p.Volume, zs, p.Iodine)));
        }
        var lines = new List<string>
        {
            F($"RATIC 12358 body v2 at each phase (120 kV, D208 technique, iodine as iodine; {zs.Length} slices x {phases.Length} phases in {clock.Elapsed.TotalSeconds:F0} s)"),
            "organ | z mm | " + string.Join(" | ", phases.Select(p => p + " sim (cited)")),
        };
        foreach (Roi roi in Rois)
        {
            int s = Array.IndexOf(zs, roi.Z);
            double[] cited = Cited.GetValueOrDefault(roi.Organ.Split(' ')[0], [double.NaN, double.NaN, double.NaN, double.NaN]);
            lines.Add(F($"{roi.Organ} | {roi.Z:F0} | ") + string.Join(" | ", phases.Select((p, k) =>
                F($"{Mean(roi, Slice(images[k], s)):F0}") + (double.IsNaN(cited[k]) ? "" : F($" ({cited[k]:F0})")))));
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "phases.txt"), lines);
        int[] picks = [.. montageZ.Select(z => Array.IndexOf(zs, z))];
        Montage(Path.Combine(Dir, "phases-soft-tissue.png"), picks, zs, images, phases, 40, 400);
        Montage(Path.Combine(Dir, "phases-angio.png"), picks, zs, images, phases, 150, 700);
    }

    [Fact(Explicit = true)]
    public void Iodine_enhancement_follows_the_tube_voltage()
    {
        CtVoxelVolume body = Load(V2);
        BodyLabels labels = BodyLabels.Load(Labels);
        double[] zs = [1600, 1650];
        ContrastPhantom pv = ContrastPhases.At(body, labels, ContrastPhase.PortalVenous, SimRadCt.VoxelBodyAnchorWaterMm);
        ContrastPhantom nc = ContrastPhases.At(body, labels, ContrastPhase.NonContrast, SimRadCt.VoxelBodyAnchorWaterMm);
        Roi[] rois = [.. Rois.Where(r => r.Enhanced && zs.Contains(r.Z))];
        double[] kvs = [80, 120, 140];
        var enhancement = new Dictionary<(double Kv, string Model), double[]>();
        foreach (double kv in kvs)
        {
            CtAcquisitionRequest Kv(CtAcquisitionRequest r) => r with { Kv = kv, Recipe = r.Recipe with { QuantumNoise = false } };
            CtImageVolume none = Simulate(Kv(Request(nc.Volume, zs, nc.Iodine)));
            CtImageVolume iodine = Simulate(Kv(Request(pv.Volume, zs, pv.Iodine)));
            CtImageVolume standIn = Simulate(Kv(Request(pv.Volume, zs, null)));
            enhancement[(kv, "iodine")] = [.. rois.Select(r => Mean(r, Slice(iodine, Array.IndexOf(zs, r.Z))) - Mean(r, Slice(none, Array.IndexOf(zs, r.Z))))];
            enhancement[(kv, "water+bone")] = [.. rois.Select(r => Mean(r, Slice(standIn, Array.IndexOf(zs, r.Z))) - Mean(r, Slice(none, Array.IndexOf(zs, r.Z))))];
        }
        double k120 = VoxelIodine.HuPerMgPerMl(120, SimRadCt.VoxelBodyAnchorWaterMm);
        var lines = new List<string>
        {
            "Enhancement (sim PV - sim non-contrast, no quantum noise) by tube voltage; ratio to 120 kV",
            F($"reference (XCOM, anchors' beam): k(80)/k(120) {VoxelIodine.HuPerMgPerMl(80, SimRadCt.VoxelBodyAnchorWaterMm) / k120:F2}, k(140)/k(120) {VoxelIodine.HuPerMgPerMl(140, SimRadCt.VoxelBodyAnchorWaterMm) / k120:F2}; Solbak et al., Eur Radiol Exp 2020;4:57: +59 % at 80 vs 120 kVp (1.59)"),
            "organ | z | model | 80 kV | 120 kV | 140 kV | 80/120 | 140/120",
        };
        var misses = new List<string>();
        for (int i = 0; i < rois.Length; i++)
            foreach (string model in new[] { "iodine", "water+bone" })
            {
                double e80 = enhancement[(80, model)][i], e120 = enhancement[(120, model)][i], e140 = enhancement[(140, model)][i];
                lines.Add(F($"{rois[i].Organ} | {rois[i].Z:F0} | {model} | {e80:F1} | {e120:F1} | {e140:F1} | {e80 / e120:F2} | {e140 / e120:F2}"));
                if (model == "iodine" && e120 > 50 && (e80 / e120 is < 1.5 or > 1.9)) misses.Add(F($"{rois[i].Organ} {rois[i].Z:F0}: 80/120 {e80 / e120:F2}"));
            }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "kv.txt"), lines);
        Assert.True(misses.Count == 0, string.Join("; ", misses));
    }

    /// <summary>
    /// How the simulated body reads each class's iodine (the measurement behind <see cref="ContrastEnhancementRow.IodineReading"/>): the
    /// simulated portal-venous minus non-contrast CT number (noise off) over the iodine HU the phantom puts there (its PV minus NC CT numbers
    /// under the same 5 mm profile, sampled at the ROI's pixels). With the table's readings in place every ratio should be ~1; the measured
    /// reading of a class is its table value times the ratio. Uses only the phantom and the simulator, not the real series.
    /// </summary>
    [Fact(Explicit = true)]
    public void Iodine_reading_in_the_simulated_body()
    {
        CtVoxelVolume body = Load(V2);
        BodyLabels labels = BodyLabels.Load(Labels);
        Roi[] rois = [.. Rois.Where(r => r.Enhanced)];
        double[] zs = [.. rois.Select(r => r.Z).Distinct().Order()];
        ContrastPhantom pv = ContrastPhases.At(body, labels, ContrastPhase.PortalVenous, SimRadCt.VoxelBodyAnchorWaterMm);
        ContrastPhantom nc = ContrastPhases.At(body, labels, ContrastPhase.NonContrast, SimRadCt.VoxelBodyAnchorWaterMm);
        CtAcquisitionRequest Quiet(CtAcquisitionRequest r) => r with { Recipe = r.Recipe with { QuantumNoise = false } };
        CtImageVolume simPv = Simulate(Quiet(Request(pv.Volume, zs, pv.Iodine))), simNc = Simulate(Quiet(Request(nc.Volume, zs, nc.Iodine)));
        var lines = new List<string> { "organ | z | phantom PV / sim PV HU | phantom NC / sim NC HU | phantom iodine HU (source) | sim PV - NC | ratio" };
        foreach (Roi roi in rois)
        {
            int s = Array.IndexOf(zs, roi.Z);
            double phPv = PhantomMean(roi, body), phNc = PhantomMean(roi, nc.Volume);
            double sPv = Mean(roi, Slice(simPv, s)), sNc = Mean(roi, Slice(simNc, s));
            lines.Add(F($"{roi.Organ} | {roi.Z:F0} | {phPv:F1} / {sPv:F1} | {phNc:F1} / {sNc:F1} | {phPv - phNc:F1} | {sPv - sNc:F1} | {(sPv - sNc) / (phPv - phNc):F3}"));
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "iodine-reading.txt"), lines);
    }

    /// <summary>The phantom's CT numbers over <paramref name="roi"/>'s pixels, weighted along z by the simulated 5 mm profile.</summary>
    private static double PhantomMean(Roi roi, CtVoxelVolume v)
    {
        double sigma = 1.05 * SimRadCt.SliceMm / (2 * Math.Sqrt(2 * Math.Log(2)));
        double sum = 0, total = 0;
        for (double dz = -3 * sigma; dz <= 3 * sigma; dz += 0.4)
        {
            double w = Math.Exp(-0.5 * dz * dz / (sigma * sigma));
            for (int y = roi.Row - roi.Radius; y <= roi.Row + roi.Radius; y++)
                for (int x = roi.Col - roi.Radius; x <= roi.Col + roi.Radius; x++)
                    if ((x - roi.Col) * (x - roi.Col) + (y - roi.Row) * (y - roi.Row) <= roi.Radius * roi.Radius)
                    {
                        // scanner (x, y) = image pixel centre; head-first supine: phantom y = -scanner y
                        var p = new Olympus.Simulation.Geometry.Vec3((x - 255.5) * SourcePixelMm, -(y - 255.5) * SourcePixelMm, roi.Z + dz);
                        sum += w * v.Sample(p);
                        total += w;
                    }
        }
        return sum / total;
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static float[] Slice(CtImageVolume v, int s)
    {
        int n = v.Columns * v.Rows;
        return v.Hu.AsSpan(s * n, n).ToArray();
    }

    private static double Mean(Roi roi, float[] image)
    {
        double sum = 0;
        int count = 0;
        for (int y = roi.Row - roi.Radius; y <= roi.Row + roi.Radius; y++)
            for (int x = roi.Col - roi.Radius; x <= roi.Col + roi.Radius; x++)
                if ((x - roi.Col) * (x - roi.Col) + (y - roi.Row) * (y - roi.Row) <= roi.Radius * roi.Radius)
                {
                    sum += image[y * 512 + x];
                    count++;
                }
        return sum / count;
    }

    /// <summary>The real series at each of <paramref name="zs"/> as a 5 mm slice (Gaussian profile, FWHM 1.05 x 5 mm, out to 3 sigma), HU.</summary>
    private static List<float[]> RealFiveMm(string folder, double[] zs)
    {
        Olympus_2.Services.Dicom.DicomSetup.EnsureInitialised();
        double sigma = 1.05 * SimRadCt.SliceMm / (2 * Math.Sqrt(2 * Math.Log(2)));
        var headers = Directory.GetFiles(folder, "*.dcm")
            .Select(f => (Path: f, Z: DicomFile.Open(f, FileReadOption.SkipLargeTags).Dataset.GetValues<double>(DicomTag.ImagePositionPatient)[2])).ToList();
        Assert.True(headers.Count > 700, $"only {headers.Count} slices in {folder}");
        var result = new List<float[]>();
        foreach (double z in zs)
        {
            var sum = new double[512 * 512];
            double total = 0;
            foreach ((string path, double hz) in headers.Where(h => Math.Abs(h.Z - z) <= 3 * sigma))
            {
                double w = Math.Exp(-0.5 * (hz - z) * (hz - z) / (sigma * sigma));
                float[] hu = ReadHu(path);
                for (int i = 0; i < hu.Length; i++) sum[i] += w * hu[i];
                total += w;
            }
            result.Add([.. sum.Select(v => (float)(v / total))]);
        }
        return result;
    }

    private static float[] ReadHu(string path)
    {
        DicomDataset ds = DicomFile.Open(path).Dataset;
        if (ds.InternalTransferSyntax.IsEncapsulated) ds = ds.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
        double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
        IPixelData px = PixelDataFactory.Create(DicomPixelData.Create(ds), 0);
        var hu = new float[px.Width * px.Height];
        for (int y = 0; y < px.Height; y++)
            for (int x = 0; x < px.Width; x++) hu[y * px.Width + x] = (float)(px.GetPixel(x, y) * slope + intercept);
        return hu;
    }

    /// <summary>One row per slice, one column per phase, windowed at <paramref name="level"/> / <paramref name="width"/>.</summary>
    private static void Montage(string path, int[] picks, double[] zs, List<CtImageVolume> images, ContrastPhase[] phases, double level, double width)
    {
        const int tile = 384, label = 22;
        using var bitmap = new SKBitmap(phases.Length * tile, picks.Length * (tile + label));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int r = 0; r < picks.Length; r++)
            for (int c = 0; c < phases.Length; c++)
            {
                using SKBitmap img = Gray(Slice(images[c], picks[r]), 512, level, width);
                canvas.DrawBitmap(img, new SKRect(c * tile, r * (tile + label) + label, (c + 1) * tile, (r + 1) * (tile + label)));
                canvas.DrawText(F($"{phases[c]} {zs[picks[r]]:F0} mm (W{width:F0} L{level:F0})"), c * tile + 6, r * (tile + label) + 17, font, paint);
            }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    private static SKBitmap Gray(float[] hu, int size, double level, double width)
    {
        var bmp = new SKBitmap(size, size, SKColorType.Gray8, SKAlphaType.Opaque);
        var bytes = new byte[size * size];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)Math.Clamp((hu[i] - (level - width / 2)) / width * 255.0, 0, 255);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
        return bmp;
    }
}
