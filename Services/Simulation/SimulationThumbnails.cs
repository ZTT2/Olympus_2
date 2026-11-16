using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using FellowOakDicom;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Io;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Raster;
using Olympus_2.Services.Dicom;
using SkiaSharp;

namespace Olympus_2.Services.Simulation;

/// <summary>What a stage preview can be made again from: the study's phantom snapshot, its raw data and its default reconstruction.</summary>
public sealed record StagePreviewSource(string StudyUid, string? PhantomJson, string? ReconstructionFolder);

/// <summary>
/// The Simulation page's small pictures (plan §3.0, §3.2): a study's thumbnail (the middle slice of its default
/// reconstruction), a synthetic phantom's axial slice and each pipeline stage's preview, as greyscale PNGs of at most
/// <see cref="MaxPreviewSize"/>² in the simulation cache. They are drawn on the thread pool (SkiaSharp, no Avalonia objects)
/// and drawn again whenever the file is missing, so clearing the cache loses nothing. A stage that leaves nothing on disk
/// (primary, scatter and noise live only in the stage cache) has a preview only when the job wrote one
/// (<see cref="WriteStagePreview"/>); the others are made again from the phantom snapshot, the raw data (the detector
/// stage's output) and the default reconstruction.
/// </summary>
public static partial class SimulationThumbnails
{
    /// <summary>The longest side of a thumbnail or stage preview, pixels (plan §3.0: previews ≤ 256²).</summary>
    public const int MaxPreviewSize = 256;

    /// <summary>A reconstruction thumbnail's window, HU: the usual CT soft-tissue window (W 400, L 40), our choice for a 40 px picture.</summary>
    public const double ReconstructionWindowCentreHu = 40, ReconstructionWindowWidthHu = 400;

    /// <summary>
    /// A phantom slice is drawn as mass density (g/cm³) with this window: air black, water mid grey, cortical bone near white
    /// (centre 1.0, width 1.6). Our choice; a thumbnail shows where the regions are, not their CT numbers.
    /// </summary>
    public const double DensityWindowCentre = 1.0, DensityWindowWidth = 1.6;

    /// <summary>Room left around a phantom's widest region in its slice, as a fraction of its extent (5 %), so the edge shows.</summary>
    private const double PhantomMargin = 0.05;

    /// <summary>The pipeline stages (<see cref="CtAcquisitionPipeline.StageNames"/>).</summary>
    public static IReadOnlyList<string> StageNames => CtAcquisitionPipeline.StageNames;

    public const string RasteriseStage = "rasterise", DetectorStage = "detector", ReconstructStage = "reconstruct";

    // ------------------------------------------------------------------ pure renderer

