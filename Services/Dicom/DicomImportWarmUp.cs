using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Runs the import once on a small synthetic series, in the background, the first time a viewer is opened.
/// The first use of any code pays for compiling it; without this the user's first import paid, and took about
/// a third longer than the ones after it. Nothing of the warm-up is kept: the files are written to a temporary
/// folder and deleted, the frames are let go.
/// </summary>
public static class DicomImportWarmUp
{
    /// <summary>Enough files for the runtime to see the import code as hot and compile it fully.</summary>
    private const int Slices = 48;

    private static int _started;

    /// <summary>Off in the test suite, where a background import would only get in the way.</summary>
    internal static bool Enabled { get; set; } = true;

    /// <summary>The warm-up (completed when it has not been started, or is switched off).</summary>
    public static Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Starts the warm-up unless it has already run in this session. Returns at once.</summary>
    public static Task Start()
    {
        if (!Enabled || Interlocked.Exchange(ref _started, 1) == 1) return Completion;
        return Completion = Task.Run(RunAsync);
    }

    /// <summary>One warm-up, whatever <see cref="Enabled"/> says and however often it is called (tests).</summary>
    internal static async Task RunAsync()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Olympus", "ViewerWarmUp", Guid.NewGuid().ToString("N"));
        try
        {
            SyntheticDicom.WriteCtSeries(folder, Slices, size: 64);
            var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, CancellationToken.None, long.MaxValue).ConfigureAwait(false);
            await SeriesPreloader.PreloadAsync(scan.Series, long.MaxValue, CancellationToken.None).ConfigureAwait(false);
            foreach (var series in scan.Series)
            {
                // The on-demand path too, as a pane uses it for a frame that was not preloaded.
                var (header, frame) = series.FrameAt(0);
                DicomPixelLoader.Load(header, frame);
                SeriesPreloader.FramesOf(series).Clear();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DicomPixelException or InvalidOperationException
                                      or FellowOakDicom.DicomException)
        {
            // Only a head start is lost: the first import compiles the code itself, as it used to.
            LogService.Warn("The DICOM import warm-up did not finish.", e);
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LogService.Warn("Could not delete " + folder, e); }
        }
    }
}
