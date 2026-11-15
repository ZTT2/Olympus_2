using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Services.Simulation;

/// <summary>Files copied so far of an export, and how many there are.</summary>
public readonly record struct ExportProgress(int Done, int Total);

/// <summary>
/// Export DICOM… of a simulated study (the study screen's Primary when Complete): the files of one reconstruction are copied
/// into a new folder <c>&lt;study&gt; – &lt;reconstruction&gt;</c> under the folder the user chose, on the thread pool with progress
/// (the <see cref="SeriesZipExporter"/> pattern). The files are already simulated DICOM (every marker written by
/// <c>DicomSimulationWriter</c>), so they are copied byte for byte; the originals under Assets are only read. The copy is
/// written into a hidden <c>.partial</c> folder first and renamed when complete, so a failed or cancelled export leaves nothing.
/// </summary>
public static class ExportSimulationStudy
{
    public const string NoFilesMessage = "This reconstruction has no DICOM files on this computer.";
    public const string PartialSuffix = ".partial";

    /// <summary>The folder name an export makes: "ACR CT 120 kV – Standard", made safe for any file system.</summary>
    public static string FolderName(string studyName, string reconstructionName) =>
        SeriesZipExporter.SafeName($"{studyName} – {reconstructionName}");

    /// <summary>
    /// Copies the DICOM files of <paramref name="reconstructionFolder"/> into a new folder under <paramref name="destinationFolder"/>
    /// (" (2)", " (3)" … when the name is taken); returns the folder made.
    /// </summary>
    /// <exception cref="InvalidOperationException">The reconstruction has no files (<see cref="NoFilesMessage"/>).</exception>
    /// <exception cref="OperationCanceledException">Cancelled; nothing is left behind.</exception>
    public static Task<string> ExportAsync(string reconstructionFolder, string destinationFolder, string folderName,
        IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reconstructionFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolder);
        return Task.Run(async () =>
        {
            var files = Directory.Exists(reconstructionFolder)
                ? Directory.GetFiles(reconstructionFolder).Order(StringComparer.Ordinal).ToList()
                : new List<string>();
            if (files.Count == 0) throw new InvalidOperationException(NoFilesMessage);
            var target = FreeFolder(destinationFolder, folderName);
            var partial = Path.Combine(destinationFolder, "." + Path.GetFileName(target) + PartialSuffix);
            if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
            Directory.CreateDirectory(partial);
            var done = false;
            try
            {
                for (var i = 0; i < files.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    await using (var source = new FileStream(files[i], FileMode.Open, FileAccess.Read, FileShare.Read, BufferBytes, useAsync: true))
                    await using (var copy = new FileStream(Path.Combine(partial, Path.GetFileName(files[i])), FileMode.CreateNew, FileAccess.Write,
                                     FileShare.None, BufferBytes, useAsync: true))
                        await source.CopyToAsync(copy, ct);
                    progress?.Report(new ExportProgress(i + 1, files.Count));
                }
                Directory.Move(partial, target);
                done = true;
                return target;
            }
            finally
            {
                if (!done) TryDelete(partial);
            }
        }, ct);
    }

    /// <summary>Copy buffer, bytes: 80 KB, the size .NET's own stream copy uses.</summary>
    private const int BufferBytes = 81920;

    private static string FreeFolder(string parent, string name)
    {
        var path = Path.Combine(parent, name);
        for (var i = 2; Directory.Exists(path) || File.Exists(path); i++) path = Path.Combine(parent, $"{name} ({i})");
        return path;
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete the unfinished export {folder}", e);
        }
    }
}
