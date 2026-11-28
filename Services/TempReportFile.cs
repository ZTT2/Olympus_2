using System;
using System.IO;

namespace Olympus_2.Services;

/// <summary>Where a generated report is written to be shown in the document viewer.</summary>
public static class TempReportFile
{
    private static string Root => Path.Combine(Path.GetTempPath(), "Olympus", "Reports");

    /// <summary>Removes the folder <see cref="PathFor"/> made for <paramref name="file"/> once it is empty (best effort); any other folder is left alone.</summary>
    public static void RemoveFolderOf(string file)
    {
        var folder = Path.GetDirectoryName(file);
        if (folder is null || !string.Equals(Path.GetDirectoryName(folder), Root, StringComparison.OrdinalIgnoreCase)) return;
        Cleanup.TryDeleteFolder(folder, recursive: false, log: false);
    }

    /// <summary>
    /// A new path for <paramref name="fileName"/> under the temporary folder (its folder is created). Every call gets its own
    /// folder, so showing the same report twice never writes over a copy the viewer still has open.
    /// </summary>
    public static string PathFor(string fileName)
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, Path.GetFileName(fileName));
    }
}
