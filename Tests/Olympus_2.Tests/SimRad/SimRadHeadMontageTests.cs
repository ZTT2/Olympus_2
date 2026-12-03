using System.Globalization;
using System.IO.Compression;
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
/// The Sim Med head recipe on the voxel head beside the scanner's own 5 mm images of the same person (D178; explicit: needs the
/// phantom and the CQ500-CT-98 zip). The simulated slices are put at the real series' positions and field (247 mm) so the pairs are
/// pixel-aligned. Writes montage PNGs (brain and bone windows) and a numbers file to OLYMPUS_MONTAGE_DIR (default the user's temp).
/// </summary>
public sealed class SimRadHeadMontageTests
{
    private const string DefaultOvox = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\cq500-ct-98-head-6.ovox";
    private const string DefaultZip = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\head\CQ500-CT-98.zip";
    private const string RealSeries = "CT PRE CONTRAST 5MM STD";

    [Fact(Explicit = true)]
    public void Sim_med_head_beside_the_real_5_mm_series()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(ovox)) head = OvoxFormat.Read(f).Volume;
        List<(double Z, float[] Hu, int Size)> real = ReadRealSeries(DefaultZip);
        double[] zs = real.Select(r => r.Z).ToArray();

        CtAcquisitionRequest request = SimRadCt.VoxelHeadAcquisition(head, 98) with { SliceZMm = zs, FieldOfViewMm = 247.0 };
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
        CtImageVolume sim = pipeline.Run(request, null, ct).Volume;
        Assert.Equal(512, sim.Columns);
        int n = sim.Columns * sim.Rows;

        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "olympus-simrad-montage");
        Directory.CreateDirectory(dir);
        var lines = new List<string> { "z mm | brain mean real / sim (HU) | brain SD real / sim | bone mean real / sim" };
        for (int s = 0; s < real.Count; s++)
        {
            float[] r = real[s].Hu, m = sim.Hu.AsSpan(s * n, n).ToArray();
            var brain = Enumerable.Range(0, n).Where(i => r[i] is > 20 and < 45 && Inner(i, 512)).ToArray();
            var bone = Enumerable.Range(0, n).Where(i => r[i] > 700).ToArray();
            if (brain.Length < 500) continue;
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{real[s].Z:+0.0;-0.0} | {brain.Average(i => r[i]):F1} / {brain.Average(i => m[i]):F1} | {Sd(brain, r):F1} / {Sd(brain, m):F1} | {(bone.Length > 0 ? bone.Average(i => r[i]) : 0):F0} / {(bone.Length > 0 ? bone.Average(i => m[i]) : 0):F0}"));
        }
        File.WriteAllLines(Path.Combine(dir, "numbers.txt"), lines);

        int[] picks = [.. new[] { -24.0, -9.0, 6.0, 21.0, 41.0, 61.0, 81.0, 96.0 }.Select(z => Array.IndexOf(zs, zs.OrderBy(x => Math.Abs(x - z)).First())).Distinct()];
        Montage(Path.Combine(dir, "brain.png"), picks, real, sim, n, 40, 80);
        Montage(Path.Combine(dir, "bone.png"), picks, real, sim, n, 600, 2800);
        TestContext.Current.SendDiagnosticMessage("written to " + dir);
    }

    /// <summary>
    /// The whole Sim Med head order at 512, 1024 and 2048 matrices (timing, series size) and a bone-window crop of the right temporal
    /// bone at each, upscaled to the same size, to see whether a finer grid shows more than the source's 0.48 mm voxels hold.
    /// </summary>
    [Fact(Explicit = true)]
    public void Sim_med_head_at_512_1024_and_2048()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_OVOX") ?? DefaultOvox;
        CtVoxelVolume head;
        using (FileStream f = File.OpenRead(ovox)) head = OvoxFormat.Read(f).Volume;
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "olympus-simrad-montage");
        Directory.CreateDirectory(dir);
        var lines = new List<string>();
        var crops = new List<(int Matrix, float[] Hu, int Size)>();
        const double cropMm = 70, cx = 85, cy = 165, cropZ = 6; // right petrous bone and mastoid (display mm from the top-left corner)
        foreach (int matrix in new[] { 512, 1024, 2048 })
        {
            CtAcquisitionRequest request = SimRadCt.VoxelHeadAcquisition(head, 98);
            request = request with { Recipe = request.Recipe with { Matrix = matrix } };
            var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            CtImageVolume v = pipeline.Run(request, null, ct).Volume;
            clock.Stop();
            long bytes = (long)v.Columns * v.Rows * 2 * v.SliceCount;
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{matrix}: {v.SliceCount} slices in {clock.Elapsed.TotalSeconds:F1} s, pixel {v.PixelSpacingMm:F3} mm, ~{bytes / 1e6:F0} MB of 16-bit pixels"));
            int s = Array.IndexOf(v.SliceCentresZMm.ToArray(), v.SliceCentresZMm.OrderBy(z => Math.Abs(z - cropZ)).First());
            int n = (int)Math.Round(cropMm / v.PixelSpacingMm);
            var crop = new float[n * n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    // display mm from the image's top-left corner (the same place at every matrix)
                    double x = cx - cropMm / 2 + c * v.PixelSpacingMm, y = cy - cropMm / 2 + r * v.PixelSpacingMm;
                    int col = (int)(x / v.PixelSpacingMm), row = (int)(y / v.PixelSpacingMm);
                    crop[r * n + c] = (uint)col < (uint)v.Columns && (uint)row < (uint)v.Rows ? v.Hu[(s * v.Rows + row) * v.Columns + col] : -1000f;
                }
            crops.Add((matrix, crop, n));
        }
        File.WriteAllLines(Path.Combine(dir, "matrix-timing.txt"), lines);
        const int tile = 560, label = 22;
        using var bitmap = new SKBitmap(tile * crops.Count, tile + label);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int i = 0; i < crops.Count; i++)
        {
            using SKBitmap img = Gray(crops[i].Hu, crops[i].Size, 600, 2800);
            canvas.DrawBitmap(img, new SKRect(i * tile, label, (i + 1) * tile, label + tile));
            canvas.DrawText($"SIM {crops[i].Matrix}x{crops[i].Matrix} (70 mm crop)", i * tile + 6, 17, font, paint);
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "matrix-temporal-bone.png"), data.ToArray());
        TestContext.Current.SendDiagnosticMessage(string.Join(" | ", lines));
    }

    /// <summary>
    /// Raw slices for the noise checks (D180): the Sim Med head recipe at the real 5 mm series' positions and field (247 mm), one run per
    /// entry of OLYMPUS_NPS_RUNS ("tag|ovox path|mAs|seed|noise on 1/0[|views|bone correction 1/0|z lo:hi|profile on the basis images 1/0|rebinning linear/cubic|filtered upsampling]", separated by ';'), each
    /// written as float32 HU (row-major,
    /// 512 x 512) to OLYMPUS_MONTAGE_DIR/tag/slice_+0.0.f32.
    /// </summary>
    [Fact(Explicit = true)]
    public void Sim_med_head_slices_for_the_noise_checks()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string runs = Environment.GetEnvironmentVariable("OLYMPUS_NPS_RUNS") ?? throw new InvalidOperationException("OLYMPUS_NPS_RUNS is not set");
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? throw new InvalidOperationException("OLYMPUS_MONTAGE_DIR is not set");
        double[] zs = ReadRealSeries(DefaultZip).Select(r => r.Z).ToArray();
        var heads = new Dictionary<string, CtVoxelVolume>();
        foreach (string run in runs.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] p = run.Split('|');
            if (!heads.TryGetValue(p[1], out CtVoxelVolume? head))
                using (FileStream f = File.OpenRead(p[1])) heads[p[1]] = head = OvoxFormat.Read(f).Volume;
            CtAcquisitionRequest request = SimRadCt.VoxelHeadAcquisition(head, int.Parse(p[3], CultureInfo.InvariantCulture));
            // optional: views, bone correction 1/0, z range "lo:hi" (mm)
            int views = p.Length > 5 && p[5].Length > 0 ? int.Parse(p[5], CultureInfo.InvariantCulture) : request.Recipe.Views;
            bool bone = p.Length <= 6 || p[6].Length == 0 || p[6] == "1";
            double[] z = zs;
            if (p.Length > 7 && p[7].Contains(':', StringComparison.Ordinal))
            {
                double lo = double.Parse(p[7].Split(':')[0], CultureInfo.InvariantCulture), hi = double.Parse(p[7].Split(':')[1], CultureInfo.InvariantCulture);
                z = zs.Where(v => v >= lo && v <= hi).ToArray();
            }
            request = request with
            {
                SliceZMm = z, FieldOfViewMm = 247.0, MAs = double.Parse(p[2], CultureInfo.InvariantCulture),
                Recipe = request.Recipe with { QuantumNoise = p[4] == "1", Views = views, BoneBeamHardeningCorrection = bone, SliceProfileInBasis = p.Length <= 8 || p[8] != "0",
                    Rebinning = p.Length > 9 && p[9].Length > 0 ? Enum.Parse<RebinInterpolation>(p[9], ignoreCase: true) : request.Recipe.Rebinning,
                    FilteredUpsampling = p.Length > 10 && p[10].Length > 0 ? int.Parse(p[10], CultureInfo.InvariantCulture) : request.Recipe.FilteredUpsampling },
            };
            CtImageVolume v = new CtAcquisitionPipeline(ComputeResolver.Resolve(ComputeOptions.Default), new InMemoryStageCache()).Run(request, null, ct).Volume;
            string outDir = Path.Combine(dir, p[0]);
            Directory.CreateDirectory(outDir);
            int n = v.Columns * v.Rows;
            for (int s = 0; s < v.SliceCount; s++)
            {
                var bytes = new byte[n * sizeof(float)];
                Buffer.BlockCopy(v.Hu, s * n * sizeof(float), bytes, 0, bytes.Length);
                File.WriteAllBytes(Path.Combine(outDir, string.Create(CultureInfo.InvariantCulture, $"slice_{v.SliceCentresZMm[s]:+0.0;-0.0}.f32")), bytes);
            }
        }
    }

    private static bool Inner(int i, int size) { int x = i % size, y = i / size; return Math.Abs(x - size / 2) < size / 3 && Math.Abs(y - size / 2) < size / 3; }

    private static double Sd(int[] idx, float[] v) { double mean = idx.Average(i => v[i]); return Math.Sqrt(idx.Average(i => (v[i] - mean) * (v[i] - mean))); }

    private static List<(double Z, float[] Hu, int Size)> ReadRealSeries(string zip)
    {
        Olympus_2.Services.Dicom.DicomSetup.EnsureInitialised();
        var slices = new List<(double, float[], int)>();
        using ZipArchive archive = ZipFile.OpenRead(zip);
        foreach (ZipArchiveEntry e in archive.Entries.Where(e => e.FullName.Contains(RealSeries, StringComparison.Ordinal) && e.Length > 0))
        {
            using var ms = new MemoryStream();
            using (Stream s = e.Open()) s.CopyTo(ms);
            ms.Position = 0;
            DicomDataset ds = DicomFile.Open(ms).Dataset;
            if (ds.InternalTransferSyntax.IsEncapsulated) ds = ds.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
            double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
            if (!ds.TryGetValues(DicomTag.ImagePositionPatient, out double[] ipp) || ipp.Length < 3)
                ipp = [0, 0, ds.GetSingleValueOrDefault(DicomTag.SliceLocation, double.NaN)];
            double z = ipp[2];
            Assert.False(double.IsNaN(z), e.FullName + " has no position");
            IPixelData px = PixelDataFactory.Create(DicomPixelData.Create(ds), 0);
            var hu = new float[px.Width * px.Height];
            for (int y = 0; y < px.Height; y++)
                for (int x = 0; x < px.Width; x++) hu[y * px.Width + x] = (float)(px.GetPixel(x, y) * slope + intercept);
            slices.Add((z, hu, px.Width));
        }
        return slices.OrderBy(t => t.Item1).ToList();
    }

    private static void Montage(string path, int[] picks, List<(double Z, float[] Hu, int Size)> real, CtImageVolume sim, int n, double level, double width)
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
                canvas.DrawText((k == 0 ? "REAL " : "SIM ") + real[s].Z.ToString("+0;-0", CultureInfo.InvariantCulture) + " mm",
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
