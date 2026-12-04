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

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// The Sim Med body recipe on the voxel body beside the same person's real scan (D208; explicit: needs the phantom and RATIC 12358's
/// series 11810 on the data drive). The real 0.8 mm slices are averaged to 5 mm with the simulated slice's own Gaussian profile (FWHM
/// 1.05 x 5 mm) and the simulated slices are put at the same positions in the source's field (512 x 0.702 mm), so the pairs are
/// pixel-aligned. Organ HU (circles placed on the real images) are compared; montages (soft tissue and bone windows), a numbers file and,
/// with OLYMPUS_BODY_DUMP=1, the raw slices (float32 HU, 512 x 512, for the noise power checks) go to OLYMPUS_MONTAGE_DIR.
/// </summary>
public sealed class SimRadBodyMontageTests
{
    private const string DefaultOvox = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\ratic-12358-body-2.ovox";
    private const string DefaultSeries = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\body\ratic-12358-11810";
    private const string DefaultDir = @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\body-sim";
    private const double SourcePixelMm = 0.702;

    /// <summary>What <c>ratic-12358-body@2</c> adds inside the labelled liver (D215, the user's "brighten its liver").</summary>
    private const double LiverBrighteningHu = 48;

    /// <summary>An organ circle on the real 5 mm image at <paramref name="Z"/> (table mm): centre column and row, radius in pixels.</summary>
    private sealed record Roi(string Organ, double Z, int Col, int Row, int Radius, double ToleranceHu);

    private static readonly Roi[] Rois =
    [
        // Tolerances (D208): 5 HU for unenhanced tissue; iodine-enhanced organs 10 HU (12 for the aorta), because the projector stands in
        // water + bone for iodine, whose CT number falls faster as the beam hardens (measured: spleen -8, kidney -7, aorta +4 to +9 HU).
        new("liver", 1650, 110, 290, 14, 5), new("spleen", 1650, 400, 305, 10, 10), new("aorta", 1650, 290, 266, 6, 12),
        new("muscle (paraspinal)", 1650, 225, 365, 8, 5), new("kidney (cortex and medulla)", 1600, 368, 295, 10, 10),
        new("aorta", 1600, 282, 249, 6, 12), new("bone (vertebral body)", 1600, 268, 295, 10, 10), new("fat (subcutaneous)", 1530, 33, 256, 7, 5),
        new("muscle (gluteal)", 1330, 170, 375, 7, 5), new("bladder", 1330, 300, 240, 10, 10),
    ];

    private static readonly double[] MontageZ = [1290, 1330, 1410, 1490, 1570, 1610, 1650, 1690, 1770, 1810];

