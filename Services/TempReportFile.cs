using System;
using System.IO;

namespace Olympus_2.Services;

/// <summary>
/// Where a generated report is written to be shown in the document viewer, and where an email draft goes for the mail app. Both hold
/// report text, and the draft of an expiring link holds its address, so <see cref="Purge"/> empties the folders at start, sign-out and exit.
/// </summary>
public static class TempReportFile
{
    /// <summary>The folder of reports and email drafts.</summary>
    public const string Reports = "Reports";

    /// <summary>The folder of the PDFs that a person looks at before an expiring link is made (Q87).</summary>
    public const string Links = "Links";

    /// <summary>The folder both lie in; tests may replace it.</summary>
    internal static string Root { get; set; } = Path.Combine(Path.GetTempPath(), "Olympus");

    /// <summary>Removes the folder <see cref="PathFor"/> made for <paramref name="file"/> once it is empty (best effort); any other folder is left alone.</summary>
    public static void RemoveFolderOf(string file)
    {
        var folder = Path.GetDirectoryName(file);
        if (folder is null || !string.Equals(Path.GetDirectoryName(folder), Path.Combine(Root, Reports), StringComparison.OrdinalIgnoreCase)) return;
        Cleanup.TryDeleteFolder(folder, recursive: false, log: false);
    }

    /// <summary>
    /// A new path for <paramref name="fileName"/> under the temporary folder (its folder is created). Every call gets its own
    /// folder, so showing the same report twice never writes over a copy the viewer still has open.
    /// </summary>
    public static string PathFor(string fileName, string kind = Reports)
    {
        var folder = Path.Combine(Root, kind, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, Path.GetFileName(fileName));
    }

    /// <summary>Deletes every file in both folders. A file that another app still has open stays until the next time; nothing is thrown.</summary>
    public static void Purge()
    {
        foreach (var kind in new[] { Reports, Links })
        {
            var root = Path.Combine(Root, kind);
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var file in Directory.GetFiles(root)) Cleanup.TryDeleteFile(file, log: false);
                foreach (var folder in Directory.GetDirectories(root))
                {
                    foreach (var file in Directory.GetFiles(folder)) Cleanup.TryDeleteFile(file, log: false);
                    Cleanup.TryDeleteFolder(folder, recursive: false, log: false);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Nothing to clean that we may touch.
            }
        }
    }
}
