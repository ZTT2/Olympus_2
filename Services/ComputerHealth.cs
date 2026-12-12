using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services;

/// <summary>One line of the computer health check (SET.16): what was checked, its tone, what was found and a fix hint.</summary>
/// <param name="Tone">A status tone: <see cref="Controls.StatusBadgeCell.Ok"/>, <c>Warn</c>, <c>Bad</c> or <c>Info</c>.</param>
public sealed record HealthCheckItem(string Title, string Tone, string Word, string Detail, string? Fix)
{
    public bool HasFix => !string.IsNullOrEmpty(Fix);
}

/// <summary>What the health check reads, so the rules can be tested without this computer's state.</summary>
public sealed record HealthCheckFacts(
    string DataFolder,
    bool DataFolderWritable,
    long? FreeBytes,
    GpuState Gpu,
    bool GpuOff,
    DateTime? LastBackup,
    bool SyncSetUp,
    DateTimeOffset? LastSynced,
    DateTimeOffset Now);

/// <summary>
/// Settings › About Olympus › Computer health (SET.16): checks the data folder is writable, the free disk space, the GPU, the
/// last backup and how long ago sync ran, each with a fix hint, to answer "why is it slow" before a support call. Read only:
/// it never changes a setting.
/// </summary>
public static class ComputerHealth
{
    public const long LowDiskBytes = 10L * 1024 * 1024 * 1024;
    public const long VeryLowDiskBytes = 2L * 1024 * 1024 * 1024;
    public static readonly TimeSpan BackupWarnAge = TimeSpan.FromDays(2);
    public static readonly TimeSpan BackupBadAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan SyncWarnAge = TimeSpan.FromDays(1);
    public static readonly TimeSpan SyncBadAge = TimeSpan.FromDays(7);

    private const string Ok = Controls.StatusBadgeCell.Ok;
    private const string Warn = Controls.StatusBadgeCell.Warn;
    private const string Bad = Controls.StatusBadgeCell.Bad;
    private const string Info = Controls.StatusBadgeCell.Info;

    /// <summary>The check's lines for <paramref name="facts"/>.</summary>
    public static IReadOnlyList<HealthCheckItem> Evaluate(HealthCheckFacts facts) =>
    [
        facts.DataFolderWritable
            ? new("Data folder", Ok, "Writable", facts.DataFolder, null)
            : new("Data folder", Bad, "Not writable", facts.DataFolder,
                "Olympus cannot save here. Check the folder's permissions, or that the drive is connected and not full."),
        Disk(facts.FreeBytes),
        Gpu(facts.Gpu, facts.GpuOff),
        Backup(facts.LastBackup, facts.Now),
        Sync(facts.SyncSetUp, facts.LastSynced, facts.Now)
    ];

    private static HealthCheckItem Disk(long? free)
    {
        if (free is not { } bytes) return new("Disk space", Info, "Unknown", "The free space could not be read.", null);
        var text = $"{BackupService.FormatSize(bytes)} free on the data folder's drive";
        if (bytes < VeryLowDiskBytes)
            return new("Disk space", Bad, "Very low", text, "Free some space: backups, simulations and saving may fail. Old backups are in the data folder's Backups.");
        if (bytes < LowDiskBytes)
            return new("Disk space", Warn, "Low", text, "Free some space soon; simulations and backups need room.");
        return new("Disk space", Ok, "Enough", text, null);
    }

    private static HealthCheckItem Gpu(GpuState state, bool off) => off
        ? new("GPU", Info, "Off", "Simulations run on the CPU (your choice in Simulation on this computer).", null)
        : state switch
        {
            GpuState.Ready => new("GPU", Ok, "Working", "Simulations use the graphics card.", null),
            GpuState.Checking => new("GPU", Info, "Checking", "The graphics card is being checked.", null),
            GpuState.NotChecked => new("GPU", Info, "Not checked", "The first simulation checks the graphics card.", "Settings › Simulation on this computer checks it now."),
            GpuState.TurnedOff => new("GPU", Warn, "Turned off", "The graphics card stopped working during this session; simulations run on the CPU and are slower.",
                "Try the GPU again in Settings › Simulation on this computer, or restart Olympus."),
            _ => new("GPU", Warn, "Not available", "No usable graphics card: simulations run on the CPU and are slower.",
                "Update the graphics driver, then try the GPU again in Settings › Simulation on this computer.")
        };

