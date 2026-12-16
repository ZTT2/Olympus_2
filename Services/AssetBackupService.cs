using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Services;

/// <summary>What one asset backup did. <see cref="Completed"/> is true only when every file is in the backup.</summary>
public sealed record AssetBackupResult(int Copied, int Skipped, long Bytes, IReadOnlyList<string> Errors, bool Completed);

/// <summary>
/// Incremental copy of the asset folder (glossary: asset backup) into <c>&lt;destination&gt;/Olympus Assets</c>: a file is
/// copied when its backup copy is missing or differs in size or modified time. Copies go to a <c>.partial</c> file first
/// and are renamed when complete. Nothing at the destination is ever deleted, so a file removed from the asset folder
/// stays in the backup. The half-saved series in <c>Images/.staging</c> and other writers' in-flight <c>.tmp</c> files are skipped. Files are copied on the thread
/// pool; each run is audited and logged. Database backups stay small: the database, the verification photos and the practice brand
/// (logo and letterhead) only (spec U4).
/// <para>Each copy is sealed with the asset key (D300, <see cref="AssetEncryption"/>) and named with
/// <see cref="AssetEncryption.EncryptedSuffix"/>, bound to its path; a plain copy an earlier version left at the destination is
/// removed once its sealed copy is in place, and one whose asset is gone is sealed in place (the only files a run removes
/// there). <see cref="RestoreAsync"/> opens them again.</para>
/// </summary>
public static class AssetBackupService
{
    public const string Entity = "AssetBackup";
    public const string DestinationFolderName = "Olympus Assets";
    public const string PartialSuffix = ".partial";

    /// <summary>
    /// The folder of the open practice in the chosen folder. Each practice but the first has its id in the name, so that two practices
    /// with one backup drive never write over each other's files; the first keeps the name it always had.
    /// </summary>
    public static string FolderName =>
        Practices.IsFirstOpen ? DestinationFolderName : $"{DestinationFolderName} {Practices.Open.Id}";

    /// <summary>The longest an asset backup may hold up closing Olympus; the rest is copied by the next run.</summary>
    public static readonly TimeSpan ExitBudget = TimeSpan.FromSeconds(60);

    private static string Unavailable(string destination) => $"The backup folder isn't available: {destination}";

    /// <summary>Backs up the asset folder to <paramref name="destination"/> (an existing folder, e.g. on a backup drive).</summary>
    public static async Task<AssetBackupResult> RunAsync(string destination, IProgress<(int Done, int Total)>? progress, CancellationToken ct,
        DateTime? now = null, bool systemTask = false)
    {
        if (!systemTask) ClientAccess.EnsureCanEdit();
        var result = await Task.Run(() => Copy(destination, progress, ct), CancellationToken.None);
        var at = now ?? DateTime.UtcNow;
        Record(result, at);
        if (result.Completed)
        {
            BackupService.Settings.LastAssetBackup = at;
            BackupService.SaveSettings();
        }
        var summary = Summary(result);
        if (result.Completed) LogService.Info($"Asset backup to {destination}: {summary}.");
        else LogService.Warn($"Asset backup to {destination} did not complete: {summary}. {string.Join(" | ", result.Errors.Take(10))}");
        return result;
    }

    /// <summary>
    /// The asset backup that follows an automatic database backup, when <see cref="BackupSettings.AssetBackupAfterAutomatic"/>
    /// is ticked and a folder is chosen; null otherwise.
    /// </summary>
    public static async Task<AssetBackupResult?> RunAfterAutomaticBackupAsync(CancellationToken ct, bool systemTask = false)
    {
        var s = BackupService.Settings;
        if (!s.AssetBackupAfterAutomatic || string.IsNullOrWhiteSpace(s.AssetBackupFolder)) return null;
        try
        {
            return await RunAsync(s.AssetBackupFolder, null, ct, systemTask: systemTask);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogService.Warn("Automatic asset backup failed.", e);
            return null;
        }
    }

    public static string Summary(AssetBackupResult r)
    {
        var c = CultureInfo.CurrentCulture;
        var text = $"{r.Copied.ToString(c)} copied, {r.Skipped.ToString(c)} unchanged, {BackupService.FormatSize(r.Bytes)}";
        return r.Completed ? text : $"{text}, not complete ({r.Errors.Count.ToString(c)} {r.Errors.Count.PluralWord("problem")})";
    }

    /// <summary>One audit entry per run (spec §8). The destination isn't recorded: it is in the log.</summary>
    private static void Record(AssetBackupResult r, DateTime at)
    {
        try
        {
            using var c = Db.Open();
            using var tx = Db.BeginWrite(c);
            AuditTrail.Record(tx, Entity, "Run", AuditTrail.Created, null, null, Summary(r), at);
            tx.Commit();
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not audit the asset backup run.", e);
        }
    }

    internal static string InsideAssets(string destination) =>
        $"The backup folder can't be in the asset folder: {destination}";

