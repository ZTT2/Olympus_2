using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// *Download DICOM (ZIP)*: a saved image series as <c>&lt;scan setting&gt;/0001.dcm…</c> plus a README. The files are the
/// anonymised copies in the asset folder; series a client may not see are refused (the manager filters by site). Stored paths
/// are untrusted (a restored database, sync): only files strictly inside the series' own folder
/// (<see cref="ImageSeriesManager.SeriesFolder"/>) go in; the others are left out with a warning and counted in the README.
/// </summary>
public static class SeriesZipExporter
{
    public const string NotAvailableMessage = "This image series isn't available to your account.";

    public static Task ExportAsync(ImageSeries s, Stream destination, IProgress<int>? filesDone, CancellationToken ct)
    {
        var visible = ImageSeriesManager.Get(s.Id) ?? throw new UnauthorizedAccessException(NotAvailableMessage);
        var files = ImageSeriesManager.Files(visible.Id);
        var folder = SafeName(visible.ScanSetting);
        var own = ImageSeriesManager.SeriesFolder(visible);
        return Task.Run(() =>
        {
            using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
            var done = 0;
            var missing = 0;
            var leftOut = 0;
            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                var path = ImageSeriesManager.FullPath(f);
                if (own is null || !GlobalConfig.IsUnder(path, own))
                {
                    LogService.Warn($"Left image file {f.Id} out of the ZIP of image series {visible.Id}: its stored path '{f.RelativePath}' is not inside the series folder");
                    leftOut++;
                    continue;
                }
                if (!File.Exists(path))
                {
                    missing++;
                    continue;
                }
                zip.CreateEntryFromFile(path, $"{folder}/{Path.GetFileName(f.RelativePath)}", CompressionLevel.Fastest);
                done++;   // not inside the ?. call: with no progress reporter (the Images tab passes none) it would never count
                filesDone?.Report(done);
            }
            using var readme = new StreamWriter(zip.CreateEntry("README.txt").Open());
            readme.Write(Readme(visible, done, missing, leftOut));
        }, ct);
    }

    /// <summary>A file name for the ZIP, e.g. "ACR – Adult abdomen_2026-11-07.zip".</summary>
    public static string SuggestedName(ImageSeries s) =>
        $"{SafeName(s.ScanSetting)}_{(s.AcquisitionDate ?? s.CreatedAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.zip";

    private static string Readme(ImageSeries s, int files, int missing, int leftOut)
    {
        var c = CultureInfo.InvariantCulture;
        var text = $"Anonymised by Olympus {s.CreatedAt.ToString("yyyy-MM-dd", c)}; dates and technique kept.\r\n" +
                   $"Kind: {s.KindText}\r\nScan setting: {s.ScanSetting}\r\nModality: {s.Modality}\r\n" +
                   $"Acquired: {s.AcquisitionDate?.ToString("yyyy-MM-dd", c) ?? "unknown"}\r\nImages: {files}\r\n" +
                   (s.BlackedOut ? "Burned-in text was blacked out before saving.\r\n" : string.Empty);
        if (missing > 0) text += $"Missing on this computer when exported: {missing} file(s).\r\n";
        if (leftOut > 0) text += $"Left out because their stored path is outside this series' folder: {leftOut} file(s).\r\n";
        return text;
    }

    internal static string SafeName(string text)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var safe = new string(text.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return safe.Length == 0 ? "Images" : safe;
    }
}
