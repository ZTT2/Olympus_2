using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>What a roll back goes back to (B3.13): the app version that was installed before the last app update, and its files.</summary>
/// <param name="PreviousVersion">The version that was installed before the update.</param>
/// <param name="UpdatedTo">The version the update installed.</param>
/// <param name="PackageFile">The kept full package of <paramref name="PreviousVersion"/>.</param>
/// <param name="DatabaseFile">The database snapshot taken just before the update; null when none could be taken.</param>
/// <param name="KeptAt">When the update was installed.</param>
public sealed record RollbackPoint(string PreviousVersion, string UpdatedTo, string PackageFile, string? DatabaseFile, DateTime KeptAt)
{
    /// <summary>The size of the kept package, 0 when it is gone.</summary>
    public long PackageBytes => File.Exists(PackageFile) ? new FileInfo(PackageFile).Length : 0;

    public bool HasDatabase => DatabaseFile is not null && File.Exists(DatabaseFile);
}

/// <summary>
/// Roll back an app update (B3.13). Velopack never goes back to an older version by itself, so just before a newer version installs
/// (on exit or at launch) Olympus keeps the installed version's full package and a database snapshot in <c>Updates/previous</c> in
/// the data folder, with a feed index that names the package. Settings › About Olympus › Roll Back installs that version again from
/// the folder (Velopack's downgrade), optionally restores the snapshot, and skips the newer version until a later one comes.
/// Only the last update can be rolled back: each update replaces the kept version.
/// </summary>
public static class AppRollback
{
    public const string PointFileName = "rollback.json";
    public const string DatabaseFileName = "database-before-update.db";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>The kept version's folder in the data folder.</summary>
    public static string Folder => Path.Combine(GlobalConfig.appFolder, "Updates", "previous");

    /// <summary>The update channels whose index names the kept package: this computer's normal and pilot channel.</summary>
    public static IReadOnlyList<string> ChannelsOfThisComputer() =>
        new[] { AppUpdateChannel.Everyone, AppUpdateChannel.Pilot }.Select(AppUpdateSettings.ChannelName).OfType<string>().ToList();

    /// <summary>
    /// Keeps the installed version before <paramref name="newVersion"/> installs: copies its full package from the installer's
    /// packages folder, writes a feed index for it and takes a database snapshot. Replaces what an earlier update kept. Null when
    /// nothing could be kept (not an installed copy, no package); never throws.
    /// </summary>
    /// <param name="channels">The index files to write (default: <see cref="ChannelsOfThisComputer"/>).</param>
    /// <param name="snapshot">Writes the database snapshot to the given path, true when it did (default: <see cref="TakeSnapshot"/>).</param>
    public static RollbackPoint? KeepPrevious(IAppUpdateBackend backend, string newVersion, DateTime now, string? folder = null,
        IReadOnlyList<string>? channels = null, Func<string, bool>? snapshot = null)
    {
        try
        {
            if (backend.InstalledVersion is not { } current || backend.PackagesFolder is not { } packages) return null;
            if (current == newVersion) return null;
            if (FindFullPackage(packages, current) is not { } package)
            {
                LogService.Warn($"App updates: no package of Olympus {current} in {packages}; this update can't be rolled back");
                return null;
            }

            var dir = folder ?? Folder;
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            var kept = Path.Combine(dir, Path.GetFileName(package));
            File.Copy(package, kept);
            foreach (var channel in channels ?? ChannelsOfThisComputer())
                File.WriteAllText(Path.Combine(dir, $"releases.{channel}.json"), FeedIndex(kept, current));

            var database = Path.Combine(dir, DatabaseFileName);
            var hasDatabase = false;
            try { hasDatabase = (snapshot ?? TakeSnapshot)(database); }
            catch (Exception e) { LogService.Error("App updates: the database snapshot before the update failed", e); }

            var point = new RollbackPoint(current, newVersion, kept, hasDatabase ? database : null, now);
            File.WriteAllText(Path.Combine(dir, PointFileName), JsonSerializer.Serialize(point, JsonOptions));
            LogService.Info($"App updates: kept Olympus {current} for a roll back ({BackupService.FormatSize(point.PackageBytes)}" +
                            (hasDatabase ? ", with a database snapshot)" : ", no database snapshot)"));
            return point;
        }
        catch (Exception e)
        {
            LogService.Error("App updates: could not keep the installed version for a roll back", e);
            return null;
        }
    }

