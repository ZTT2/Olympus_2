using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Lists the files under a folder for DICOM import. A folder that can't be read (no permission, vanished, I/O error)
/// is recorded in the skipped list with its path and reason and the walk goes on with the rest, instead of the whole
/// import failing.
/// </summary>
public static class DicomFolderWalker
{
    public const string FolderUnreadable = "Folder could not be read: ";

    public static List<string> Files(string root, List<SkippedFile> skipped, CancellationToken ct) =>
        Files(root, skipped, ct, f => Directory.EnumerateFiles(f), f => Directory.EnumerateDirectories(f));

    /// <summary>The walk with its two folder reads injected (tests make one folder throw).</summary>
    internal static List<string> Files(string root, List<SkippedFile> skipped, CancellationToken ct,
        Func<string, IEnumerable<string>> enumerateFiles, Func<string, IEnumerable<string>> enumerateFolders)
    {
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var folder = pending.Pop();
            try
            {
                // Both lists are read in full before anything is kept, so a folder that fails half-way adds nothing.
                var here = new List<string>(enumerateFiles(folder));
                var below = new List<string>(enumerateFolders(folder));
                files.AddRange(here);
                below.Reverse();   // popped in listing order
                foreach (var sub in below) pending.Push(sub);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                skipped.Add(new SkippedFile(folder, FolderUnreadable + e.Message));
                LogService.Warn("Skipped unreadable folder " + folder, e);
            }
        }
        return files;
    }
}
