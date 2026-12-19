using System;
using System.Collections.Generic;
using System.Globalization;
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
/// <param name="UpdatedTo">The version the update installs.</param>
/// <param name="PackageFile">The kept full package of <paramref name="PreviousVersion"/>.</param>
/// <param name="DatabaseFile">The database snapshot taken just before the update installed; null when none was taken.</param>
/// <param name="KeptAt">When the package was kept (before the download of the update).</param>
public sealed record RollbackPoint(string PreviousVersion, string UpdatedTo, string PackageFile, string? DatabaseFile, DateTime KeptAt)
{
    /// <summary>The practice data folder the snapshot belongs to: it is restored only while that practice is open.</summary>
    public string? DataFolder { get; init; }

    /// <summary>When the database snapshot was taken.</summary>
    public DateTime? SnapshotAt { get; init; }

    /// <summary>A roll back was started: the older version installs at the restart, and its first start finishes it.</summary>
    public bool Pending { get; init; }

    /// <summary>With <see cref="Pending"/>: the older version's first start restores the snapshot before the database opens.</summary>
    public bool RestoreDatabase { get; init; }

    /// <summary>The size of the kept package, 0 when it is gone.</summary>
    public long PackageBytes => File.Exists(PackageFile) ? new FileInfo(PackageFile).Length : 0;

    public bool HasDatabase => DatabaseFile is not null && File.Exists(DatabaseFile);

