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
