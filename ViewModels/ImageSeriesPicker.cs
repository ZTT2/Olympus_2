using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// *Add image series…* outside the DICOM Viewer page: pick DICOM files, a ZIP or a folder, scan them, then save through the
/// *Add image series* dialog with the context of the page that asked. Extracted ZIPs are deleted when the dialog closes.
/// </summary>
public static class ImageSeriesPicker
{
    public static TopLevel? MainTopLevel() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } w } ? TopLevel.GetTopLevel(w) : null;

    /// <summary>Files (DICOM, DICOMDIR, ZIP) or, with <paramref name="folder"/>, one folder; null when cancelled.</summary>
    public static async Task<IReadOnlyList<string>?> PickAsync(bool folder)
    {
        if (MainTopLevel() is not { } top) return null;
        List<string> paths;
        if (folder)
        {
            var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Add image series from a folder" });
            paths = folders.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        }
        else
        {
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Add image series",
                AllowMultiple = true,
                FileTypeFilter = new[] { new FilePickerFileType("DICOM files, DICOMDIR or ZIP") { Patterns = new[] { "*.dcm", "*.dicom", "*.ima", "*.zip", "DICOMDIR", "*" } } },
            });
            paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        }
        return paths.Count == 0 ? null : paths;
    }

    /// <summary>
    /// Picks, scans and opens the save dialog. <paramref name="saved"/> receives the ids saved; <paramref name="notify"/> reports
    /// what happened (title, message, success).
    /// </summary>
    public static async Task AddAsync(DialogManager dialog, SaveSeriesContext context, bool folder,
        Action<IReadOnlyList<int>> saved, Action<string, string, bool> notify)
    {
        if (await PickAsync(folder) is not { } paths) return;
        SeriesScanResult scan;
        try
        {
            scan = await DicomSeriesLoader.ScanAsync(paths, null, CancellationToken.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            notify("Images", "Could not read the files: " + e.Message, false);
            return;
        }
        if (scan.Series.Count == 0)
        {
            DeleteFolders(scan.TempFolders);
            notify("Images", scan.Skipped.Count == 0 ? "No DICOM images found." : $"No DICOM images found ({scan.Skipped.Count} file(s) skipped).", false);
            return;
        }
        // A simulated series is never added as a real image series of a unit.
        var (allowed, refused) = SimulatedSeriesGuard.Partition(scan.Series);
        if (refused > 0)
        {
            notify("Images", ImportedSeries.SimulatedSaveRefusal, false);
            if (allowed.Count == 0)
            {
                DeleteFolders(scan.TempFolders);
                return;
            }
        }
        var editor = new SaveSeriesViewModel(dialog, allowed, context);
        dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                DeleteFolders(scan.TempFolders);
                saved(editor.Result);
                notify("Images", $"Saved {editor.Result.Count} image series.", true);
            })
            .WithCancelCallback(() => DeleteFolders(scan.TempFolders))
            .Show();
    }

    private static void DeleteFolders(IEnumerable<string> folders)
    {
        foreach (var f in folders)
        {
            try { if (Directory.Exists(f)) Directory.Delete(f, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { LogService.Warn("Could not delete " + f, e); }
        }
    }
}