    /// <summary>The size that fits <paramref name="width"/> × <paramref name="height"/> within <paramref name="maxSize"/>² keeping the aspect (never larger).</summary>
    public static (int Width, int Height) FitWithin(int width, int height, int maxSize = MaxPreviewSize)
    {
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width), "An image needs at least one pixel.");
        var scale = Math.Min(1.0, maxSize / (double)Math.Max(width, height));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    /// Grey levels (0–255, row-major) of <paramref name="values"/> (<paramref name="width"/> × <paramref name="height"/>, row-major)
    /// box-averaged down to fit <paramref name="maxSize"/>² and mapped through the window (centre, width): below the window black,
    /// above it white, linear between. Non-finite values are black. Returns the grey bytes and their size.
    /// </summary>
    public static (byte[] Grey, int Width, int Height) ToGrey(ReadOnlySpan<float> values, int width, int height, double centre, double windowWidth,
        int maxSize = MaxPreviewSize)
    {
        if (values.Length < (long)width * height) throw new ArgumentException("Fewer values than width × height.", nameof(values));
        if (windowWidth <= 0) throw new ArgumentOutOfRangeException(nameof(windowWidth), "The window must be wider than zero.");
        var (w, h) = FitWithin(width, height, maxSize);
        var grey = new byte[w * h];
        var low = centre - windowWidth / 2;
        for (var y = 0; y < h; y++)
        {
            int y0 = y * height / h, y1 = Math.Max(y0 + 1, (y + 1) * height / h);
            for (var x = 0; x < w; x++)
            {
                int x0 = x * width / w, x1 = Math.Max(x0 + 1, (x + 1) * width / w);
                double sum = 0;
                var n = 0;
                for (var yy = y0; yy < y1; yy++)
                for (var xx = x0; xx < x1; xx++)
                {
                    var v = values[yy * width + xx];
                    if (!float.IsFinite(v)) continue;
                    sum += v;
                    n++;
                }
                var level = n == 0 ? 0 : (sum / n - low) / windowWidth;
                grey[y * w + x] = (byte)Math.Round(Math.Clamp(level, 0, 1) * byte.MaxValue);
            }
        }
        return (grey, w, h);
    }

    /// <summary>A PNG (8-bit greyscale) of <paramref name="values"/> through the window, at most <paramref name="maxSize"/>² (see <see cref="ToGrey"/>).</summary>
    public static byte[] RenderPng(ReadOnlySpan<float> values, int width, int height, double centre, double windowWidth, int maxSize = MaxPreviewSize)
    {
        var (grey, w, h) = ToGrey(values, width, height, centre, windowWidth, maxSize);
        return EncodeGrey(grey, w, h);
    }

    /// <summary>The window that spans the finite values from lowest to highest (a width of 1 when they are all equal).</summary>
    public static (double Centre, double Width) AutoWindow(ReadOnlySpan<float> values)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        foreach (var v in values)
        {
            if (!float.IsFinite(v)) continue;
            min = Math.Min(min, v);
            max = Math.Max(max, v);
        }
        if (double.IsInfinity(min)) return (0, 1);
        return ((min + max) / 2, Math.Max(max - min, 1e-6));
    }

    /// <summary>
    /// A phantom's axial slice as mass density (g/cm³), <paramref name="size"/>² pixels, scanner frame (placed centred, head
    /// first): through the middle of its first module (for the ACR-style phantom the CT-number module), over the square that
    /// holds every region plus a margin. Each pixel is the density of the winning region at its centre.
    /// </summary>
    public static float[] PhantomAxialSlice(PhantomDefinition phantom, PhantomMaterialLibrary materials, int size = MaxPreviewSize)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(materials);
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size));
        var compiled = CompiledPhantom.Compile(phantom, PhantomPlacement.Default);
        var transform = PhantomPlacement.Default.ToTransform();
        var all = Bounds(phantom.AllRegions, transform);
        var first = Bounds(phantom.Modules.FirstOrDefault()?.Regions ?? [], transform);
        if (all.IsEmpty) return new float[size * size];
        var z = first.IsEmpty ? (all.Min.Z + all.Max.Z) / 2 : (first.Min.Z + first.Max.Z) / 2;
        var extent = Math.Max(all.Max.X - all.Min.X, all.Max.Y - all.Min.Y) * (1 + 2 * PhantomMargin);
        var cx = (all.Min.X + all.Max.X) / 2;
        var cy = (all.Min.Y + all.Max.Y) / 2;
        var density = compiled.Labels.Select(l => (float)(materials.Resolve(l.MaterialKey).DensityGPerCm3.Value * l.DensityScale)).ToArray();
        var values = new float[size * size];
        var step = extent / size;
        for (var j = 0; j < size; j++)
        for (var i = 0; i < size; i++)
        {
            var p = new Vec3(cx - extent / 2 + (i + 0.5) * step, cy - extent / 2 + (j + 0.5) * step, z);
            values[j * size + i] = density[compiled.LabelAt(p)];
        }
        return values;
    }

    private static Box3 Bounds(IEnumerable<PhantomRegion> regions, Transform3 transform) =>
        regions.Aggregate(Box3.Empty, (box, r) => box.Union(r.Solid.Build(transform).Bounds));

    /// <summary>One detector row of raw data as a picture: views down, channels across (line integrals).</summary>
    public static (float[] Values, int Width, int Height) SinogramRow(OsimData data, int row)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (row < 0 || row >= data.Rows) throw new ArgumentOutOfRangeException(nameof(row));
        var count = data.Views * data.Channels;
        return (data.Sinogram.AsSpan(row * count, count).ToArray(), data.Channels, data.Views);
    }

    private static byte[] EncodeGrey(byte[] grey, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        var pixels = bitmap.GetPixels();
        for (var y = 0; y < height; y++) Marshal.Copy(grey, y * width, pixels + y * bitmap.RowBytes, width);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // ------------------------------------------------------------------ the cache

    /// <summary>A study's thumbnail file (the middle slice of its default reconstruction); the Uid is checked as a folder name is.</summary>
    public static string StudyThumbnailPath(SimulationStore store, string studyUid)
    {
        ArgumentNullException.ThrowIfNull(store);
        var checkedUid = Path.GetFileName(store.PreviewsFolder(studyUid));
        return Path.Combine(store.ThumbnailsRoot, "study-" + checkedUid + ".png");
    }

    /// <summary>A phantom's thumbnail file, named by the SHA-256 of its definition JSON (so an edited phantom gets a new one).</summary>
    public static string PhantomThumbnailPath(SimulationStore store, string phantomJson) =>
        Path.Combine(store.ThumbnailsRoot, "phantom-" + StageKey.Sha256(phantomJson) + ".png");

    /// <summary>A stage's preview file for a study (<paramref name="stage"/> one of <see cref="StageNames"/>).</summary>
    public static string StagePreviewPath(SimulationStore store, string studyUid, string stage)
    {
        if (!StageNames.Contains(stage)) throw new ArgumentException($"'{stage}' is not a pipeline stage.", nameof(stage));
        return Path.Combine(store.PreviewsFolder(studyUid), stage + ".png");
    }

    /// <summary>Writes a stage's preview (a job that holds the stage's result calls this); returns the file.</summary>
    public static string WriteStagePreview(SimulationStore store, string studyUid, string stage, ReadOnlySpan<float> values, int width, int height,
        double centre, double windowWidth)
    {
        var path = StagePreviewPath(store, studyUid, stage);
        Save(path, RenderPng(values, width, height, centre, windowWidth));
        return path;
    }

    /// <summary>
    /// Writes the previews of the stages that leave nothing on disk (primary, scatter, noise) from an acquisition's
    /// <see cref="CtAcquisitionResult.StageProjections"/>: each stage's middle detector row, views down, channels across, auto-windowed
    /// (as the detector stage's preview); returns the stages written. A stage the run did not make (scatter off, noise off) gets none.
    /// </summary>
    public static IReadOnlyList<string> WriteStagePreviews(SimulationStore store, string studyUid, IReadOnlyDictionary<string, Sinogram> projections)
    {
        ArgumentNullException.ThrowIfNull(projections);
        var written = new List<string>();
        foreach (var (stage, sinogram) in projections)
        {
            if (!StageNames.Contains(stage)) continue;
            var count = sinogram.Views * sinogram.Channels;
            var row = sinogram.Values.AsSpan(sinogram.RowZMm.Count / 2 * count, count);
            var (centre, window) = AutoWindow(row);
            WriteStagePreview(store, studyUid, stage, row, sinogram.Channels, sinogram.Views, centre, window);
            written.Add(stage);
        }
        return written;
    }

    /// <summary>
    /// The study's thumbnail file, drawn on the thread pool from the middle slice of <paramref name="reconstructionFolder"/>
    /// when missing; null when there is no reconstruction or it can't be read (logged).
    /// </summary>
    public static Task<string?> StudyThumbnailAsync(SimulationStore store, string studyUid, string? reconstructionFolder, CancellationToken token = default)
    {
        var path = StudyThumbnailPath(store, studyUid);
        return Task.Run(() => File.Exists(path) ? path : Make(path, () => ReconstructionPng(reconstructionFolder)), token);
    }

    /// <summary>The phantom's thumbnail file (its axial slice, <see cref="PhantomAxialSlice"/>), drawn on the thread pool when missing; null when the JSON can't be read.</summary>
    public static Task<string?> PhantomThumbnailAsync(SimulationStore store, string phantomJson, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(phantomJson);
        var path = PhantomThumbnailPath(store, phantomJson);
        return Task.Run(() => File.Exists(path) ? path : Make(path, () => PhantomPng(phantomJson)), token);
    }

    /// <summary>
    /// A stage's preview file, drawn again on the thread pool when missing from what the study keeps: rasterise from the
    /// phantom snapshot, detector from the raw data, reconstruct from the default reconstruction; null for a stage that keeps
    /// nothing on disk and has no written preview, or when the source can't be read.
    /// </summary>
    public static Task<string?> StagePreviewAsync(SimulationStore store, StagePreviewSource source, string stage, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var path = StagePreviewPath(store, source.StudyUid, stage);
        return Task.Run(() =>
        {
            if (File.Exists(path)) return path;
            Func<byte[]?>? draw = stage switch
            {
                RasteriseStage when source.PhantomJson is { } json => () => PhantomPng(json),
                DetectorStage => () => RawDataPng(Path.Combine(store.RawDataFolder(source.StudyUid), SimulationJobs.RawDataFileName)),
                ReconstructStage => () => ReconstructionPng(source.ReconstructionFolder),
                _ => null,
            };
            return draw is null ? null : Make(path, draw);
        }, token);
    }

    private static string? Make(string path, Func<byte[]?> draw)
    {
        try
        {
            if (draw() is not { } png) return null;
            Save(path, png);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DicomException or DicomPixelException or InvalidDataException
                                       or OsimFormatException or KeyNotFoundException or ArgumentException or System.Text.Json.JsonException)
        {
            LogService.Warn($"Could not draw the simulation picture {path}", e);
            return null;
        }
    }

    /// <summary>Writes beside the target, then moves it into place, so a reader never sees half a file.</summary>
    private static void Save(string path, byte[] png)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temp, png);
        File.Move(temp, path, overwrite: true);
    }

    private static byte[] PhantomPng(string json)
    {
        var values = PhantomAxialSlice(PhantomJson.Read(json), PhantomMaterialLibrary.BuiltIn);
        return RenderPng(values, MaxPreviewSize, MaxPreviewSize, DensityWindowCentre, DensityWindowWidth);
    }

    /// <summary>The middle image of a reconstruction folder (its files are numbered in slice order by the DICOM writer).</summary>
    private static byte[]? ReconstructionPng(string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return null;
        var files = Directory.GetFiles(folder, "*.dcm").Order(StringComparer.Ordinal).ToList();
        if (files.Count == 0) return null;
        if (DicomFileReader.Read(files[files.Count / 2]).Header is not { } header) return null;
        var frame = DicomPixelLoader.Load(header, 0);
        return RenderPng(frame.Values, frame.Width, frame.Height, ReconstructionWindowCentreHu, ReconstructionWindowWidthHu);
    }

    /// <summary>The middle detector row of the raw data file, auto-windowed.</summary>
    private static byte[]? RawDataPng(string file)
    {
        if (!File.Exists(file)) return null;
        OsimData data;
        using (var stream = File.OpenRead(file)) data = OsimReader.Read(stream);
        var (values, width, height) = SinogramRow(data, data.Rows / 2);
        var (centre, window) = AutoWindow(values);
        return RenderPng(values, width, height, centre, window);
    }
}
