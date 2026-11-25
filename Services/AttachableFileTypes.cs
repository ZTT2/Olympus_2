using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Platform.Storage;

namespace Olympus_2.Services;

/// <summary>
/// The one list of file types a user can attach to a record (a resource, a unit report) and that Olympus hands to
/// the operating system to open (<see cref="LauncherService.OpenFileAsync"/>). Both attach pickers build their
/// filter from it; anything else (programs, scripts, shortcuts, web pages, macro documents) is only shown in its folder.
/// </summary>
public static class AttachableFileTypes
{
    /// <summary>Document extensions, without the dot.</summary>
    public static IReadOnlyList<string> Documents { get; } =
        new[] { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "rtf", "txt", "md", "csv", "dcm" };

    /// <summary>Image extensions, without the dot.</summary>
    public static IReadOnlyList<string> Images { get; } =
        new[] { "png", "jpg", "jpeg", "gif", "bmp", "webp", "tif", "tiff", "heic" };

    /// <summary>True when the file's extension is in the list (any letter case).</summary>
    public static bool IsAttachable(string? path)
    {
        var extension = Path.GetExtension(path)?.TrimStart('.');
        if (string.IsNullOrEmpty(extension)) return false;
        return Documents.Concat(Images).Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The filter of an attach picker: Documents, Images and "All files".</summary>
    public static IReadOnlyList<FilePickerFileType> PickerFilter() => new[]
    {
        new FilePickerFileType("Documents") { Patterns = Documents.Select(e => "*." + e).ToArray() },
        new FilePickerFileType("Images") { Patterns = Images.Select(e => "*." + e).ToArray() },
        FilePickerFileTypes.All,
    };
}