    [Fact(Explicit = true)]
    public void Sim_med_body_beside_the_real_series()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(ovox)) body = OvoxFormat.Read(f).Volume;
        double[] zs = [.. MontageZ.Concat(Rois.Select(r => r.Z)).Distinct().Order()];
        List<(double Z, float[] Hu)> real = RealFiveMm(Environment.GetEnvironmentVariable("OLYMPUS_BODY_SERIES") ?? DefaultSeries, zs);

        CtAcquisitionRequest request = SimRadCt.VoxelBodyAcquisition(body, 12358) with { SliceZMm = zs, FieldOfViewMm = 512 * SourcePixelMm };
        request = Tuned(request, Environment.GetEnvironmentVariable("OLYMPUS_BODY_RUN"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        CtImageVolume sim = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, null, ct).Volume;
        clock.Stop();
        Assert.Equal(512, sim.Columns);
        int n = sim.Columns * sim.Rows;
        float[] Sim(double z) => sim.Hu.AsSpan(Array.IndexOf(zs, z) * n, n).ToArray();
        float[] Real(double z) => real[Array.IndexOf(zs, z)].Hu;

        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? DefaultDir;
        Directory.CreateDirectory(dir);
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"{request.Recipe.Name}: {request.MAs} mAs, {request.Recipe.Views} views, {request.Recipe.Rebinning} rebinning, upsampling {request.Recipe.FilteredUpsampling}, noise {request.Recipe.QuantumNoise}, anchors {request.VoxelAnchorHardeningWaterMm?.ToString(CultureInfo.InvariantCulture) ?? "100"} mm water; {zs.Length} slices in {clock.Elapsed.TotalSeconds:F1} s"),
            "organ | z mm | mean real / sim (HU) | sim - real | SD real / sim",
        };
        var misses = new List<string>();
        foreach (Roi roi in Rois)
        {
            int[] idx = Circle(roi);
            float[] r = Real(roi.Z), m = Sim(roi.Z);
            double mr = idx.Average(i => r[i]), ms = idx.Average(i => m[i]);
            // @2 brightens the liver on purpose (D215): its sim reads that much above the real series, with an enhanced organ's tolerance
            // (the brightened liver hardens like the other enhanced organs: measured +41 of the +48)
            bool brightened = roi.Organ == "liver" && body.Version >= 2;
            double intended = brightened ? LiverBrighteningHu : 0, tolerance = brightened ? 10 : roi.ToleranceHu;
            string line = string.Create(CultureInfo.InvariantCulture, $"{roi.Organ} | {roi.Z:F0} | {mr:F1} / {ms:F1} | {ms - mr:+0.0;-0.0}{(brightened ? $" (intended +{intended:F0})" : "")} | {Sd(idx, r):F1} / {Sd(idx, m):F1}");
            lines.Add(line);
            if (Math.Abs(ms - mr - intended) > tolerance) misses.Add(line);
        }
        File.WriteAllLines(Path.Combine(dir, "numbers.txt"), lines);
        int[] picks = [.. MontageZ.Select(z => Array.IndexOf(zs, z))];
        Montage(Path.Combine(dir, "soft-tissue.png"), picks, zs, real, sim, n, 40, 400);
        Montage(Path.Combine(dir, "bone.png"), picks, zs, real, sim, n, 400, 1800);
        if (Environment.GetEnvironmentVariable("OLYMPUS_BODY_DUMP") == "1")
            for (int s = 0; s < zs.Length; s++)
            {
                Dump(Path.Combine(dir, "raw", string.Create(CultureInfo.InvariantCulture, $"real_{zs[s]:F0}.f32")), real[s].Hu);
                Dump(Path.Combine(dir, "raw", string.Create(CultureInfo.InvariantCulture, $"sim_{zs[s]:F0}.f32")), Sim(zs[s]));
            }
        TestContext.Current.SendDiagnosticMessage("written to " + dir);
        Assert.True(misses.Count == 0, "Organs off the real series: " + string.Join("; ", misses));
    }

    /// <summary>
    /// Where the Sim Med body order's time goes (D208): OLYMPUS_BODY_SLICES slices (default 24) from the middle of the body, with the
    /// OLYMPUS_BODY_RUN overrides; seconds per pipeline stage to stage-times.txt in OLYMPUS_MONTAGE_DIR.
    /// </summary>
    [Fact(Explicit = true)]
    public void Sim_med_body_stage_times()
    {
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(ovox)) body = OvoxFormat.Read(f).Volume;
        int count = int.Parse(Environment.GetEnvironmentVariable("OLYMPUS_BODY_SLICES") ?? "24", CultureInfo.InvariantCulture);
        CtAcquisitionRequest request = Tuned(SimRadCt.VoxelBodyAcquisition(body, 12358), Environment.GetEnvironmentVariable("OLYMPUS_BODY_RUN"));
        int skip = Math.Max(0, (request.SliceZMm.Count - count) / 2);
        request = request with { SliceZMm = request.SliceZMm.Skip(skip).Take(count).ToArray() };
        var times = new StageClock();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, times, TestContext.Current.CancellationToken);
        times.Report(null);
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? DefaultDir;
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "stage-times.txt"),
            [string.Create(CultureInfo.InvariantCulture, $"{request.SliceZMm.Count} slices, {request.Recipe.Views} views, upsampling {request.Recipe.FilteredUpsampling}: {clock.Elapsed.TotalSeconds:F1} s"), .. times.Lines]);
    }

    /// <summary>Seconds from each stage's first progress report to the next stage's (synchronous, unlike <see cref="Progress{T}"/>).</summary>
    private sealed class StageClock : IProgress<PipelineProgress?>
    {
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private string? _stage;
        private double _start;

        public List<string> Lines { get; } = [];

        public void Report(PipelineProgress? value)
        {
            if (value?.Stage == _stage) return;
            double now = _clock.Elapsed.TotalSeconds;
            if (_stage is not null) Lines.Add(string.Create(CultureInfo.InvariantCulture, $"{_stage}: {now - _start:F1} s"));
            _stage = value?.Stage;
            _start = now;
        }
    }

    /// <summary>
    /// OLYMPUS_BODY_RUN overrides for the technique search: "mAs|views|rebinning linear/cubic|filtered upsampling|noise 1/0|seed|anchor water mm", each
    /// part optional.
    /// </summary>
    private static CtAcquisitionRequest Tuned(CtAcquisitionRequest request, string? run)
    {
        if (string.IsNullOrWhiteSpace(run)) return request;
        string[] p = run.Split('|');
        string Part(int i) => p.Length > i ? p[i] : "";
        double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        SimulationRecipe recipe = request.Recipe;
        if (Part(1).Length > 0) recipe = recipe with { Views = (int)D(Part(1)) };
        if (Part(2).Length > 0) recipe = recipe with { Rebinning = Enum.Parse<RebinInterpolation>(Part(2), ignoreCase: true) };
        if (Part(3).Length > 0) recipe = recipe with { FilteredUpsampling = (int)D(Part(3)) };
        if (Part(4).Length > 0) recipe = recipe with { QuantumNoise = Part(4) == "1" };
        return request with
        {
            MAs = Part(0).Length > 0 ? D(Part(0)) : request.MAs,
            Seed = Part(5).Length > 0 ? ulong.Parse(Part(5), CultureInfo.InvariantCulture) : request.Seed,
            VoxelAnchorHardeningWaterMm = Part(6).Length > 0 ? D(Part(6)) : request.VoxelAnchorHardeningWaterMm,
            Recipe = recipe,
        };
    }

    private static int[] Circle(Roi roi) =>
    [
        .. Enumerable.Range(0, 512 * 512).Where(i =>
        {
            int x = i % 512 - roi.Col, y = i / 512 - roi.Row;
            return x * x + y * y <= roi.Radius * roi.Radius;
        }),
    ];

    private static double Sd(int[] idx, float[] v) { double mean = idx.Average(i => v[i]); return Math.Sqrt(idx.Average(i => (v[i] - mean) * (v[i] - mean))); }

    /// <summary>
    /// The real series at each of <paramref name="zs"/> as a 5 mm slice: its thin slices weighted by the simulated profile (a Gaussian of
    /// FWHM 1.05 x 5 mm, out to 3 sigma), in HU.
    /// </summary>
    private static List<(double Z, float[] Hu)> RealFiveMm(string folder, double[] zs)
    {
        Olympus_2.Services.Dicom.DicomSetup.EnsureInitialised();
        double sigma = 1.05 * SimRadCt.SliceMm / (2 * Math.Sqrt(2 * Math.Log(2)));
        var headers = Directory.GetFiles(folder, "*.dcm")
            .Select(f => (Path: f, Z: DicomFile.Open(f, FileReadOption.SkipLargeTags).Dataset.GetValues<double>(DicomTag.ImagePositionPatient)[2]))
            .ToList();
        Assert.True(headers.Count > 700, $"only {headers.Count} slices in {folder}");
        var cache = new Dictionary<string, float[]>();
        var result = new List<(double, float[])>();
        foreach (double z in zs)
        {
            var near = headers.Where(h => Math.Abs(h.Z - z) <= 3 * sigma).ToList();
            var sum = new double[512 * 512];
            double total = 0;
            foreach ((string path, double hz) in near)
            {
                double w = Math.Exp(-0.5 * (hz - z) * (hz - z) / (sigma * sigma));
                if (!cache.TryGetValue(path, out float[]? hu)) cache[path] = hu = ReadHu(path);
                for (int i = 0; i < hu.Length; i++) sum[i] += w * hu[i];
                total += w;
            }
            result.Add((z, sum.Select(v => (float)(v / total)).ToArray()));
        }
        return result;
    }

    private static float[] ReadHu(string path)
    {
        DicomDataset ds = DicomFile.Open(path).Dataset;
        if (ds.InternalTransferSyntax.IsEncapsulated) ds = ds.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
        double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
        IPixelData px = PixelDataFactory.Create(DicomPixelData.Create(ds), 0);
        Assert.Equal(512, px.Width);
        var hu = new float[px.Width * px.Height];
        for (int y = 0; y < px.Height; y++)
            for (int x = 0; x < px.Width; x++) hu[y * px.Width + x] = (float)(px.GetPixel(x, y) * slope + intercept);
        return hu;
    }

    private static void Dump(string path, float[] hu)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new byte[hu.Length * sizeof(float)];
        Buffer.BlockCopy(hu, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(path, bytes);
    }

    private static void Montage(string path, int[] picks, double[] zs, List<(double Z, float[] Hu)> real, CtImageVolume sim, int n, double level, double width)
    {
        const int tile = 384, label = 22;
        int cols = 4, rowsOfPairs = (picks.Length + cols / 2 - 1) / (cols / 2);
        using var bitmap = new SKBitmap(cols * tile, rowsOfPairs * (tile + label));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int p = 0; p < picks.Length; p++)
        {
            int s = picks[p], row = p / (cols / 2), col0 = (p % (cols / 2)) * 2;
            for (int k = 0; k < 2; k++)
            {
                float[] v = k == 0 ? real[s].Hu : sim.Hu.AsSpan(s * n, n).ToArray();
                using SKBitmap img = Gray(v, 512, level, width);
                var dest = new SKRect((col0 + k) * tile, row * (tile + label) + label, (col0 + k + 1) * tile, (row + 1) * (tile + label));
                canvas.DrawBitmap(img, dest);
                canvas.DrawText((k == 0 ? "REAL " : "SIM ") + zs[s].ToString("0", CultureInfo.InvariantCulture) + " mm",
                    (col0 + k) * tile + 6, row * (tile + label) + 17, font, paint);
            }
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
