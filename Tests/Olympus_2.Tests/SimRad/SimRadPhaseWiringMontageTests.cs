using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;
using SkiaSharp;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Contrast phases wired into Sim Rad's body CT (D219; explicit: needs RATIC 12358's body @2 and its labels on the data drive): the
/// portal-venous order through the phase engine against D208/D215's baked body, and one Sim Med order with a bleeding liver injury at
/// every phase. Output to OLYMPUS_MONTAGE_DIR, default D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\phase-wiring.
/// </summary>
public sealed class SimRadPhaseWiringMontageTests
{
    private const string Phantoms = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\";
    private const double SourcePixelMm = 0.702;

    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\phase-wiring";

    /// <summary>D208's organ circles on the source's own 512 x 0.702 mm field (column, row, radius in pixels).</summary>
    private static readonly (string Organ, double Z, int Col, int Row, int Radius)[] Rois =
    [
        ("liver", 1650, 110, 290, 14), ("spleen", 1650, 400, 305, 10), ("aorta", 1650, 290, 266, 6), ("muscle (paraspinal)", 1650, 225, 365, 8),
        ("kidney", 1600, 368, 295, 10), ("aorta", 1600, 282, 249, 6), ("bone (vertebral body)", 1600, 268, 295, 10),
        ("fat (subcutaneous)", 1530, 33, 256, 7), ("muscle (gluteal)", 1330, 170, 375, 7), ("bladder", 1330, 300, 240, 10),
    ];