    private static HealthCheckItem Backup(DateTime? last, DateTimeOffset now)
    {
        const string fix = "Back up now in Administration › Data, or turn on automatic backups there.";
        if (last is not { } at) return new("Last backup", Bad, "None", "No backup of this database was found.", fix);
        var age = now.LocalDateTime - at;
        var text = $"{at.ToString("g", CultureInfo.CurrentCulture)} ({Ago(age)})";
        if (age > BackupBadAge) return new("Last backup", Bad, "Too old", text, fix);
        if (age > BackupWarnAge) return new("Last backup", Warn, "Old", text, fix);
        return new("Last backup", Ok, "Recent", text, null);
    }

    private static HealthCheckItem Sync(bool setUp, DateTimeOffset? last, DateTimeOffset now)
    {
        if (!setUp) return new("Sync", Info, "Not set up", "This computer does not sync with a server.", null);
        const string fix = "Check the connection in Settings › Multi-user Sync, then Sync Now.";
        if (last is not { } at) return new("Sync", Warn, "Not synced yet", "This computer has not synced yet.", fix);
        var age = now - at;
        var text = $"Last synced {at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)} ({Ago(age)})";
        if (age > SyncBadAge) return new("Sync", Bad, "Too old", text, fix);
        if (age > SyncWarnAge) return new("Sync", Warn, "Old", text, fix);
        return new("Sync", Ok, "Recent", text, null);
    }

    /// <summary>"3 days ago", "5 hours ago", "just now".</summary>
    public static string Ago(TimeSpan age) => age.TotalDays >= 1
        ? $"{(int)age.TotalDays} {((int)age.TotalDays == 1 ? "day" : "days")} ago"
        : age.TotalHours >= 1
            ? $"{(int)age.TotalHours} {((int)age.TotalHours == 1 ? "hour" : "hours")} ago"
            : "just now";

    /// <summary>Reads this computer's facts (disk, files and the database; call off the UI thread).</summary>
    public static HealthCheckFacts Read(TimeProvider? time = null)
    {
        var folder = GlobalConfig.appFolder;
        var syncSetUp = false;
        DateTimeOffset? lastSynced = null;
        try
        {
            var cs = GlobalConfig.ConnectionString;
            syncSetUp = Olympus_2.Services.Sync.SyncSettings.ServerAddress(cs) is not null;
            if (syncSetUp
                && DateTimeOffset.TryParse(Olympus_2.Services.Sync.SyncSettings.State(cs, Olympus_2.Services.Sync.SyncEngine.LastRunKey), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var at))
                lastSynced = at;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("The health check could not read the sync state", e);
        }

        DateTime? lastBackup = null;
        try
        {
            foreach (var backup in BackupService.GetBackups())
                if (lastBackup is null || backup.Created > lastBackup) lastBackup = backup.Created;
        }
        catch (IOException e)
        {
            LogService.Warn("The health check could not list the backups", e);
        }

        return new HealthCheckFacts(folder, CanWrite(folder), FreeBytes(folder), ComputeSetup.State,
            ComputeSetup.Policy == Olympus.Simulation.Compute.ComputePolicy.CpuOnly, lastBackup, syncSetUp, lastSynced,
            (time ?? TimeProvider.System).GetLocalNow());
    }

    /// <summary>A small file can be written and deleted in <paramref name="folder"/>.</summary>
    public static bool CanWrite(string folder)
    {
        var probe = Path.Combine(folder, $".health-check-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static long? FreeBytes(string folder)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(folder)) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
