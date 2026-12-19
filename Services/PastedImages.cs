using System;
using System.Globalization;
using System.IO;

namespace Olympus_2.Services;

/// <summary>An image pasted from the clipboard, as a PNG (Q5).</summary>
public sealed record PastedImage(string FileName, byte[] Png)
{
    /// <summary>"Pasted image 2026-12-15 14.05.33.png".</summary>
    public static string NameFor(DateTime now) => "Pasted image " + now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".png";

    /// <summary>
    /// Writes the PNG to a new temporary folder and returns its path, so the place that receives it can use its ordinary "add these
    /// files" path (size limits, allowed types, audit) instead of a second one.
    /// </summary>
    public string WriteTemporaryFile() => WriteNamed(FileName, Png);

    /// <summary>Writes <paramref name="png"/> as <paramref name="fileName"/> in a new temporary folder and returns the path (Q20 uses it for a marked copy).</summary>
    public static string WriteNamed(string fileName, byte[] png)
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, ExportNaming.CleanPart(fileName, 120) is { Length: > 0 } name ? name : "Pasted image.png");
        File.WriteAllBytes(path, png);
        return path;
    }

    private static string Root => Path.Combine(Path.GetTempPath(), "Olympus", "Pasted");

    /// <summary>
    /// Removes the folders an earlier run left (pasted images, marked copies, B3.29 redacted and renamed copies) older than
    /// <paramref name="age"/>; best effort, at start.
    /// </summary>
    public static void Purge(TimeSpan age, DateTime? now = null)
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            var limit = (now ?? DateTime.UtcNow) - age;
            foreach (var folder in Directory.GetDirectories(Root))
                if (Directory.GetCreationTimeUtc(folder) < limit) Cleanup.TryDeleteFolder(folder, log: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing to clean that we may touch.
        }
    }
}