    private static (CtVoxelVolume Body, BodyLabels Labels) Load()
    {
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(Phantoms + "ratic-12358-body-2.ovox")) body = OvoxFormat.Read(f).Volume;
        return (body, BodyLabels.Load(Phantoms + SimRadVoxelPhantoms.BodyOrganLabels.FileName));
    }

    private static CtImageVolume Simulate(CtAcquisitionRequest request) =>
        new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, null, TestContext.Current.CancellationToken).Volume;

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The contrast abdomen (portal venous) as D215 imaged it (the baked body, iodine projected as water and bone) and as D219 images it
    /// (the body through <see cref="ContrastPhases"/>, iodine as iodine): ROI means and the whole-slice difference, same slices and seed.
    /// </summary>
    [Fact(Explicit = true)]
    public void Portal_venous_through_the_phase_engine_against_the_baked_body()
    {
        (CtVoxelVolume body, BodyLabels labels) = Load();
        double[] zs = [.. Rois.Select(r => r.Z).Distinct().Order()];
        SimImagingRequest order = SimRadImagingTests.Request("ct-abdomen", orderId: 12358);
        var clock = Stopwatch.StartNew();
        ContrastPhantom pv = SimRadCt.PhasedBody(body, labels, order);
        double phaseSeconds = clock.Elapsed.TotalSeconds;
        CtAcquisitionRequest Slices(CtAcquisitionRequest r) => r with { SliceZMm = zs, FieldOfViewMm = 512 * SourcePixelMm };
        Simulate(Slices(SimRadCt.VoxelBodyAcquisition(body, order.OrderId)) with { SliceZMm = [zs[0]] });   // warm-up
        clock.Restart();
        CtImageVolume baked = Simulate(Slices(SimRadCt.VoxelBodyAcquisition(body, order.OrderId)));
        double bakedSeconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        CtImageVolume phased = Simulate(Slices(SimRadCt.VoxelBodyAcquisition(pv.Volume, order.OrderId, pv.Phase) with { VoxelIodine = pv.Iodine }));
        double phasedSeconds = clock.Elapsed.TotalSeconds;
        var lines = new List<string>
        {
            F($"ct-abdomen on ratic-12358-body@2: baked portal venous (D215) vs through ContrastPhases (D219); phase engine {phaseSeconds:F1} s"),
            F($"{zs.Length} slices simulated: baked {bakedSeconds:F1} s, phased with iodine {phasedSeconds:F1} s"),
            "organ | z | baked | phased | phased - baked",
        };
        foreach (var roi in Rois)
        {
            int s = Array.IndexOf(zs, roi.Z);
            double b = Mean(roi, Slice(baked, s)), p = Mean(roi, Slice(phased, s));
            lines.Add(F($"{roi.Organ} | {roi.Z:F0} | {b:F1} | {p:F1} | {p - b:+0.0;-0.0}"));
        }
        for (int s = 0; s < zs.Length; s++)
        {
            float[] a = Slice(baked, s), c = Slice(phased, s);
            double sum = 0, sumAbs = 0;
            int n = 0;
            for (int i = 0; i < a.Length; i++)
                if (a[i] > -200 && c[i] > -200) { sum += c[i] - a[i]; sumAbs += Math.Abs(c[i] - a[i]); n++; }
            lines.Add(F($"slice z {zs[s]:F0}: mean phased - baked {sum / n:+0.0;-0.0} HU, mean |difference| {sumAbs / n:F1} HU over {n} tissue pixels"));
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "pv-before-after.txt"), lines);
    }

    /// <summary>
    /// One Sim Med order (a contrast abdomen with a bleeding AAST grade III liver laceration and 600 mL of free blood) taken to every phase:
    /// rows through the blush, the liver above it, the kidneys and the pelvis; soft tissue window 40/400. Also the time each phase takes.
    /// </summary>
    [Fact(Explicit = true)]
    public void The_same_order_at_each_phase()
    {
        (CtVoxelVolume body, BodyLabels labels) = Load();
        SimImagingRequest baseOrder = SimRadImagingTests.Request("ct-abdomen", orderId: 11) with { Injuries = [SimRadCtInjuryTests.Liver(3, 600, true)] };
        var clock = Stopwatch.StartNew();
        PaintedBody painted = SimRadCt.PaintedBodyFor(body, labels, baseOrder);
        var lines = new List<string> { F($"paint grade III + 600 mL, bleeding: {clock.Elapsed.TotalSeconds:F1} s; {painted.Blush.Count} blush voxels ({painted.Blush.Count(b => b.Core > 0)} core)") };
        long plane = (long)body.Nx * body.Ny;
        long[] coreZ = [.. painted.Blush.Where(b => b.Core >= 0.5f).Select(b => b.Index / plane).Order()];
        double blushZ = body.OriginMm.Z + coreZ[coreZ.Length / 2] * body.DzMm;
        double[] zs = [Math.Round(blushZ + 25), Math.Round(blushZ), 1600, 1330];
        ContrastPhase[] phases = Enum.GetValues<ContrastPhase>();
        var images = new List<CtImageVolume>();
        foreach (ContrastPhase phase in phases)
        {
            clock.Restart();
            ContrastPhantom p = ContrastPhases.At(painted, labels, phase, SimRadCt.VoxelBodyAnchorWaterMm);
            double seconds = clock.Elapsed.TotalSeconds;
            CtAcquisitionRequest request = SimRadCt.VoxelBodyAcquisition(p.Volume, baseOrder.OrderId, phase) with
            {
                VoxelIodine = p.Iodine, SliceZMm = zs, FieldOfViewMm = 512 * SourcePixelMm,
            };
            images.Add(Simulate(request));
            lines.Add(F($"{phase}: phase engine {seconds:F1} s; blush core voxel phantom HU {Mean(painted.Blush.Where(b => b.Core == 1f).Select(b => (double)p.Volume.Hu[b.Index])):F0}, iodine {Mean(painted.Blush.Where(b => b.Core == 1f).Select(b => p.Iodine.Steps[b.Index] * IodineMap.StepMgPerMl)):F2} mg/mL"));
        }
        // the blush on the simulated slice: a 4-pixel circle at the core's centre (x, y) on the slice through it
        BlushVoxel[] centre = [.. painted.Blush.Where(b => b.Core == 1f)];
        double cx = centre.Average(b => body.OriginMm.X + b.Index % body.Nx * body.DxMm);
        double cy = centre.Average(b => body.OriginMm.Y + b.Index % plane / body.Nx * body.DyMm);
        var roi = ("blush", zs[1], (int)Math.Round(cx / SourcePixelMm + 255.5), (int)Math.Round(-cy / SourcePixelMm + 255.5), 4);
        for (int k = 0; k < phases.Length; k++)
            lines.Add(F($"{phases[k]}: simulated blush (4 px circle at column {roi.Item3}, row {roi.Item4}, z {zs[1]:F0}): {Mean(roi, Slice(images[k], 1)):F0} HU"));
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "phases-of-one-order.txt"), lines);
        Montage(Path.Combine(Dir, "phases-of-one-order.png"), zs, images, phases, 40, 400);
    }

    private static double Mean(IEnumerable<double> values)
    {
        double[] v = [.. values];
        return v.Length == 0 ? double.NaN : v.Average();
    }

    private static float[] Slice(CtImageVolume v, int s)
    {
        int n = v.Columns * v.Rows;
        return v.Hu.AsSpan(s * n, n).ToArray();
    }

    private static double Mean((string Organ, double Z, int Col, int Row, int Radius) roi, float[] image)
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

    private static void Montage(string path, double[] zs, List<CtImageVolume> images, ContrastPhase[] phases, double level, double width)
    {
        const int tile = 384, label = 22;
        using var bitmap = new SKBitmap(phases.Length * tile, zs.Length * (tile + label));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int r = 0; r < zs.Length; r++)
            for (int c = 0; c < phases.Length; c++)
            {
                float[] hu = Slice(images[c], r);
                using var bmp = new SKBitmap(512, 512, SKColorType.Gray8, SKAlphaType.Opaque);
                var bytes = new byte[512 * 512];
                for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)Math.Clamp((hu[i] - (level - width / 2)) / width * 255.0, 0, 255);
                System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
                canvas.DrawBitmap(bmp, new SKRect(c * tile, r * (tile + label) + label, (c + 1) * tile, (r + 1) * (tile + label)));
                canvas.DrawText(F($"{phases[c]} z {zs[r]:F0} mm"), c * tile + 6, r * (tile + label) + 17, font, paint);
            }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }
}
