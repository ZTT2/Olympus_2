using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One tile of Administration › Backups and recovery's protection summary (ADM-06): what it is, how it stands, and its one action.</summary>
public sealed record ProtectionTile(string Title, string Value, string Tone, string ActionText, ICommand? Command, string Tip);

/// <summary>
/// Administration › Backups and recovery: the data-protection summary at the top of the tab (ADM-06) and what a restore would
/// lose (ADM-07).
/// </summary>
public partial class AdminViewModel
{
    /// <summary>Older than this, a database or asset backup shows as a warning.</summary>
    internal static readonly TimeSpan StaleBackupAge = TimeSpan.FromDays(7);

    /// <summary>ADM.05: the free space of the Backups drive (replaced by tests).</summary>
    internal Func<long?> FreeBytes { get; set; } = () => BackupService.FreeBytes();

    /// <summary>ADM.05: the Backups drive is nearly full (shown as a banner over the tab and on the Database backup tile), or null.</summary>
    [ObservableProperty] private string? _diskWarning;

    /// <summary>Database backup, Asset backup, Recovery key and Sync, in that order.</summary>
    [ObservableProperty] private IReadOnlyList<ProtectionTile> _protectionTiles = Array.Empty<ProtectionTile>();

    /// <summary>"12 min ago", "5 h ago", "12 days ago".</summary>
    internal static string Ago(DateTime at, DateTime now)
    {
        var age = now - at;
        if (age < TimeSpan.FromHours(1)) return $"{Math.Max(0, (int)age.TotalMinutes)} min ago";
        if (age < TimeSpan.FromHours(48)) return $"{(int)age.TotalHours} h ago";
        return $"{((int)age.TotalDays).Plural("day")} ago";
    }

    private void UpdateProtectionTiles()
    {
        var now = DateTime.Now;
        var newest = Backups.FirstOrDefault();
        // ADM.05: a nearly full Backups drive is a warning on the tile (and a banner over the tab) before backups start failing.
        var free = FreeBytes();
        DiskWarning = BackupService.DiskWarning(free, newest?.Size ?? 0);
        var database = DiskWarning is { } disk
            ? new ProtectionTile("Database backup", $"Low disk: {BackupService.FormatGigabytes(free ?? 0)} free", StatusBadgeCell.Warn,
                "Open Folder", OpenBackupFolderCommand, disk)
            : newest is null
            ? new ProtectionTile("Database backup", "None yet", StatusBadgeCell.Bad, "Back Up Now", BackupNowCommand,
                "No backup of the database is in the Backups folder.")
            : new ProtectionTile("Database backup", Ago(newest.Created, now),
                now - newest.Created > StaleBackupAge ? StatusBadgeCell.Warn : StatusBadgeCell.Ok, "Back Up Now", BackupNowCommand,
                $"Newest backup: {newest.CreatedDisplay} ({newest.Kind.ToLower(CultureInfo.CurrentCulture)}, {newest.SizeDisplay})");

        var lastAssets = BackupService.Settings.LastAssetBackup?.ToLocalTime();
        var assets = !AssetBackup.HasAssetBackupFolder
            ? new ProtectionTile("Asset backup", "No folder chosen", StatusBadgeCell.Warn, "Back Up Assets", AssetBackup.BackUpAssetsNowCommand,
                "Choose an asset backup folder under Asset Backup below: photos, attached reports and image series are not copied yet.")
            : lastAssets is not { } at
                ? new ProtectionTile("Asset backup", "Never", StatusBadgeCell.Warn, "Back Up Assets", AssetBackup.BackUpAssetsNowCommand,
                    "The asset folder has not been copied yet.")
                : new ProtectionTile("Asset backup", Ago(at, now), now - at > StaleBackupAge ? StatusBadgeCell.Warn : StatusBadgeCell.Ok,
                    "Back Up Assets", AssetBackup.BackUpAssetsNowCommand, AssetBackup.AssetBackupSummary);

        var key = !DatabaseEncryption.IsEncrypted
            ? new ProtectionTile("Recovery key", "Not encrypted", StatusBadgeCell.Neutral, "Show Key…", ShowRecoveryKeyCommand,
                "The database is not encrypted, so there is no recovery key.")
            : DatabaseEncryption.RecoveryKeyNeedsSaving
                ? new ProtectionTile("Recovery key", "Not saved yet", StatusBadgeCell.Bad, "Show Key…", ShowRecoveryKeyCommand,
                    "Nobody has saved this computer's recovery key yet: without it, a backup can't be opened on another computer.")
                : new ProtectionTile("Recovery key", "Saved", StatusBadgeCell.Ok, "Show Key…", ShowRecoveryKeyCommand,
                    "The recovery key was saved when it was made. Keep a copy away from this computer.");

        var sync = !MultiUserSync.IsConnected
            ? new ProtectionTile("Sync", "Not connected", StatusBadgeCell.Neutral, "Set Up…", OpenSyncTabCommand,
                "This computer does not sync with a sync service.")
            : new ProtectionTile("Sync", MultiUserSync.HasStatusProblem ? "Problem" : "Connected",
                MultiUserSync.HasStatusProblem ? StatusBadgeCell.Bad : StatusBadgeCell.Ok, "Sync Now", MultiUserSync.SyncNowCommand,
                MultiUserSync.StatusText);

        ProtectionTiles = new[] { database, assets, key, sync };
    }

    /// <summary>
    /// What restoring a backup made at <paramref name="madeAt"/> loses, from the audit trail's records changed since then:
    /// "Since this backup: 14 tests, 3 units and 1 account were changed. These changes will be lost."
    /// </summary>
    internal static string LostChanges(IEnumerable<(string Entity, string EntityId)> changed)
    {
        var counts = changed
            .Select(c => c.Entity == "TestResult" ? ("TestSession", c.EntityId.Split('/')[0]) : c)
            .Distinct()
            .GroupBy(c => c.Item1)
            .Select(g => (Words: RecordWords(g.Key), Count: g.Count()))
            .OrderByDescending(g => g.Count).ThenBy(g => g.Words.One, StringComparer.Ordinal)
            .Select(g => g.Count.Plural(g.Words.One, g.Words.Many))
            .ToList();
        if (counts.Count == 0) return "Nothing in the audit trail was changed since this backup.";
        var list = counts.Count == 1 ? counts[0] : string.Join(", ", counts.Take(counts.Count - 1)) + " and " + counts[^1];
        return $"Since this backup: {list} {(counts.Count == 1 && counts[0].StartsWith("1 ", StringComparison.Ordinal) ? "was" : "were")} changed. These changes will be lost.";
    }

    /// <summary>An audit trail record kind in words: "TestSession" is a test, "User" an account, "SiteDocument" a site document.</summary>
    internal static (string One, string Many) RecordWords(string entity)
    {
        switch (entity)
        {
            case "TestSession": return ("test", "tests");
            case "User": return ("account", "accounts");
        }

        var words = string.Concat(entity.Select((ch, i) => i > 0 && char.IsUpper(ch) ? " " + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));
        return words.EndsWith("series", StringComparison.Ordinal) ? (words, words)
            : words.EndsWith('y') ? (words, words[..^1] + "ies") : (words, words + "s");
    }
}
