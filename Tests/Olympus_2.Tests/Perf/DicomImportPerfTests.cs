using System.Diagnostics;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Tests.Perf;

/// <summary>
/// How long a real folder of DICOM files takes to import with every pixel decoded (backlog CHG-001: the test
/// folder in under 500 ms). Explicit, and it needs real files: set OLYMPUS_BENCH_DICOM to the folder (it is
/// never part of the repository), then
///
///     dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.DicomImportPerfTests" -diagnostics
///
/// Build Release first (`dotnet build -c Release`): a Debug build is several times slower. Each run is
/// reported as a diagnostic message; the first run of a session also pays for reading the files from the disk,
/// the later ones read them from the operating system's file cache.
/// </summary>
public class DicomImportPerfTests
{
    private const string FolderVariable = "OLYMPUS_BENCH_DICOM";

    private static string Folder()
    {
        var folder = Environment.GetEnvironmentVariable(FolderVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder), $"Set {FolderVariable} to a folder of DICOM files.");
        return folder!;
    }

    private static void Report(string name, Stopwatch watch, string detail = "") =>
        TestContext.Current.SendDiagnosticMessage($"{name}: {watch.Elapsed.TotalMilliseconds:F0} ms {detail}");

    [Fact(Explicit = true)]
    public async Task Scan_then_decode_every_frame()
    {
        var folder = Folder();
        for (var run = 1; run <= 3; run++)
        {
            var total = Stopwatch.StartNew();
            var scan = Stopwatch.StartNew();
            var result = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, CancellationToken.None);
            scan.Stop();

            var decode = Stopwatch.StartNew();
            long pixels = 0;
            var frames = result.Series.SelectMany(s => Enumerable.Range(0, s.FrameCount).Select(s.FrameAt)).ToList();
            Parallel.ForEach(frames, f =>
            {
                var frame = DicomPixelLoader.Load(f.Header, f.Frame);
                Interlocked.Add(ref pixels, frame.Values.Length);
            });
            decode.Stop();
            total.Stop();

            Report($"run {run} scan", scan, $"({result.Series.Count} series, {frames.Count} frames, {result.Skipped.Count} skipped)");
            Report($"run {run} decode (all cores)", decode, $"({pixels / 1e6:F0} million pixels)");
            Report($"run {run} total", total);
        }
    }

    [Fact(Explicit = true)]
    public async Task The_fast_reader_gives_the_same_pixels_as_fo_dicom_for_every_frame_of_the_folder()
    {
        var result = await DicomSeriesLoader.ScanAsync(new[] { Folder() }, null, CancellationToken.None);
        var frames = result.Series.SelectMany(s => Enumerable.Range(0, s.FrameCount).Select(s.FrameAt)).ToList();
        int fast = 0, different = 0;
        Parallel.ForEach(frames, f =>
        {
            if (NativePixelReader.TryRead(f.Header, f.Header.Image!, f.Frame) is not { } values) return;
            Interlocked.Increment(ref fast);
            var reference = DicomPixelLoader.LoadWithFoDicom(f.Header, f.Frame);
            if (!values.AsSpan().SequenceEqual(reference.Values)) Interlocked.Increment(ref different);
        });
        TestContext.Current.SendDiagnosticMessage($"{fast} of {frames.Count} frames used the fast reader; {different} differ from fo-dicom");
        Assert.Equal(0, different);
        Assert.True(fast > 0, "no frame used the fast reader");
    }

    /// <summary>The whole import as the viewer page does it: scan, list the series, decode every frame.</summary>
    [Avalonia.Headless.XUnit.AvaloniaFact(Explicit = true)]
    public async Task The_viewer_imports_the_folder_with_every_frame_decoded()
    {
        var folder = Folder();
        // As in the app: the viewer page has been open for a moment before the user picks a folder. Set
        // OLYMPUS_BENCH_NO_WARMUP=1 to measure a first import without the warm-up.
        if (Environment.GetEnvironmentVariable("OLYMPUS_BENCH_NO_WARMUP") != "1") await DicomImportWarmUp.RunAsync();
        for (var run = 1; run <= 3; run++)
        {
            using var viewer = new Olympus_2.ViewModels.DicomViewerViewModel();
            var total = Stopwatch.StartNew();
            await viewer.ImportPathsAsync(new[] { folder });
            var listed = total.Elapsed.TotalMilliseconds;
            await viewer.PreloadTask;
            total.Stop();

            var frames = viewer.Series.Sum(s => s.Series.FrameCount);
            var decoded = viewer.Series.Sum(s => SeriesPreloader.FramesOf(s.Series).Count);
            Report($"run {run} viewer import", total, $"(series listed after {listed:F0} ms; {decoded} of {frames} frames decoded)");
            Assert.Equal(frames, decoded);
        }
    }

    [Fact(Explicit = true)]
    public void The_fast_header_reader_gives_the_same_header_as_fo_dicom_for_every_file_of_the_folder()
    {
        var files = Directory.EnumerateFiles(Folder(), "*", SearchOption.AllDirectories).ToArray();
        int fast = 0, different = 0;
        string? example = null;
        Parallel.ForEach(files, file =>
        {
            if (FastHeaderReader.TryRead(file, decode: false, out _) is not { } header) return;
            Interlocked.Increment(ref fast);
            var reference = DicomFileReader.ReadWithFoDicom(file).Header;
            if (reference is null) { Interlocked.Increment(ref different); example ??= file + ": fo-dicom reads no header"; return; }
            if (reference.NativePixels is null) header = header with { NativePixels = null };
            var (a, b) = (System.Text.Json.JsonSerializer.Serialize(reference), System.Text.Json.JsonSerializer.Serialize(header));
            if (a == b) return;
            Interlocked.Increment(ref different);
            var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i]);
            example ??= $"{Path.GetFileName(file)}: fo-dicom …{a[Math.Max(0, at - 60)..Math.Min(a.Length, at + 60)]}… fast …{b[Math.Max(0, at - 60)..Math.Min(b.Length, at + 60)]}…";
        });
        TestContext.Current.SendDiagnosticMessage($"{fast} of {files.Length} files used the fast header reader; {different} differ from fo-dicom. {example}");
        Assert.Equal(0, different);
        Assert.True(fast > 0, "no file used the fast header reader");
    }
}
