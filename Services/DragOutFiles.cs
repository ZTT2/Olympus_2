using System;
using System.IO;

using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>One file to hand to another program: its real name and its bytes (read only when the drag starts).</summary>
public sealed record DragFile(string FileName, byte[] Data);

/// <summary>What a view model gives a row so the row can be dragged out as a file (Q18).</summary>
public interface IDragFileSource
{
    /// <summary>The file behind <paramref name="item"/> (the row's DataContext), or null when it may not be dragged out or is gone.
    /// Applies the same access checks as saving the file.</summary>
    Task<DragFile?> GetDragFileAsync(object? item);

    /// <summary>Called when a row has been held a moment: start making a file that takes long (a report PDF), so the drag does not wait.</summary>
    void Prepare(object? item) { }
}

/// <summary>Keeps the one file made ahead of a drag (a report PDF made when the row was held), so the drag reuses it.</summary>
public sealed class DragPrepared
{
    private (string Key, DateTime At, Task<DragFile?> File)? _held;

    /// <summary>The file for <paramref name="key"/>: the one made ahead when it is still fresh, else a new one.</summary>
    public Task<DragFile?> Get(string key, Func<Task<DragFile?>> make)
    {
        if (_held is { } h && h.Key == key && DateTime.UtcNow - h.At < TimeSpan.FromSeconds(60) && !h.File.IsFaulted) return h.File;
        var task = make();
        _held = (key, DateTime.UtcNow, task);
        return task;
    }
}

/// <summary>
/// Q18: the temporary read-only copies a drag out of Olympus hands to Outlook, Teams or the desktop. Every drag gets its own folder (the
/// file keeps its real name), and folders older than a day are removed the next time a drag starts. The copy is read-only: changing it
/// never touches the record it came from.
/// </summary>
public static class DragOutFiles
{
    /// <summary>The folder the copies live in; tests may replace it.</summary>
    internal static string Root { get; set; } = Path.Combine(Path.GetTempPath(), "Olympus", "DragOut");

    /// <summary>Writes <paramref name="data"/> as <paramref name="fileName"/> in a new folder and returns its path.</summary>
    public static string Write(string fileName, byte[] data)
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var name = Name(fileName);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, data);
        try { File.SetAttributes(path, FileAttributes.ReadOnly); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { /* a copy that stays writable is still a copy */ }
        return path;
    }

    /// <summary>Reads a stored file for a drag out, named after its title (with the file's extension); null when it is gone or unreadable.</summary>
    public static async Task<DragFile?> ReadAsync(string? path, string? title)
    {
        if (path is null) return null;
        try
        {
            if (!File.Exists(path)) return null;
            var data = await Task.Run(() => File.ReadAllBytes(path));
            var extension = Path.GetExtension(path);
            var name = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(path) : title.Trim();
            return new DragFile(name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? name : name + extension, data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A file name safe on every system, never empty.</summary>
    public static string Name(string? fileName)
    {
        var name = ExportNaming.CleanPart(Path.GetFileName(fileName ?? ""), 120);
        return name.Length == 0 ? "File" : name;
    }

    /// <summary>Removes the drag folders older than <paramref name="age"/> (best effort, never throws).</summary>
    public static void Purge(TimeSpan age, DateTime? now = null)
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            var limit = (now ?? DateTime.UtcNow) - age;
            foreach (var folder in Directory.GetDirectories(Root))
            {
                if (Directory.GetCreationTimeUtc(folder) >= limit) continue;
                try
                {
                    foreach (var file in Directory.GetFiles(folder)) File.SetAttributes(file, FileAttributes.Normal);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* removed below or next time */ }
                Cleanup.TryDeleteFolder(folder, log: false);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing to clean that we may touch.
        }
    }
}
