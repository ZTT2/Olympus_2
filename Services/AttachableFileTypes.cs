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

    /// <summary>Video extensions, without the dot (CBT videos, played in the computer's own player).</summary>
    public static IReadOnlyList<string> Videos { get; } =
        new[] { "mp4", "m4v", "mov", "avi", "wmv", "mkv", "webm", "mpg", "mpeg" };

    /// <summary>Sound extensions, without the dot (CBT audio, played in the CBT player).</summary>
    public static IReadOnlyList<string> Audio { get; } =
        new[] { "mp3", "wav", "m4a", "aac", "flac", "ogg", "oga", "opus", "wma" };

    /// <summary>True when the file's extension is in the list (any letter case).</summary>
    public static bool IsAttachable(string? path)
    {
        var extension = Path.GetExtension(path)?.TrimStart('.');
        if (string.IsNullOrEmpty(extension)) return false;
        return Documents.Concat(Images).Concat(Videos).Concat(Audio).Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The filter of an attach picker: Documents, Images and "All files".</summary>
    public static IReadOnlyList<FilePickerFileType> PickerFilter() => new[]
    {
        new FilePickerFileType("Documents") { Patterns = Documents.Select(e => "*." + e).ToArray() },
        new FilePickerFileType("Images") { Patterns = Images.Select(e => "*." + e).ToArray() },
        FilePickerFileTypes.All,
    };

    /// <summary>The filter of a picker that takes one kind of file only (a CBT video or picture), with "All files".</summary>
    public static IReadOnlyList<FilePickerFileType> PickerFilter(string name, IEnumerable<string> extensions) => new[]
    {
        new FilePickerFileType(name) { Patterns = extensions.Select(e => "*." + e).ToArray() },
        FilePickerFileTypes.All,
    };
}
