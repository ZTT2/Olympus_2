using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>What a health check line's fix button does (ADM.13); the page maps each to its command.</summary>
public enum HealthFix
{
    None,
    CheckIntegrity,
    OpenBackups,
    BackUpNow,
    OpenBackupFolder,
    OpenReportsFolder,
    SyncNow,
    OpenSyncTab,
    ShowErrors
}

/// <summary>One line of the health check: what, how it stands (a pill), why, and its fix.</summary>
public sealed record HealthLine(string Title, string Value, string Tone, string Tip, HealthFix Fix = HealthFix.None, string? FixText = null)
{
    public bool HasFix => Fix != HealthFix.None;
}

/// <summary>The facts the health check judges (read by <see cref="HealthCheck.Read"/>, or made up by tests).</summary>
public sealed record HealthFacts
{
    /// <summary>The integrity check ran (at start-up or with Check Now).</summary>
    public bool IntegrityChecked { get; init; }

    /// <summary>SQLite's first finding, or null when sound.</summary>
    public string? IntegrityProblem { get; init; }

    public long DatabaseBytes { get; init; }

    /// <summary>The size of the oldest backup of the last 30 days (how big the database was then), or null.</summary>
    public long? DatabaseBytesMonthAgo { get; init; }

    /// <summary>Report files in Assets/Reports that no unit report names.</summary>
    public int OrphanReportFiles { get; init; }

    public DateTime? LastBackup { get; init; }
    public long? FreeBytes { get; init; }
    public long NewestBackupBytes { get; init; }

    /// <summary>This computer syncs with a sync service.</summary>
    public bool SyncSetUp { get; init; }

    public DateTimeOffset? LastSynced { get; init; }
    public string? SyncError { get; init; }

    /// <summary>Errors in the log in the last 7 days.</summary>
    public int ErrorsLastWeek { get; init; }
}

/// <summary>
/// The health check of Administration › Maintenance (ADM.13): database integrity, size growth, orphan report files, last
/// backup, free disk, sync lag and errors in the last 7 days, each a line with a pill and a fix. <see cref="Lines"/> is pure;
/// <see cref="Read"/> gathers the facts (files, the database, the log) off the UI thread. Not the protection summary of the
/// Backups tab (glossary): that one is about backups only.
/// </summary>
public static class HealthCheck
{
    /// <summary>A sync older than this is lagging.</summary>
    public static readonly TimeSpan SyncLagWarning = TimeSpan.FromHours(24);

    public static IReadOnlyList<HealthLine> Lines(HealthFacts f, DateTime now)
    {
        var lines = new List<HealthLine>
        {
            !f.IntegrityChecked
                ? new HealthLine("Database integrity", "Not checked", StatusBadgeCell.Neutral, "The check runs after Olympus starts; Check Now runs it again.",
                    HealthFix.CheckIntegrity, "Check Now")
                : f.IntegrityProblem is { } problem
                    ? new HealthLine("Database integrity", "Damaged", StatusBadgeCell.Bad, $"SQLite found: {problem}. Restore the database from a backup.",
                        HealthFix.OpenBackups, "Backups…")
                    : new HealthLine("Database integrity", "OK", StatusBadgeCell.Ok, "SQLite's quick check found nothing wrong.", HealthFix.CheckIntegrity, "Check Again"),
            SizeLine(f)
        };

        lines.Add(f.OrphanReportFiles == 0
            ? new HealthLine("Orphan files", "None", StatusBadgeCell.Ok, "Every file in Assets/Reports belongs to a unit report.")
            : new HealthLine("Orphan files", f.OrphanReportFiles.Plural("file"), StatusBadgeCell.Warn,
                "Files in Assets/Reports that no unit report names (left from a failed delete or copied in by hand). Check them, then delete them in the folder.",
                HealthFix.OpenReportsFolder, "Open Folder"));

        lines.Add(f.LastBackup is not { } last
            ? new HealthLine("Last backup", "None", StatusBadgeCell.Bad, "No backup of the database is in the Backups folder.", HealthFix.BackUpNow, "Back Up Now")
            : new HealthLine("Last backup", Ago(now - last), now - last > TimeSpan.FromDays(7) ? StatusBadgeCell.Warn : StatusBadgeCell.Ok,
                $"Newest backup: {last.ToString("g", CultureInfo.CurrentCulture)}.", HealthFix.BackUpNow, "Back Up Now"));

        var disk = BackupService.DiskWarning(f.FreeBytes, f.NewestBackupBytes);
        lines.Add(f.FreeBytes is not { } free
            ? new HealthLine("Free disk (Backups)", "Unknown", StatusBadgeCell.Neutral, "The free space of the Backups drive could not be read.")
            : new HealthLine("Free disk (Backups)", BackupService.FormatGigabytes(free), disk is null ? StatusBadgeCell.Ok : StatusBadgeCell.Warn,
                disk ?? "Enough room for the next backups.", disk is null ? HealthFix.None : HealthFix.OpenBackupFolder, disk is null ? null : "Open Folder"));

        lines.Add(!f.SyncSetUp
            ? new HealthLine("Sync lag", "Not set up", StatusBadgeCell.Neutral, "This computer does not sync with a sync service.", HealthFix.OpenSyncTab, "Set Up…")
            : f.SyncError is { } error
                ? new HealthLine("Sync lag", "Problem", StatusBadgeCell.Bad, error, HealthFix.SyncNow, "Sync Now")
                : f.LastSynced is not { } synced
                    ? new HealthLine("Sync lag", "Never synced", StatusBadgeCell.Warn, "This computer has not synced yet.", HealthFix.SyncNow, "Sync Now")
                    : new HealthLine("Sync lag", Ago(now - synced.LocalDateTime), now - synced.LocalDateTime > SyncLagWarning ? StatusBadgeCell.Warn : StatusBadgeCell.Ok,
                        $"Last synced {synced.LocalDateTime.ToString("g", CultureInfo.CurrentCulture)}.", HealthFix.SyncNow, "Sync Now"));

        lines.Add(new HealthLine("Errors in 7 days", f.ErrorsLastWeek.ToString(CultureInfo.CurrentCulture),
            f.ErrorsLastWeek == 0 ? StatusBadgeCell.Ok : StatusBadgeCell.Bad,
            f.ErrorsLastWeek == 0 ? "No errors in the log in the last 7 days." : "Errors written to the log in the last 7 days: see Recent Errors below.",
            f.ErrorsLastWeek == 0 ? HealthFix.None : HealthFix.ShowErrors, f.ErrorsLastWeek == 0 ? null : "Show"));
        return lines;
    }