    /// <summary>A snapshot exists and belongs to the practice in <paramref name="dataFolder"/>.</summary>
    public bool CanRestoreIn(string dataFolder) =>
        HasDatabase && DataFolder is not null &&
        string.Equals(Path.GetFullPath(DataFolder), Path.GetFullPath(dataFolder), StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Roll back an app update (B3.13). Velopack never goes back to an older version by itself, and its download of a new version
/// deletes the installed version's package. So before the download (<see cref="KeepPackage"/>) Olympus copies the installed
/// version's full package into a per-computer folder with a feed index that names it, and just before the install
/// (<see cref="KeepSnapshot"/>) it takes a database snapshot in the open practice's data folder. Settings › About Olympus ›
/// Roll Back installs that version again from the folder (Velopack's downgrade) and marks the point pending; the older version's
/// first start (<see cref="FinishAtStart"/>) restores the snapshot when asked, before the database opens. Only the last update
/// can be rolled back: each update replaces the kept version.
/// </summary>
public static class AppRollback
{
    public const string PointFileName = "rollback.json";
    public const string DatabaseFileName = "database-before-update.db";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>The kept version's folder: per computer (the install is), not per practice.</summary>
    public static string Folder => Path.Combine(AppUpdateSettings.ComputerFolder, "previous");

    /// <summary>Where the open practice's snapshot goes.</summary>
    public static string SnapshotFolder(string dataFolder) => Path.Combine(dataFolder, "Updates");

    /// <summary>The update channels whose index names the kept package: this computer's normal and pilot channel.</summary>
    public static IReadOnlyList<string> ChannelsOfThisComputer() =>
        new[] { AppUpdateChannel.Everyone, AppUpdateChannel.Pilot }.Select(AppUpdateSettings.ChannelName).OfType<string>().ToList();

    /// <summary>
    /// Before the download of <paramref name="newVersion"/>: keeps the installed version's full package, with a feed index for it.
    /// When it is already kept (a second update before a restart) only the target version changes. Null when nothing could be
    /// kept (not an installed copy, no package); never throws.
    /// </summary>
    /// <param name="channels">The index files to write (default: <see cref="ChannelsOfThisComputer"/>).</param>
    public static RollbackPoint? KeepPackage(IAppUpdateBackend backend, string newVersion, DateTime now, string? folder = null,
        IReadOnlyList<string>? channels = null)
    {
        try
        {
            if (backend.InstalledVersion is not { } current || backend.PackagesFolder is not { } packages) return null;
            if (current == newVersion) return null;
            var dir = folder ?? Folder;
            if (Read(dir) is { Pending: false } kept && kept.PreviousVersion == current && File.Exists(kept.PackageFile))
            {
                var retargeted = kept with { UpdatedTo = newVersion, DatabaseFile = null, DataFolder = null, SnapshotAt = null };
                Save(retargeted, dir);
                return retargeted;
            }

            if (FindFullPackage(packages, current) is not { } package)
            {
                LogService.Warn($"App updates: no package of Olympus {current} in {packages}; this update can't be rolled back");
                return null;
            }

            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            var copy = Path.Combine(dir, Path.GetFileName(package));
            File.Copy(package, copy);
            foreach (var channel in channels ?? ChannelsOfThisComputer())
                File.WriteAllText(Path.Combine(dir, $"releases.{channel}.json"), FeedIndex(copy, current));

            var point = new RollbackPoint(current, newVersion, copy, null, now);
            Save(point, dir);
            LogService.Info($"App updates: kept Olympus {current} for a roll back ({BackupService.FormatSize(point.PackageBytes)})");
            return point;
        }
        catch (Exception e)
        {
            LogService.Error("App updates: could not keep the installed version for a roll back", e);
            return null;
        }
    }

    /// <summary>
    /// Just before <paramref name="newVersion"/> installs: a snapshot of the open practice's database, recorded on the kept point.
    /// Null when there is no point for that version or no snapshot could be taken; never throws.
    /// </summary>
    /// <param name="snapshot">Writes the database snapshot to the given path, true when it did (default: <see cref="TakeSnapshot"/>).</param>
    public static RollbackPoint? KeepSnapshot(string newVersion, DateTime now, string? folder = null, string? dataFolder = null,
        Func<string, bool>? snapshot = null)
    {
        try
        {
            var dir = folder ?? Folder;
            if (Read(dir) is not { Pending: false } point || point.UpdatedTo != newVersion) return null;
            var practice = dataFolder ?? GlobalConfig.appFolder;
            var target = Path.Combine(SnapshotFolder(practice), DatabaseFileName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Delete(target);
            File.Delete(target + "-wal");
            if (!(snapshot ?? TakeSnapshot)(target)) return null;
            var taken = point with { DatabaseFile = target, DataFolder = practice, SnapshotAt = now };
            Save(taken, dir);
            LogService.Info($"App updates: database snapshot taken before Olympus {newVersion} installs");
            return taken;
        }
        catch (Exception e)
        {
            LogService.Error("App updates: the database snapshot before the update failed", e);
            return null;
        }
    }

    /// <summary>
    /// The kept version, or null: none, its package gone, or stale (its version is the installed one and no roll back is pending,
    /// as after an update that did not install).
    /// </summary>
    public static RollbackPoint? Load(string? installedVersion, string? folder = null)
    {
        var point = Read(folder ?? Folder);
        if (point is null || !File.Exists(point.PackageFile)) return null;
        return !point.Pending && point.PreviousVersion == installedVersion ? null : point;
    }

    /// <summary>
    /// Starts the roll back to the kept version: reads it from the folder, downloads it (a local copy), skips the newer version
    /// (<paramref name="skip"/>), marks the point pending (with <paramref name="restoreDatabase"/> when the snapshot belongs to the
    /// open practice) and hands the version to <paramref name="updater"/>, which installs it when Olympus restarts. The database is
    /// not touched here: the older version's first start restores it (<see cref="FinishAtStart"/>). Returns null on success, else
    /// the message to show; nothing changes on a failure.
    /// </summary>
    public static async Task<string?> RollBackAsync(IAppUpdateBackend backend, AppUpdater updater, bool restoreDatabase,
        Action<string> skip, string? folder = null, string? dataFolder = null, CancellationToken cancel = default)
    {
        var dir = folder ?? Folder;
        if (Load(backend.InstalledVersion, dir) is not { Pending: false } point) return "No previous version is kept on this computer.";
        try
        {
            var offer = await backend.CheckFolderAsync(dir, cancel).ConfigureAwait(false);
            if (offer is null || offer.Version != point.PreviousVersion)
                return $"Olympus {point.PreviousVersion} could not be read from the kept files.";
            await backend.DownloadAsync(offer, null, cancel).ConfigureAwait(false);
            Save(point with { Pending = true, RestoreDatabase = restoreDatabase && point.CanRestoreIn(dataFolder ?? GlobalConfig.appFolder) }, dir);
            skip(backend.InstalledVersion ?? point.UpdatedTo);
            updater.RollBackTo(offer);
            return null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogService.Error($"App updates: the roll back to Olympus {point.PreviousVersion} failed", e);
            return $"The roll back did not work: {e.Message}";
        }
    }

    /// <summary>
    /// At start, before the database opens: finishes a pending roll back. Running the older version: restores the snapshot when
    /// asked (and it belongs to the open practice), then forgets the point. Still on the newer version (the restart did not finish):
    /// the point can be used again and the newer version is no longer skipped. Never throws; the message for the log, or null.
    /// </summary>
    /// <param name="restore">Puts the snapshot in place of the closed database (default: <see cref="RestoreBeforeOpen"/>).</param>
    public static string? FinishAtStart(string? installedVersion, AppUpdateSettings settings, DateTime now, string? folder = null,
        string? dataFolder = null, Action<string, DateTime>? restore = null, Func<AppUpdateSettings, bool>? saveSettings = null)
    {
        var dir = folder ?? Folder;
        try
        {
            if (installedVersion is null || Read(dir) is not { Pending: true } point) return null;
            if (installedVersion != point.PreviousVersion)
            {
                Save(point with { Pending = false, RestoreDatabase = false }, dir);
                if (settings.SkipVersion == installedVersion)
                {
                    settings.SkipVersion = null;
                    (saveSettings ?? (s => s.Save()))(settings);
                }

                return Log($"App updates: the roll back to Olympus {point.PreviousVersion} did not finish; Olympus {installedVersion} stays");
            }

            var restored = point.RestoreDatabase && point.CanRestoreIn(dataFolder ?? GlobalConfig.appFolder);
            if (restored) (restore ?? RestoreBeforeOpen)(point.DatabaseFile!, now);
            Directory.Delete(dir, recursive: true);
            return Log($"App updates: rolled back to Olympus {installedVersion}" + (restored ? "; the database from before the update is restored" : ""));
        }
        catch (Exception e)
        {
            LogService.Error("App updates: could not finish the roll back", e);
            return null;
        }
    }

    private static string Log(string message)
    {
        LogService.Info(message);
        return message;
    }

    /// <summary>
    /// Replaces the closed database with <paramref name="snapshot"/> (same computer, same key): the current one is copied to the
    /// Backups folder first as a before-restore safety copy. The schema step that follows brings it up to date.
    /// </summary>
    public static void RestoreBeforeOpen(string snapshot, DateTime now)
    {
        var database = GlobalConfig.currentDBPath;
        if (File.Exists(database))
        {
            Directory.CreateDirectory(BackupService.Folder);
            var safety = Path.Combine(BackupService.Folder,
                BackupService.BeforeRestorePrefix + now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".db");
            File.Copy(database, safety, overwrite: true);
            if (File.Exists(database + "-wal")) File.Copy(database + "-wal", safety + "-wal", overwrite: true);
        }

        File.Delete(database + "-wal");
        File.Delete(database + "-shm");
        File.Copy(snapshot, database, overwrite: true);
        if (File.Exists(snapshot + "-wal")) File.Copy(snapshot + "-wal", database + "-wal", overwrite: true);
    }

    private static RollbackPoint? Read(string dir)
    {
        var path = Path.Combine(dir, PointFileName);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<RollbackPoint>(File.ReadAllText(path), JsonOptions) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"App updates: could not read {path}", e);
            return null;
        }
    }

    private static void Save(RollbackPoint point, string dir) =>
        File.WriteAllText(Path.Combine(dir, PointFileName), JsonSerializer.Serialize(point, JsonOptions));

    /// <summary>The installer's full package of <paramref name="version"/> in <paramref name="packages"/> ("Olympus-2.90.1-full.nupkg",
    /// "Olympus-2.90.1-win-pilot-full.nupkg"), or null.</summary>
    internal static string? FindFullPackage(string packages, string version)
    {
        if (!Directory.Exists(packages)) return null;
        var pattern = new Regex($"-{Regex.Escape(version)}(-[A-Za-z0-9-]+)?-full\\.nupkg$", RegexOptions.IgnoreCase);
        return Directory.GetFiles(packages, "*-full.nupkg")
            .Where(f => pattern.IsMatch(Path.GetFileName(f)))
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
