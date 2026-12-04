using System.Diagnostics;
using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.Imaging.Render;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;
using SkiaSharp;

namespace Olympus_2.Tests.SimRad;

/// <summary>
/// Sim Med's liver injury on the real body, for real (D215; explicit: needs RATIC 12358's body and labels, OLYMPUS_BODY_OVOX or the data
/// drive). Timings and a montage go to OLYMPUS_MONTAGE_DIR (default <c>D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\wired</c>).
/// </summary>
public sealed class SimRadLiverInjuryEndToEndTests
{
    /// <summary>
    /// The 90 s target of every CT order plus a little for painting (user 2026-12-03: "a little over 90 s" is acceptable for a more realistic
    /// result); Sim Med itself waits 5 minutes for CT (<see cref="SimImagingContract.TimeoutFor"/>).
    /// </summary>
    private static readonly TimeSpan TargetPerStudy = TimeSpan.FromSeconds(100);

    private static string Ovox => Environment.GetEnvironmentVariable("OLYMPUS_BODY_OVOX") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms\ratic-12358-body-2.ovox";
    private static string Dir => Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\wired";

    private static (CtVoxelVolume Body, BodyLabels Labels, TimeSpan Load) LoadReal()
    {
        Assert.True(File.Exists(Ovox), $"no phantom at {Ovox}");
        var sw = Stopwatch.StartNew();
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(Ovox)) body = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(Path.GetDirectoryName(Ovox)!, SimRadVoxelPhantoms.BodyOrganLabels.FileName));
        return (body, labels, sw.Elapsed);
    }

    /// <summary>Painting a grade III laceration with 600 mL of free blood, three times in one process (the first pays any one-off work).</summary>
    [Fact(Explicit = true)]
    public void Painting_the_real_body_timings()
    {
        (CtVoxelVolume body, BodyLabels labels, _) = LoadReal();
        SimImagingRequest order = SimRadImagingTests.Request("ct-trauma", orderId: 11) with { Injuries = [SimRadCtInjuryTests.Liver(3, 600, true)] };
        var lines = new List<string>();
        string? hash = null;
        for (int run = 0; run < 3; run++)
        {
            var sw = Stopwatch.StartNew();
            CtVoxelVolume painted = SimRadCt.PaintBody(body, labels, order);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"paint {run + 1}: {sw.Elapsed.TotalSeconds:F1} s"));
            hash ??= painted.ContentHash;
            Assert.Equal(hash, painted.ContentHash);
        }
        // a copy of the body is a new key for the shared fields, so they are built again: the same paint
        var copy = new CtVoxelVolume(body.Key, body.Version, body.Nx, body.Ny, body.Nz, body.DxMm, body.DyMm, body.DzMm, body.OriginMm, body.SourceKv, body.Hu);
        var fresh = Stopwatch.StartNew();
        Assert.Equal(hash, SimRadCt.PaintBody(copy, labels, order).ContentHash);
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"paint on a copy (fields rebuilt): {fresh.Elapsed.TotalSeconds:F1} s; hash {hash}"));
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "paint-timings.txt"), lines);
    }

    /// <summary>
    /// The built-in motorcycle crash (a grade III liver laceration on arrival, D207) run for 12 minutes, its trauma CT ordered and imaged on
    /// the real body inside the 90 s budget; a montage of the body series through the liver and pelvis (soft tissue window).
    /// </summary>
    [Fact(Explicit = true)]
    public async Task The_motorcycle_crash_trauma_ct_shows_its_liver_injury()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (CtVoxelVolume body, BodyLabels labels, TimeSpan load) = LoadReal();
        var capture = new Capture();
        var p = new PatientPhysiology(SimPatient.Default, imaging: capture);
        p.StartScenario(BuiltInScenarios.MotorcycleCrash);
        var v = p.Current;
        for (double t = 0; t < 12 * 60; t += 0.5) v = p.Step(v, 0.5);
        p.OrderImaging(ImagingStudies.Find("ct-trauma")!);
        for (int i = 0; i < 2000 && capture.Got is null; i++) v = p.Step(v, 0.5);
        SimImagingRequest order = capture.Got ?? throw new InvalidOperationException("no CT request");
        SimImagingInjury injury = Assert.Single(order.Injuries!);
        Assert.Equal(3, injury.Grade);

        string root = Path.Combine(Dir, "series");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var provider = new SimRadImaging(root, [new SimRadCt(() => ComputeOptions.Default, () => null, () => body, () => labels)]);
        var sw = Stopwatch.StartNew();
        SimImagingResult? result = await provider.MakeImagesAsync(order, ct);
        sw.Stop();

        Assert.NotNull(result);
        Assert.StartsWith(SimRadCt.VoxelBodyInjuryNoteStart, result.Findings, StringComparison.Ordinal);
        Assert.Contains("AAST grade III", result.Findings, StringComparison.Ordinal);
        string bodyFolder = Path.Combine(result.SeriesReference, "2-Body");
        string[] files = Directory.GetFiles(bodyFolder, "*.dcm");
        Assert.True(files.Length > 100, $"{files.Length} body slices");
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "end-to-end.txt"),
        [
            string.Create(CultureInfo.InvariantCulture, $"load body + labels {load.TotalSeconds:F1} s"),
            string.Create(CultureInfo.InvariantCulture, $"ct-trauma (paint + 2 series) {sw.Elapsed.TotalSeconds:F1} s"),
            string.Create(CultureInfo.InvariantCulture, $"injury: grade {injury.Grade}, {injury.BloodLostMl:F0} mL lost, actively bleeding {injury.ActivelyBleeding}, {injury.SecondsSinceOnset:F0} s"),
            result.Findings ?? "",
        ]);
        Montage(Path.Combine(Dir, "trauma-body-montage.png"), files, 8);
        InjuryPairs(Path.Combine(Dir, "trauma-liver-injury.png"), files, body, SimRadCt.PaintBody(body, labels, order));
        Assert.True(sw.Elapsed < TargetPerStudy, $"ct-trauma took {sw.Elapsed.TotalSeconds:F1} s");
    }

    /// <summary>
    /// The painted phantom (left) beside the simulated 5 mm slice (right) at four heights through what was painted (the 15th, 40th, 65th
    /// and 90th percentiles of the changed voxels), soft tissue window 40/400.
    /// </summary>
    private static void InjuryPairs(string path, string[] files, CtVoxelVolume body, CtVoxelVolume painted)
    {
        long plane = (long)body.Nx * body.Ny;
        var perSlice = new long[body.Nz];
        for (long n = 0; n < body.Hu.Length; n++) if (body.Hu[n] != painted.Hu[n]) perSlice[n / plane]++;
        long total = perSlice.Sum();
        var picks = new List<int>();
        foreach (double q in new[] { 0.15, 0.40, 0.65, 0.90 })
        {
            long run = 0;
            for (int k = body.Nz - 1; k >= 0; k--) { run += perSlice[k]; if (run >= q * total) { picks.Add(k); break; } }
        }
        Olympus_2.Services.Dicom.DicomSetup.EnsureInitialised();
        var slices = files.Select(f => (Path: f, Z: DicomFile.Open(f, FileReadOption.SkipLargeTags).Dataset.GetValues<double>(DicomTag.ImagePositionPatient)[2])).ToList();
        const int tile = 512, label = 22;
        using var bitmap = new SKBitmap(2 * tile, picks.Count * (tile + label));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int r = 0; r < picks.Count; r++)
        {
            int k = picks[r];
            double z = body.OriginMm.Z + k * body.DzMm;
            var s = slices.OrderBy(x => Math.Abs(x.Z - z)).First();
            var phantom = new byte[body.Nx * body.Ny];
            for (int j = 0; j < body.Ny; j++) // +y is anterior: the top of the image
                for (int i = 0; i < body.Nx; i++) phantom[(body.Ny - 1 - j) * body.Nx + i] = Window(painted.Hu[k * plane + (long)j * body.Nx + i]);
            using var left = Gray(phantom, body.Nx, body.Ny);
            using var right = Gray(Pixels(s.Path, out int w, out int h), w, h);
            float y0 = r * (tile + label) + label;
            canvas.DrawBitmap(left, new SKRect(0, y0, tile, y0 + tile));
            canvas.DrawBitmap(right, new SKRect(tile, y0, 2 * tile, y0 + tile));
            canvas.DrawText(string.Create(CultureInfo.InvariantCulture, $"PAINTED PHANTOM z {z:0} mm ({perSlice[k]} voxels changed)"), 6, y0 - 5, font, paint);
            canvas.DrawText(string.Create(CultureInfo.InvariantCulture, $"SIM 5 mm z {s.Z:0} mm"), tile + 6, y0 - 5, font, paint);
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    private static byte Window(double hu) => (byte)Math.Clamp((hu - (40 - 200)) / 400.0 * 255.0, 0, 255);

    private static byte[] Pixels(string file, out int width, out int height)
    {
        DicomDataset ds = DicomFile.Open(file).Dataset;
        if (ds.InternalTransferSyntax.IsEncapsulated) ds = ds.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
        double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
        IPixelData px = PixelDataFactory.Create(DicomPixelData.Create(ds), 0);
        width = px.Width;
        height = px.Height;
        var bytes = new byte[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) bytes[y * width + x] = Window(px.GetPixel(x, y) * slope + intercept);
        return bytes;
    }

    private static SKBitmap Gray(byte[] bytes, int width, int height)
    {
        var bmp = new SKBitmap(width, height, SKColorType.Gray8, SKAlphaType.Opaque);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
        return bmp;
    }

    private sealed class Capture : ISimImagingProvider
    {
        public SimImagingRequest? Got { get; private set; }

        public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
        {
            Got ??= request;
            return Task.FromResult<SimImagingResult?>(new("unused"));
        }
    }

    /// <summary><paramref name="count"/> slices spread over the upper two thirds of the series (dome of the liver to pelvis), 40/400.</summary>
    private static void Montage(string path, string[] files, int count)
    {
        Olympus_2.Services.Dicom.DicomSetup.EnsureInitialised();
        var slices = files.Select(f => (Path: f, Z: DicomFile.Open(f, FileReadOption.SkipLargeTags).Dataset.GetValues<double>(DicomTag.ImagePositionPatient)[2]))
            .OrderByDescending(s => s.Z).ToList();
        const int tile = 384, label = 22, cols = 4;
        int rows = (count + cols - 1) / cols;
        using var bitmap = new SKBitmap(cols * tile, rows * (tile + label));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var font = new SKFont(SKTypeface.Default, 16);
        using var paint = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        for (int n = 0; n < count; n++)
        {
            var s = slices[(int)(n * (slices.Count * 0.75) / count)];
            DicomDataset ds = DicomFile.Open(s.Path).Dataset;
            if (ds.InternalTransferSyntax.IsEncapsulated) ds = ds.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
            double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
            IPixelData px = PixelDataFactory.Create(DicomPixelData.Create(ds), 0);
            using var bmp = new SKBitmap(px.Width, px.Height, SKColorType.Gray8, SKAlphaType.Opaque);
            var bytes = new byte[px.Width * px.Height];
            for (int y = 0; y < px.Height; y++)
                for (int x = 0; x < px.Width; x++)
                    bytes[y * px.Width + x] = (byte)Math.Clamp((px.GetPixel(x, y) * slope + intercept - (40 - 200)) / 400.0 * 255.0, 0, 255);
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length);
            int r = n / cols, c = n % cols;
            canvas.DrawBitmap(bmp, new SKRect(c * tile, r * (tile + label) + label, (c + 1) * tile, (r + 1) * (tile + label)));
            canvas.DrawText("z " + s.Z.ToString("0", CultureInfo.InvariantCulture) + " mm", c * tile + 6, r * (tile + label) + 17, font, paint);
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }
}