    private static HealthLine SizeLine(HealthFacts f)
    {
        var size = BackupService.FormatSize(f.DatabaseBytes);
        if (f.DatabaseBytesMonthAgo is not { } then || then <= 0)
            return new HealthLine("Database size", size, StatusBadgeCell.Neutral, "No backup from the last 30 days to compare the size with.");
        var grown = f.DatabaseBytes - then;
        var text = grown >= 0 ? $"{size} (+{BackupService.FormatSize(grown)} in 30 days)" : $"{size} (−{BackupService.FormatSize(-grown)} in 30 days)";
        // Doubling in a month is unusual for practice data: worth a look (a large import, image series in the database).
        return new HealthLine("Database size", text, grown > then ? StatusBadgeCell.Warn : StatusBadgeCell.Ok,
            "The size now against the oldest backup of the last 30 days.");
    }

    /// <summary>"12 min", "5 h", "3 days".</summary>
    internal static string Ago(TimeSpan age) =>
        age < TimeSpan.FromHours(1) ? $"{Math.Max(0, (int)age.TotalMinutes)} min ago"
        : age < TimeSpan.FromHours(48) ? $"{(int)age.TotalHours} h ago"
        : $"{((int)age.TotalDays).Plural("day")} ago";

    /// <summary>
    /// Gathers the facts (files, the database, the log). <paramref name="integrity"/> is the integrity finding to report:
    /// pass the start-up result, or the result of a new check.
    /// </summary>
    public static HealthFacts Read(bool integrityChecked, string? integrity, bool syncSetUp, DateTime now)
    {
        var dbFile = new FileInfo(GlobalConfig.currentDBPath);
        var backups = BackupService.GetBackups();
        var monthAgo = backups.Where(b => b.Created >= now.AddDays(-30)).OrderBy(b => b.Created).FirstOrDefault();
        DateTimeOffset? synced = null;
        string? syncError = null;
        if (syncSetUp)
        {
            var cs = GlobalConfig.ConnectionString;
            var lastRun = Sync.SyncSettings.State(cs, Sync.SyncEngine.LastRunKey);
            synced = DateTimeOffset.TryParse(lastRun, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;
            syncError = Sync.SyncSettings.State(cs, Sync.SyncEngine.LastErrorKey);
        }

        return new HealthFacts
        {
            IntegrityChecked = integrityChecked,
            IntegrityProblem = integrity,
            DatabaseBytes = dbFile.Exists ? dbFile.Length : 0,
            DatabaseBytesMonthAgo = monthAgo?.Size,
            OrphanReportFiles = OrphanReportFiles().Count,
            LastBackup = backups.FirstOrDefault()?.Created,
            FreeBytes = BackupService.FreeBytes(),
            NewestBackupBytes = backups.FirstOrDefault()?.Size ?? 0,
            SyncSetUp = syncSetUp,
            LastSynced = synced,
            SyncError = syncError,
            ErrorsLastWeek = LogReader.CountErrors(now.AddDays(-7))
        };
    }

    /// <summary>Files in Assets/Reports that no unit report names (none when the table or folder is missing).</summary>
    public static List<string> OrphanReportFiles()
    {
        var folder = GlobalConfig.assetPath_Reports;
        if (!Directory.Exists(folder)) return new List<string>();
        HashSet<string> named;
        try
        {
            named = Db.Query("SELECT FilePath FROM UnitReports", r => r.Str(0))
                .Select(p => GlobalConfig.ResolveAssetFileIn(p, folder))
                .OfType<string>()
                .Select(Path.GetFullPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<string>();
        }

        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !named.Contains(Path.GetFullPath(f)))
            .ToList();
    }

    /// <summary>Runs SQLite's quick check now (Check Now): null when sound, else its first finding.</summary>
    public static string? CheckIntegrityNow()
    {
        string? problem = null;
        BackupService.Serialised(() => problem = DatabaseSchema.CheckIntegrity());
        return problem;
    }
}
