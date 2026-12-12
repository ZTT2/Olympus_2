using System;
using System.Globalization;
using System.IO;

namespace Olympus_2.Services;

/// <summary>ADM.05: the free space on the drive of the Backups folder, and when it is too little.</summary>
public static partial class BackupService
{
    /// <summary>Under this much free space the Database backup tile warns.</summary>
    public const long LowDiskBytes = 10L * 1024 * 1024 * 1024;

    /// <summary>How many more backups the free space must hold before the tile warns that the next ones will not fit.</summary>
    public const int BackupsThatMustFit = 3;

    /// <summary>Free bytes on the drive that holds <paramref name="folder"/> (the Backups folder by default), or null when unknown.</summary>
    public static long? FreeBytes(string? folder = null)
    {
        try
        {
            var full = Path.GetFullPath(folder ?? Folder);
            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return null;
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LogService.Warn("The free space of the Backups drive could not be read", e);
            return null;
        }
    }

    /// <summary>
    /// The warning for the Database backup tile, or null: under <see cref="LowDiskBytes"/> free, or too little for
    /// <see cref="BackupsThatMustFit"/> more backups the size of the newest (<paramref name="newestBackupBytes"/>).
    /// </summary>
    public static string? DiskWarning(long? freeBytes, long newestBackupBytes)
    {
        if (freeBytes is not { } free) return null;
        if (newestBackupBytes > 0 && free < newestBackupBytes * BackupsThatMustFit)
            return $"Only {FormatGigabytes(free)} free on the Backups drive: the next backups may not fit. Free some space or move older backups.";
        if (free < LowDiskBytes)
            return $"Only {FormatGigabytes(free)} free on the Backups drive. Backups stop when the drive is full: free some space.";
        return null;
    }

    /// <summary>"9.4 GB".</summary>
    public static string FormatGigabytes(long bytes) =>
        (bytes / (1024.0 * 1024 * 1024)).ToString("0.#", CultureInfo.CurrentCulture) + " GB";
}
