using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>Save-dialog exports (floorplan PNG, shielding report PDF) and their default file names.</summary>
public static class ExportService
{
    public static readonly FilePickerFileType PngFile = new("PNG image")
    {
        Patterns = new[] { "*.png" },
        AppleUniformTypeIdentifiers = new[] { "public.png" },
        MimeTypes = new[] { "image/png" }
    };

    public static readonly FilePickerFileType PdfFile = new("PDF document")
    {
        Patterns = new[] { "*.pdf" },
        AppleUniformTypeIdentifiers = new[] { "com.adobe.pdf" },
        MimeTypes = new[] { "application/pdf" }
    };

    public static readonly FilePickerFileType ZipFile = new("ZIP archive")
    {
        Patterns = new[] { "*.zip" },
        AppleUniformTypeIdentifiers = new[] { "public.zip-archive" },
        MimeTypes = new[] { "application/zip" }
    };

    public static readonly FilePickerFileType CsvFile = new("CSV spreadsheet")
    {
        Patterns = new[] { "*.csv" },
        AppleUniformTypeIdentifiers = new[] { "public.comma-separated-values-text" },
        MimeTypes = new[] { "text/csv" }
    };

    public static readonly FilePickerFileType IcsFile = new("Calendar file")
    {
        Patterns = new[] { "*.ics" },
        AppleUniformTypeIdentifiers = new[] { "com.apple.ical.ics" },
        MimeTypes = new[] { "text/calendar" }
    };

    /// <summary>Short unit label for file names: "Make Model", falling back to the modality.</summary>
    public static string UnitLabel(Units unit) => Units.MakeModelLabel(unit);

    /// <summary>
    /// e.g. "Prov Test_Siemens Mobilette Elara_Floorplan_Rev 1_2026-11-05.png" (each part made safe for
    /// file names on Windows, macOS and Linux).
    /// </summary>
    public static string DefaultFileName(Sites site, Units unit, string kind, int? revision, string extension)
    {
        var parts = new[]
        {
            GlobalConfig.SafeFileName(site.Name, "Site"),
            GlobalConfig.SafeFileName(UnitLabel(unit), "Unit"),
            kind,
            "Rev " + (revision ?? 1).ToString(CultureInfo.InvariantCulture),
            DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };
        return string.Join("_", parts) + extension;
    }

    /// <summary>
    /// Shows a save dialog (name and folder), then produces the content and writes it. The content is
    /// built before the file is opened, so a failure never leaves an empty or partial file behind.
    /// Returns the saved path (or file name when the platform gives no local path), or null when the
    /// user cancelled.
    /// </summary>
    public static Task<string?> SaveAsync(Control? anchor, string title, string suggestedName,
        FilePickerFileType type, Func<Task<byte[]>> produce) => SaveAsync(anchor, title, suggestedName, type, produce, null);

    /// <summary>As above, with what the export is about for the Settings › Exports patterns (Q17).</summary>
    public static async Task<string?> SaveAsync(Control? anchor, string title, string suggestedName,
        FilePickerFileType type, Func<Task<byte[]>> produce, ExportContext? context)
    {
        // Q17: with Settings › Exports on, a PDF, CSV or ZIP is filed by the pattern and no dialog opens (Shift held: Save As).
        if (ExportFiling.Plan(suggestedName, context) is not null)
        {
            var content = await produce();
            if (await ExportFiling.TryFileAsync(suggestedName, context, content) is { } filed)
            {
                Reporting.TimestampQueue.NoteSaved(filed, content);   // B4.14
                return filed;
            }
            return await SaveWithDialogAsync(anchor, title, suggestedName, type, content);
        }
        return await SaveWithDialogAsync(anchor, title, suggestedName, type, produce);
    }

    private static async Task<string?> SaveWithDialogAsync(Control? anchor, string title, string suggestedName,
        FilePickerFileType type, byte[] content) =>
        await SaveWithDialogAsync(anchor, title, suggestedName, type, () => Task.FromResult(content));

    private static async Task<string?> SaveWithDialogAsync(Control? anchor, string title, string suggestedName,
        FilePickerFileType type, Func<Task<byte[]>> produce)
    {
        // Menus open in their own popup, so a command from one may have no anchor: use the main window then.
        var topLevel = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                       ?? (Avalonia.Application.Current?.ApplicationLifetime as
                           Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (topLevel is null)
            throw new InvalidOperationException("No window is available for the save dialog.");

        var extension = Path.GetExtension(suggestedName).TrimStart('.');
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = new[] { type },
            ShowOverwritePrompt = true
        });
        if (file is null)
            return null;

        var bytes = await produce();

        await using (var stream = await file.OpenWriteAsync())
        {
            // Overwriting a longer existing file must not leave its tail behind.
            if (stream.CanSeek) stream.SetLength(0);
            await stream.WriteAsync(bytes);
        }

        var saved = file.TryGetLocalPath();
        if (saved is not null) Reporting.TimestampQueue.NoteSaved(saved, bytes);   // B4.14: a signed report that is not stamped yet
        return saved ?? file.Name;
    }

    /// <summary>
    /// Renders the floorplan (print colours) to PNG bytes, or null when there is nothing to draw.
    /// Must be called on the UI thread.
    /// </summary>
    public static byte[]? RenderFloorplanPng(FloorplanModel model, IImage? underlay, bool showGrid,
        int width = 2400, int height = 1600, IReadOnlyList<FloorplanMarker>? markers = null)
    {
        using var bmp = FloorplanRenderer.RenderToBitmap(model, underlay, width, height, showGrid, markers);
        return bmp is null ? null : ToPng(bmp);
    }

    /// <summary>PNG bytes of a bitmap (null-safe).</summary>
    public static byte[]? ToPng(Bitmap? bitmap)
    {
        if (bitmap is null) return null;
        using var ms = new MemoryStream();
        bitmap.Save(ms, new PngBitmapEncoderOptions
        {
            CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
        });
        return ms.ToArray();
    }
}
