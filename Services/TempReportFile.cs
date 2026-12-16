using System;
using System.IO;

namespace Olympus_2.Services;

/// <summary>
/// Where a generated report is written to be shown in the document viewer, and where an email draft goes for the mail app. Both hold
/// report text, and the draft of an expiring link holds its address, so <see cref="Purge"/> empties the folders
/// at the start. Sign-out and exit leave what is younger than <see cref="StillRead"/>: a slow mail app may not have read the draft yet.
/// </summary>
public static class TempReportFile
{
    /// <summary>The folder of reports and email drafts.</summary>
    public const string Reports = "Reports";

    /// <summary>The folder of the PDFs that a person looks at before an expiring link is made (Q87).</summary>
    public const string Links = "Links";

    /// <summary>How long another app may need to read a file that was just opened in it.</summary>
    public static readonly TimeSpan StillRead = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The folder both lie in; tests may replace it. The temporary folder of Windows belongs to the user; on Linux all users share it,
    /// so there the folder has the user's name and only that user may open it.
    /// </summary>
    internal static string Root { get; set; } = Path.Combine(Path.GetTempPath(), OperatingSystem.IsWindows() ? "Olympus" : "Olympus-" + Environment.UserName);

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
        MakeFolder(Root);
        MakeFolder(Path.Combine(Root, kind));
        MakeFolder(folder);
        return Path.Combine(folder, Path.GetFileName(fileName));
    }

    private static void MakeFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }

        const UnixFileMode onlyTheUser = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;   // 0700
        Directory.CreateDirectory(folder, onlyTheUser);
        if (IsLink(folder)) throw new IOException($"The temporary folder {folder} is a link.");
        File.SetUnixFileMode(folder, onlyTheUser);   // a folder that was there; refused when another user made it
    }

    private static bool IsLink(string folder) => File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint);

    /// <summary>
    /// Deletes the files in both folders, but not those written less than <paramref name="keepYounger"/> ago. A folder that is a link is left
    /// alone: what it points to is not ours. A file that another app still has open stays until the next time; nothing is thrown.
    /// </summary>
    public static void Purge(TimeSpan keepYounger = default)
    {
        var limit = DateTime.UtcNow - keepYounger;
        foreach (var kind in new[] { Reports, Links })
        {
            var root = Path.Combine(Root, kind);
            try
            {
                if (!Directory.Exists(root) || IsLink(Root) || IsLink(root)) continue;
                DeleteFiles(root);
                foreach (var folder in Directory.GetDirectories(root))
                {
                    if (IsLink(folder)) continue;
                    DeleteFiles(folder);
                    Cleanup.TryDeleteFolder(folder, recursive: false, log: false);   // stays while a file is in it
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Nothing to clean that we may touch.
            }
        }

        void DeleteFiles(string folder)
        {
            foreach (var file in Directory.GetFiles(folder))
            {
                // A copied file keeps the time of its source, so the time it was made here counts too.
                if (keepYounger > TimeSpan.Zero && (File.GetLastWriteTimeUtc(file) > limit || File.GetCreationTimeUtc(file) > limit)) continue;
                Cleanup.TryDeleteFile(file, log: false);
            }
        }
    }
}
