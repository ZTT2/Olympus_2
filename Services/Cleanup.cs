using System;
using System.IO;

namespace Olympus_2.Services;

/// <summary>
/// Best-effort deletion of a folder or file (WP-63): a file that is in use or a folder that is read-only is logged and left, and
/// the caller carries on. Only <see cref="IOException"/> and <see cref="UnauthorizedAccessException"/> are swallowed; anything
/// else is a bug and propagates.
/// </summary>
internal static class Cleanup
{
    /// <summary>
    /// Deletes <paramref name="folder"/> when it exists. Returns whether it deleted it. A failure is logged as "Could not delete
    /// {what} {folder}" (or "Could not delete {folder}" when <paramref name="what"/> is null), or not at all when
    /// <paramref name="log"/> is false.
    /// </summary>
    public static bool TryDeleteFolder(string folder, string? what = null, bool recursive = true, bool log = true)
    {
        try
        {
            if (!Directory.Exists(folder)) return false;
            Directory.Delete(folder, recursive);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (log) LogService.Warn(what is null ? "Could not delete " + folder : $"Could not delete {what} {folder}", e);
            return false;
        }
    }

    /// <summary>Deletes <paramref name="file"/> (nothing when it is gone). Returns whether the delete went through; the log text is as for <see cref="TryDeleteFolder"/>.</summary>
    public static bool TryDeleteFile(string file, string? what = null, bool log = true)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (log) LogService.Warn(what is null ? "Could not delete " + file : $"Could not delete {what} {file}", e);
            return false;
        }
    }
}