    /// <summary>True when one folder is the other or is inside it (paths compared in full, ignoring case).</summary>
    internal static bool Overlaps(string backupRoot, string? assetsRoot)
    {
        if (string.IsNullOrWhiteSpace(assetsRoot)) return false;
        static string Folder(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)) + Path.DirectorySeparatorChar;
        var a = Folder(backupRoot);
        var b = Folder(assetsRoot);
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsStaging(string relative) =>
        relative.Replace('\\', '/').StartsWith("Images/.staging/", StringComparison.OrdinalIgnoreCase);

    /// <summary>A <c>.tmp</c> file is another writer's half-written file (<see cref="ContentImageStore"/> moves it into place).</summary>
    private static bool IsInFlightTemp(string relative) =>
        relative.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);

    private static AssetBackupResult Copy(string destination, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        var errors = new List<string>();
        string root;
        try
        {
            // The chosen folder must exist (a backup drive that isn't plugged in must not be recreated on this disk).
            if (string.IsNullOrWhiteSpace(destination) || !Directory.Exists(destination))
                return new AssetBackupResult(0, 0, 0, new[] { Unavailable(destination) }, false);
            root = Path.GetFullPath(Path.Combine(destination, FolderName));
            // A backup inside the asset folder would copy itself again on every run (and a folder holding the
            // asset folder inside the backup would do the same); checked before anything is created.
            if (Overlaps(root, GlobalConfig.assetsRoot))
                return new AssetBackupResult(0, 0, 0, new[] { InsideAssets(destination) }, false);
            Directory.CreateDirectory(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new AssetBackupResult(0, 0, 0, new[] { Unavailable(destination) }, false);
        }

        AssetEncryption.Keyring keyring;
        try
        {
            keyring = AssetEncryption.Current();
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            return new AssetBackupResult(0, 0, 0, new[] { "The asset key could not be read from the database: " + e.Message }, false);
        }

        var source = GlobalConfig.assetsRoot;
        var files = Directory.Exists(source)
            ? Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                .Select(f => (Full: f, Relative: Path.GetRelativePath(source, f)))
                .Where(f => !IsStaging(f.Relative) && !IsInFlightTemp(f.Relative))
                .ToList()
            : new List<(string Full, string Relative)>();
        int copied = 0, skipped = 0, done = 0;
        long bytes = 0;
        var cancelled = false;
        progress?.Report((0, files.Count));
        foreach (var (full, relative) in files)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                errors.Add("Cancelled before every file was copied.");
                break;
            }
            var plainTarget = Path.Combine(root, relative);
            var target = plainTarget + AssetEncryption.EncryptedSuffix;
            string? partial = null;
            try
            {
                var info = new FileInfo(full);
                var existing = new FileInfo(target);
                if (existing.Exists && existing.Length == info.Length + AssetEncryption.Overhead
                    && Math.Abs((existing.LastWriteTimeUtc - info.LastWriteTimeUtc).TotalSeconds) < 2
                    && !IsFirstFormFile(target))
                {
                    skipped++;
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    partial = target + PartialSuffix;
                    File.WriteAllBytes(partial, AssetEncryption.Seal(keyring, File.ReadAllBytes(full), AssetEncryption.PathContext(relative)));
                    File.SetLastWriteTimeUtc(partial, info.LastWriteTimeUtc);
                    File.Move(partial, target, overwrite: true);
                    partial = null;
                    copied++;
                    bytes += info.Length;
                }

                // A plain copy from before D300: its sealed copy is in place now, so the readable one goes.
                if (File.Exists(plainTarget)) File.Delete(plainTarget);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{relative}: {e.Message}");
            }
            finally
            {
                // Only our own unfinished copy is removed; nothing else at the destination is touched.
                if (partial is not null) Cleanup.TryDeleteFile(partial, log: false);
            }
            progress?.Report((++done, files.Count));
        }

        if (!cancelled) SealLeftovers(root, keyring, errors);
        return new AssetBackupResult(copied, skipped, bytes, errors, !cancelled && errors.Count == 0);
    }

    /// <summary>True when the sealed copy at <paramref name="path"/> is in the 2.53.1 form (not bound to its path): sealed again.</summary>
    private static bool IsFirstFormFile(string path)
    {
        Span<byte> head = stackalloc byte[5];
        using var stream = File.OpenRead(path);
        return stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && AssetEncryption.IsFirstForm(head);
    }

    /// <summary>
    /// The plain copies an earlier version left whose asset is gone from the asset folder (the backup keeps removed files):
    /// each is sealed in place, under its own path, and the readable copy removed, so no plain file stays at the destination.
    /// </summary>
    private static void SealLeftovers(string root, AssetEncryption.Keyring keyring, List<string> errors)
    {
        var plain = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(AssetEncryption.EncryptedSuffix, StringComparison.OrdinalIgnoreCase)
                        && !f.EndsWith(PartialSuffix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var file in plain)
        {
            var relative = Path.GetRelativePath(root, file);
            var target = file + AssetEncryption.EncryptedSuffix;
            var partial = target + PartialSuffix;
            try
            {
                if (!File.Exists(target))
                {
                    File.WriteAllBytes(partial, AssetEncryption.Seal(keyring, File.ReadAllBytes(file), AssetEncryption.PathContext(relative)));
                    File.SetLastWriteTimeUtc(partial, File.GetLastWriteTimeUtc(file));
                    File.Move(partial, target);
                }

                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add($"{relative}: {e.Message}");
            }
            finally
            {
                Cleanup.TryDeleteFile(partial, log: false);
            }
        }
    }


    /// <summary>
    /// Copies an asset backup back into the asset folder (D300): each sealed copy under
    /// <c>&lt;destination&gt;/Olympus Assets</c> is opened with this database's asset keys and written where it came from,
    /// replacing a same-named file; nothing is deleted. Plain copies are restored only from a backup with no sealed copy
    /// at all (one made before 2.53.1); beside sealed copies a plain file is reported and skipped. Administrators
    /// only. On another computer, restore the old installation's database backup first (with its recovery key): the asset
    /// keys travel in the database.
    /// </summary>
    public static async Task<AssetBackupResult> RestoreAsync(string destination, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can restore the asset backup.");
        var result = await Task.Run(() => RestoreCore(destination, progress, ct), CancellationToken.None);
        var summary = $"{result.Copied.ToString(CultureInfo.InvariantCulture)} restored, {result.Errors.Count.ToString(CultureInfo.InvariantCulture)} problems";
        if (result.Completed) LogService.Info($"Asset backup restored from {destination}: {summary}.");
        else LogService.Warn($"Asset backup restore from {destination} did not complete: {summary}. {string.Join(" | ", result.Errors.Take(10))}");
        return result;
    }

    /// <summary>
    /// The folder to restore from: the open practice's own in <paramref name="chosen"/>, or <paramref name="chosen"/> itself when it is an
    /// asset backup folder (a practice that had another id on its old computer). Another practice's folder is never taken by itself.
    /// </summary>
    internal static string? RestoreFolder(string? chosen)
    {
        if (string.IsNullOrWhiteSpace(chosen)) return null;
        var own = Path.Combine(chosen, FolderName);
        if (Directory.Exists(own)) return own;
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(chosen)).StartsWith(DestinationFolderName, StringComparison.OrdinalIgnoreCase) && Directory.Exists(chosen)
            ? chosen
            : null;
    }

    private static string NoBackupIn(string chosen) =>
        Directory.Exists(chosen) && Directory.EnumerateDirectories(chosen, DestinationFolderName + "*").Any()
            ? $"This folder holds the asset backup of another practice: {chosen}. To restore that one here, choose its \"{DestinationFolderName} …\" folder itself."
            : Unavailable(chosen);

    private static AssetBackupResult RestoreCore(string destination, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        var root = RestoreFolder(destination);
        if (root is null) return new AssetBackupResult(0, 0, 0, new[] { NoBackupIn(destination ?? "") }, false);
        var keyring = AssetEncryption.Stored();
        var assets = Path.GetFullPath(GlobalConfig.assetsRoot);
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(PartialSuffix, StringComparison.OrdinalIgnoreCase)).ToList();
        var plainBackup = !files.Any(f => f.EndsWith(AssetEncryption.EncryptedSuffix, StringComparison.OrdinalIgnoreCase));
        var errors = new List<string>();
        int restored = 0, done = 0;
        long bytes = 0;
        progress?.Report((0, files.Count));
        foreach (var file in files)
        {
            if (ct.IsCancellationRequested)
            {
                errors.Add("Cancelled before every file was restored.");
                break;
            }
            var relative = Path.GetRelativePath(root, file);
            var sealedCopy = relative.EndsWith(AssetEncryption.EncryptedSuffix, StringComparison.OrdinalIgnoreCase);
            if (sealedCopy) relative = relative[..^AssetEncryption.EncryptedSuffix.Length];
            // A plain copy whose sealed copy is here too: the sealed one wins.
            else if (File.Exists(file + AssetEncryption.EncryptedSuffix)) { progress?.Report((++done, files.Count)); continue; }
            // A plain file in a backup that holds sealed copies was not written by Olympus 2.53.1 or later, which seals every
            // file it leaves there: it is not trusted. Only a backup with no sealed copy at all (from before 2.53.1) restores plain.
            else if (!plainBackup)
            {
                errors.Add($"{relative}: not encrypted, so not restored (this backup's own copies are all encrypted).");
                progress?.Report((++done, files.Count));
                continue;
            }
            var target = Path.GetFullPath(Path.Combine(assets, relative));
            try
            {
                if (!target.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    progress?.Report((++done, files.Count));
                    continue;
                }
                var data = File.ReadAllBytes(file);
                if (sealedCopy)
                    data = AssetEncryption.Open(keyring ?? throw new InvalidDataException("This database holds no asset key."), data,
                        AssetEncryption.PathContext(relative));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var partial = target + PartialSuffix;
                File.WriteAllBytes(partial, data);
                File.SetLastWriteTimeUtc(partial, File.GetLastWriteTimeUtc(file));
                File.Move(partial, target, overwrite: true);
                restored++;
                bytes += data.Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                errors.Add($"{relative}: {e.Message}");
            }
            progress?.Report((++done, files.Count));
        }

        return new AssetBackupResult(restored, 0, bytes, errors, errors.Count == 0);
    }
}