    /// <summary>The kept version, or null when there is none (or its package is gone).</summary>
    public static RollbackPoint? Load(string? folder = null)
    {
        var path = Path.Combine(folder ?? Folder, PointFileName);
        try
        {
            if (!File.Exists(path)) return null;
            var point = JsonSerializer.Deserialize<RollbackPoint>(File.ReadAllText(path), JsonOptions);
            return point is not null && File.Exists(point.PackageFile) ? point : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"App updates: could not read {path}", e);
            return null;
        }
    }

    /// <summary>
    /// Rolls back to the kept version: reads it from the folder, downloads it (a local copy), restores the database snapshot when
    /// asked, skips the newer version (<paramref name="skip"/>) and hands the version to <paramref name="updater"/>, which installs it
    /// when Olympus restarts. Returns null on success, else the message to show. Nothing changes when it fails before the restore.
    /// </summary>
    /// <param name="restore">Restores the database from the given snapshot (default: <see cref="BackupService.Restore"/>, administrators only).</param>
    public static async Task<string?> RollBackAsync(IAppUpdateBackend backend, AppUpdater updater, bool restoreDatabase, DateTime now,
        Action<string> skip, string? folder = null, Action<string>? restore = null, CancellationToken cancel = default)
    {
        var dir = folder ?? Folder;
        if (Load(dir) is not { } point) return "No previous version is kept on this computer.";
        try
        {
            var offer = await backend.CheckFolderAsync(dir, cancel).ConfigureAwait(false);
            if (offer is null || offer.Version != point.PreviousVersion)
                return $"Olympus {point.PreviousVersion} could not be read from the kept files.";
            await backend.DownloadAsync(offer, null, cancel).ConfigureAwait(false);
            if (restoreDatabase && point.HasDatabase)
                (restore ?? (path => BackupService.Restore(path, now)))(point.DatabaseFile!);
            skip(backend.InstalledVersion ?? point.UpdatedTo);
            File.Delete(Path.Combine(dir, PointFileName));
            updater.RollBackTo(offer);
            return null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogService.Error($"App updates: the roll back to Olympus {point.PreviousVersion} failed", e);
            return $"The roll back did not work: {e.Message}";
        }
    }

    /// <summary>The installer's full package of <paramref name="version"/> in <paramref name="packages"/> ("Olympus-2.90.1-full.nupkg",
    /// "Olympus-2.90.1-win-pilot-full.nupkg"), or null.</summary>
    internal static string? FindFullPackage(string packages, string version)
    {
        if (!Directory.Exists(packages)) return null;
        var pattern = new Regex($"-{Regex.Escape(version)}(-[A-Za-z0-9-]+)?-full\\.nupkg$", RegexOptions.IgnoreCase);
        return Directory.GetFiles(packages, "*-full.nupkg")
            .Where(f => pattern.IsMatch(Path.GetFileName(f)) && !Path.GetFileName(f).Contains($"-{version}-delta", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f).Length)
            .FirstOrDefault();
    }

    /// <summary>A Velopack feed index (<c>releases.&lt;channel&gt;.json</c>) that names one full package.</summary>
    internal static string FeedIndex(string package, string version)
    {
        var name = Path.GetFileName(package);
        var id = name[..name.IndexOf("-" + version, StringComparison.OrdinalIgnoreCase)];
        using var stream = File.OpenRead(package);
        var sha1 = Convert.ToHexString(SHA1.HashData(stream));
        stream.Position = 0;
        var sha256 = Convert.ToHexString(SHA256.HashData(stream));
        var asset = new Dictionary<string, object>
        {
            ["PackageId"] = id, ["Version"] = version, ["Type"] = "Full", ["FileName"] = name,
            ["SHA1"] = sha1, ["SHA256"] = sha256, ["Size"] = stream.Length, ["NotesMarkdown"] = "", ["NotesHtml"] = "",
        };
        return JsonSerializer.Serialize(new Dictionary<string, object> { ["Assets"] = new[] { asset } }, JsonOptions);
    }

    /// <summary>
    /// The database as it is before the update, at <paramref name="path"/>: a backup while the database is open (on exit), a copy of
    /// its files at launch (it is closed then and its key not read yet). False when there is no database.
    /// </summary>
    public static bool TakeSnapshot(string path)
    {
        var database = GlobalConfig.currentDBPath;
        if (!File.Exists(database) || new FileInfo(database).Length == 0) return false;
        if (GlobalConfig.databaseKey is not null)
        {
            BackupService.BackupTo(path);
            return true;
        }

        File.Copy(database, path, overwrite: true);
        if (File.Exists(database + "-wal")) File.Copy(database + "-wal", path + "-wal", overwrite: true);
        return true;
    }
}
