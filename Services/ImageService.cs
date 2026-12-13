using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Cross-platform helpers for loading, picking and saving photos.
/// </summary>
public static class ImageService
{
    /// <summary>
    /// Loads a stored photo path (portable or legacy absolute). Only a file under Assets
    /// (<see cref="GlobalConfig.ResolveAssetFileIn"/>): a stored path is untrusted, so one that names a file elsewhere on this
    /// computer loads as missing, also into a report. Never throws.
    /// </summary>
    public static Bitmap? TryLoad(string? storedPath)
    {
        var path = GlobalConfig.ResolveAssetFileIn(storedPath, GlobalConfig.assetsRoot);
        if (path is null)
            return null;

        try
        {
            // Load into memory so the file is not held open (lets us overwrite it later on Windows).
            using var stream = File.OpenRead(path);
            return new Bitmap(stream);
        }
        catch (Exception e)
        {
            LogService.Error($"Could not load image '{path}'", e);
            return null;
        }
    }

    /// <summary>A picture from its stored bytes (a file on a record), or null when they are not a picture this computer reads. Never throws.</summary>
    public static Bitmap? TryDecode(byte[]? data)
    {
        if (data is not { Length: > 0 }) return null;
        try
        {
            using var stream = new MemoryStream(data);
            return new Bitmap(stream);
        }
        catch (Exception e)
        {
            LogService.Warn("Could not read a stored picture.", e);
            return null;
        }
    }

    /// <summary>
    /// Shows the native file picker (Win32, macOS NSOpenPanel, GTK/xdg-portal on Linux) and
    /// returns the chosen image. Reads through the storage item stream instead of
    /// Uri.AbsolutePath, which breaks on paths with spaces and on sandboxed Linux portals.
    /// </summary>
    public static async Task<Bitmap?> PickImageAsync(Control? anchor, string title)
    {
        var topLevel = anchor is null ? null : TopLevel.GetTopLevel(anchor);
        if (topLevel is null)
            return null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
            AllowMultiple = false
        });

        var file = files.FirstOrDefault();
        if (file is null)
            return null;

        try
        {
            await using var stream = await file.OpenReadAsync();
            return new Bitmap(stream);
        }
        catch (Exception e)
        {
            LogService.Error("Could not open selected image", e);
            return null;
        }
    }

    /// <summary>Lets the user pick a PDF and returns its bytes (PDFium reads them directly), or null.</summary>
    public static async Task<byte[]?> PickPdfAsync(Control? anchor, string title)
    {
        var topLevel = anchor is null ? null : TopLevel.GetTopLevel(anchor);
        if (topLevel is null)
            return null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = new[] { FilePickerFileTypes.Pdf },
            AllowMultiple = false
        });

        var file = files.FirstOrDefault();
        if (file is null)
            return null;

        try
        {
            await using var stream = await file.OpenReadAsync();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            return copy.ToArray();
        }
        catch (Exception e)
        {
            LogService.Error("Could not open selected PDF", e);
            return null;
        }
    }

    /// <summary>
    /// Saves a bitmap as PNG into one of the asset folders and returns the portable path to
    /// store in the database (e.g. "Sites/Providence Imaging Center_Alaska.png"). The file is written next to its
    /// target under a temporary name and moved over it, so a failed save leaves the old file untouched and no
    /// temporary file behind. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when the
    /// image can't be saved; callers report it (Attempt) and keep the path they had.
    /// </summary>
    public static string SavePng(Bitmap bitmap, string assetFolder, string fileNameWithoutExtension)
    {
        Directory.CreateDirectory(assetFolder);
        var fileName = GlobalConfig.SafeFileName(fileNameWithoutExtension) + ".png";
        var fullPath = Path.Combine(assetFolder, fileName);
        var temp = Path.Combine(assetFolder, $"{fileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            bitmap.Save(temp, new PngBitmapEncoderOptions
            {
                CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
            });
            File.Move(temp, fullPath, overwrite: true);
        }
        catch (Exception e)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { LogService.Warn($"Could not delete '{temp}'", cleanup); }
            LogService.Error("Could not save image", e);
            throw;
        }
        return GlobalConfig.ToStoredAssetPath(fullPath);
    }

    /// <summary>
    /// Deletes the file of a stored photo path (a photo no record uses any more). Only a file inside
    /// <paramref name="ownerFolder"/>, the asset folder the caller's photos are written to (directly in it when
    /// <paramref name="directlyIn"/>): a stored path is untrusted and a legacy absolute path may point at the user's own
    /// file or another record's. Anything else is left with a warning. Never throws.
    /// </summary>
    public static void DeleteStored(string? storedPath, string ownerFolder, bool directlyIn = false)
    {
        if (GlobalConfig.ResolveAssetFileIn(storedPath, ownerFolder) is not { } path) return;   // a file elsewhere is never looked for
        if (directlyIn && !GlobalConfig.IsDirectlyIn(path, ownerFolder))
        {
            LogService.Warn($"Did not delete image '{path}': it is not in {ownerFolder}");
            return;
        }
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete image '{path}'", e);
        }
    }
}
