using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Services;

/// <summary>Automatic backup settings, stored as backup-settings.json in the data folder.</summary>
public sealed class BackupSettings
{
    /// <summary>Back up at start-up when the last automatic backup is older than <see cref="IntervalHours"/>.</summary>
    public bool AutomaticBackups { get; set; } = true;

    /// <summary>Also back up when Olympus closes, if the database changed since the last automatic backup.</summary>
    public bool BackupOnExit { get; set; } = true;

    public int IntervalHours { get; set; } = 24;

    /// <summary>How many automatic backups to keep (older ones are deleted).</summary>
    public int KeepCount { get; set; } = 10;

    /// <summary>Where the asset backup copies the asset folder (glossary: asset backup); none chosen by default.</summary>
    public string? AssetBackupFolder { get; set; }

    /// <summary>Run the asset backup after each automatic database backup.</summary>
    public bool AssetBackupAfterAutomatic { get; set; }

    /// <summary>When the last asset backup completed (UTC); a run that didn't finish leaves it unchanged.</summary>
    public DateTime? LastAssetBackup { get; set; }
}

/// <summary>A backup file in the Backups folder.</summary>
/// <param name="Created">When it was made: the date and time in its name. A copy from another drive or a cloud folder can get a new write
/// time, so that one counts only for a name without a date (<see cref="IsFileDate"/>).</param>
public sealed partial record BackupInfo(string Path, DateTime Created, long Size)
{
    /// <summary>The file's write time on this computer.</summary>
    public DateTime Written { get; init; } = Created;

    /// <summary>The name holds no date, so <see cref="Created"/> is the file's write time.</summary>
    public bool IsFileDate { get; init; }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<!\d)\d{4}-\d{2}-\d{2} \d{6}(?!\d)")]
    private static partial System.Text.RegularExpressions.Regex DateInName();

    /// <summary>The date and time in a backup's name, or null. The file itself is not read.</summary>
    public static DateTime? DateOf(string fileName) =>
        // The last one: the name of a before-upgrade backup also has the name of the database in it.
        DateTime.TryParseExact(DateInName().Matches(fileName).LastOrDefault()?.Value, "yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var named)
            ? named
            : null;

    /// <summary>The backup in <paramref name="file"/>.</summary>
    public static BackupInfo Of(FileInfo file)
    {
        var written = file.LastWriteTime;
        if (DateOf(file.Name) is not { } named)
            return new BackupInfo(file.FullName, written, file.Length) { IsFileDate = true };
        // The name has no parts of a second. The write time has them, when it is the same second.
        var same = written >= named && written - named < TimeSpan.FromSeconds(1);
        return new BackupInfo(file.FullName, same ? written : named, file.Length) { Written = written };
    }

    /// <summary>The earlier of the two times: what is surely in this backup. An automatic backup is made too often rather than too late.</summary>
    internal DateTime CoversUntil => Written < Created ? Written : Created;

    public string FileName => System.IO.Path.GetFileName(Path);
    public bool IsAutomatic => FileName.StartsWith(BackupService.AutomaticPrefix, StringComparison.OrdinalIgnoreCase);
    public bool IsBeforeRestore => FileName.StartsWith(BackupService.BeforeRestorePrefix, StringComparison.OrdinalIgnoreCase);
    public bool IsBeforeUpgrade => FileName.StartsWith(BackupService.BeforeUpgradePrefix, StringComparison.OrdinalIgnoreCase);
    public bool IsBeforeJoining => FileName.StartsWith(BackupService.BeforeJoiningPrefix, StringComparison.OrdinalIgnoreCase);
    public string Kind => IsAutomatic ? "Automatic" : IsBeforeRestore ? "Before restore" : IsBeforeUpgrade ? "Before upgrade"
        : IsBeforeJoining ? "Before joining" : "Manual";
    public string CreatedDisplay => Created.ToString("g", CultureInfo.CurrentCulture) + (IsFileDate ? " (file date)" : "");
    public string SizeDisplay => BackupService.FormatSize(Size);

    /// <summary>The ZIP of asset files (verification photos) this backup restores: its own beside it, or the earlier one it shares.</summary>
    public string AssetsPath => BackupService.ResolveAssetsPath(Path);

    public bool HasAssets => File.Exists(AssetsPath);

    /// <summary>The administrator's notes about this backup (ADM.04, ADM.07): keep forever, label, last Verify.</summary>
    public BackupNote Note { get; init; } = new();

    public bool IsPinned => Note.Pinned;
    public string? Label => Note.Label;
    public bool HasLabel => Note.Label is not null;
    public bool IsVerified => Note.VerifiedAt is not null && Note.VerifiedOk;
    public bool VerifyFailed => Note.VerifiedAt is not null && !Note.VerifiedOk;
    public bool IsUnchecked => Note.VerifiedAt is null;

    /// <summary>"Verified today" / "Verify failed 1 Dec 2026" / "Not checked".</summary>
    public string VerifiedText => BackupNotes.VerifiedText(Note, DateTime.Today);

    /// <summary>The counts (or the problem) the last Verify found, for the row's tooltip.</summary>
    public string VerifiedTip => Note.VerifiedMessage ?? "Verify opens the backup read-only, runs the integrity check and counts the main tables.";
}

/// <summary>The result of checking a backup file before restoring it.</summary>
/// <param name="NeedsRecoveryKey">The file is encrypted with another installation's device key: <see cref="BackupService.Validate"/>
/// again with that installation's recovery key (D148).</param>
public sealed record BackupCheck(bool IsValid, string Message, bool NeedsRecoveryKey = false);

/// <summary>
/// Copies of the database in the data folder's Backups folder: automatic ones (at start-up when due and on exit
/// when the database changed, the newest <see cref="BackupSettings.KeepCount"/> kept), manual ones, and the
/// safety copy made before a restore. Copies use SQLite's online backup, so they are consistent while the
/// database is in use. A restore checks the file first and makes a safety copy of the current database.
/// </summary>
public static partial class BackupService
{
    public const string AutomaticPrefix = "Olympus auto ";
    public const string ManualPrefix = "Olympus backup ";
    public const string BeforeRestorePrefix = "Olympus before restore ";

    /// <summary>The copy taken before the test-suite upgrade; <see cref="Prune"/> never removes it.</summary>
    public const string BeforeUpgradePrefix = "Olympus before upgrade ";

    /// <summary>Safety copies made before a restore that are kept.</summary>
    public const int BeforeRestoreKeepCount = 5;

    private const string SettingsFileName = "backup-settings.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Tables every Olympus database has; a file without them isn't an Olympus database.</summary>
    private static readonly string[] RequiredTables = { "Sites", "Units", "Users" };

    public static string Folder => Path.Combine(GlobalConfig.appFolder, "Backups");
    private static string SettingsPath => Path.Combine(GlobalConfig.appFolder, SettingsFileName);

    public static BackupSettings Settings { get; private set; } = LoadSettings();

    /// <summary>
    /// Serialises the backups themselves: the scheduled one runs on the thread pool after the first frame
    /// (<see cref="StartupTasks.RunDeferred"/>) while the Admin › Backups page, a restore or the exit backup may start
    /// another. Re-entrant (<see cref="Restore"/> takes its safety copy inside it).
    /// </summary>
    private static readonly System.Threading.Lock BackupGate = new();

    /// <summary>Serialises writing backup-settings.json (the Admin page and the asset backup both save it).</summary>
    private static readonly System.Threading.Lock SettingsGate = new();

    /// <summary>Raised after a restore so the app can sign out (the accounts may have changed).</summary>
    public static event EventHandler? DatabaseRestored;

    /// <summary>
    /// Raised before a checked backup replaces the database, on the thread that called <see cref="Restore"/>, so background
    /// work stops first (simulation jobs cancel and wait). A handler refuses the restore by throwing
    /// <see cref="InvalidOperationException"/> with a sentence for the user; nothing has changed then.
    /// </summary>
    public static event EventHandler? DatabaseRestoring;

    // ------------------------------------------------------------------ settings

    public static BackupSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath) &&
                JsonSerializer.Deserialize<BackupSettings>(File.ReadAllText(SettingsPath)) is { } loaded)
                return Sanitize(loaded);
        }
        catch (Exception e)
        {
            LogService.Warn($"Using default backup settings ({SettingsFileName} unreadable)", e);
        }

        return new BackupSettings();
    }

    /// <summary>Re-reads backup-settings.json (used by tests and after editing the file by hand).</summary>
    public static void ReloadSettings() => Settings = LoadSettings();

    public static bool SaveSettings()
    {
        try
        {
            lock (SettingsGate)
            {
                Sanitize(Settings);
                Directory.CreateDirectory(GlobalConfig.appFolder);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, JsonOptions));
            }

            return true;
        }
        catch (Exception e)
        {
            LogService.Error($"Could not save {SettingsPath}", e);
            return false;
        }
    }

    private static BackupSettings Sanitize(BackupSettings s)
    {
        s.KeepCount = Math.Clamp(s.KeepCount, 1, 365);
        s.IntervalHours = Math.Clamp(s.IntervalHours, 1, 24 * 31);
        return s;
    }

    // ------------------------------------------------------------------ making backups

    /// <summary>
    /// Writes a consistent copy of the current database to <paramref name="path"/> (replacing it), and the asset files
    /// backups include (verification photos and the practice brand, <see cref="IncludedAssetFolders"/>) to a ZIP beside it (<see cref="AssetsPathFor"/>).
    /// The copy is written to a <c>.partial</c> file first and moved over the target only when complete, so a failed backup
    /// leaves the old file as it was. Runs inside the backup gate.
    /// </summary>
    /// <exception cref="InvalidOperationException">The target is the database Olympus is using, has a <c>-wal</c> or <c>-shm</c>
    /// file beside it, or is an existing file that is not a database (see <see cref="EnsureTargetCanBeReplaced"/>).</exception>
    public static void BackupTo(string path)
    {
        lock (BackupGate)
        {
            EnsureTargetCanBeReplaced(path);
            var full = Path.GetFullPath(path);
            if (Path.GetDirectoryName(full) is { } folder) Directory.CreateDirectory(folder);

            var partial = PartialPathFor(full);
            try
            {
                // Encrypted with the device key like the database itself (D148): the backup API copies pages between
                // two connections with the same key.
                using (var source = new SqliteConnection(GlobalConfig.ConnectionString))
                using (var target = new SqliteConnection(Db.ConnectionStringFor(partial, GlobalConfig.databaseKey, pooling: false)))
                {
                    source.Open();
                    target.Open();
                    source.BackupDatabase(target);
                }

                AfterPartialWrittenForTests?.Invoke(partial);
                MoveIntoPlace(partial, full);
            }
            finally
            {
                DeletePartial(partial);
            }

            try
            {
                WriteBackupAssets(full);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Never leave a new database next to the assets of an older backup.
                DeleteQuietly(AssetsPathFor(full));
                DeleteQuietly(AssetsReferencePathFor(full));
                LogService.Error($"The database was backed up to {Path.GetFileName(full)}, but its asset files (verification photos) could not be saved", e);
            }
        }
    }

    // ------------------------------------------------------------------ asset files

    /// <summary>Suffix of the ZIP of asset files written beside each backup ("Olympus backup … assets.zip").</summary>
    public const string AssetsSuffix = " assets.zip";

    /// <summary>
    /// Folders under Assets (portable, '/'-separated) that backups include: shielding verification photos
    /// (architecture.md §6.6, D27) and the practice brand (logo and letterhead). Files under any folder whose name
    /// starts with '_' are left out.
    /// </summary>
    public static IReadOnlyList<string> IncludedAssetFolders { get; } = new[] { VerificationPhotoStore.AssetSubfolder, PracticeBrandManager.AssetSubfolder };

    /// <summary>The assets ZIP that goes with a backup file.</summary>
    public static string AssetsPathFor(string backupPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(backupPath)) ?? "", Path.GetFileNameWithoutExtension(backupPath) + AssetsSuffix);

    /// <summary>
    /// Writes the included asset files to a ZIP (entries relative to Assets) with a manifest of them (<see cref="ManifestEntry"/>,
    /// hashed from the same bytes the ZIP holds); returns how many files. No files, no ZIP. Every entry and the manifest are
    /// sealed with the asset key (D300, <see cref="AssetEncryption"/>); <see cref="EncryptedEntry"/> marks the ZIP as sealed.
    /// </summary>
    public static int WriteAssets(string zipPath)
    {
        var files = IncludedAssetFiles();
        if (files.Count == 0)
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            return 0;
        }

        // Written beside the real ZIP and moved over it when complete, so a failure leaves the old ZIP untouched.
        var partial = PartialPathFor(zipPath);
        var keyring = AssetEncryption.Current();
        try
        {
            using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                using (var marker = zip.CreateEntry(EncryptedEntry, CompressionLevel.NoCompression).Open()) marker.Write("1"u8);
                var manifest = new List<string>(files.Count);
                foreach (var file in files)
                {
                    var name = EntryName(file);
                    var bytes = File.ReadAllBytes(file);
                    var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);   // sealed bytes don't compress
                    entry.LastWriteTime = File.GetLastWriteTime(file);
                    using (var stream = entry.Open()) stream.Write(AssetEncryption.Seal(keyring, bytes, name));
                    manifest.Add(ManifestLine(name, bytes));
                }

                using (var stream = zip.CreateEntry(ManifestEntry, CompressionLevel.NoCompression).Open())
                    stream.Write(AssetEncryption.Seal(keyring, new System.Text.UTF8Encoding(false).GetBytes(string.Join("\n", manifest)), ManifestEntry));
            }

            MoveIntoPlace(partial, zipPath);
        }
        finally
        {
            DeleteQuietly(partial);
        }

        return files.Count;
    }

    /// <summary>
    /// Copies a backup's asset files back into Assets (same-named files are replaced; nothing is deleted). Entries
    /// outside the included folders are ignored. Returns how many files were restored.
    /// </summary>
    public static int RestoreAssets(string zipPath)
    {
        ClientAccess.EnsureAdministrator(RestoreRefusal);
        return RestoreAssetsCore(zipPath);
    }

    /// <summary>The refusal for a restore by anyone but an administrator (the Admin page opens only for administrators).</summary>
    public const string RestoreRefusal = "Only an administrator can restore a backup.";

    // The restore's own call: Restore has already checked who is asking.
    private static int RestoreAssetsCore(string zipPath)
    {
        if (!File.Exists(zipPath)) return 0;
        var root = Path.GetFullPath(GlobalConfig.assetsRoot);
        var restored = 0;
        using var zip = ZipFile.OpenRead(zipPath);
        // A sealed ZIP (D300) opens with the restored database's asset keys; one from before 2.53.1 is plain.
        var keyring = zip.GetEntry(EncryptedEntry) is null ? null
            : AssetEncryption.Stored() ?? throw new InvalidDataException("The backup's asset files are encrypted, but the database holds no asset key.");
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name) || entry.FullName == EncryptedEntry || entry.FullName == ManifestEntry) continue;
            var relative = entry.FullName.Replace('\\', '/');
            if (!IncludedAssetFolders.Any(f => relative.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase))) continue;
            var target = Path.GetFullPath(Path.Combine(new[] { root }.Concat(relative.Split('/')).ToArray()));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (keyring is null) entry.ExtractToFile(target, overwrite: true);
            else
            {
                using var buffer = new MemoryStream();
                using (var stream = entry.Open()) stream.CopyTo(buffer);
                File.WriteAllBytes(target, AssetEncryption.Open(keyring, buffer.ToArray(), entry.FullName));
                File.SetLastWriteTime(target, entry.LastWriteTime.DateTime);
            }
            restored++;
        }

        return restored;
    }

    /// <summary>A new backup in the Backups folder named with the prefix and time; returns it.</summary>
    public static BackupInfo CreateBackup(string prefix, DateTime now)
    {
        lock (BackupGate)
        {
            Directory.CreateDirectory(Folder);
            var stem = prefix + now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture);
            var path = Path.Combine(Folder, stem + ".db");
            for (var i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"{stem} ({i}).db");
            BackupTo(path);
            File.SetLastWriteTime(path, now);
            var info = new FileInfo(path);
            LogService.Info($"Database backed up to {info.Name} ({FormatSize(info.Length)})");
            return new BackupInfo(path, now, info.Length);
        }
    }

    /// <summary>Every backup in the Backups folder, newest first (<see cref="BackupInfo.Created"/>).</summary>
    public static List<BackupInfo> GetBackups()
    {
        if (!Directory.Exists(Folder)) return new List<BackupInfo>();
        var backups = new List<BackupInfo>();
        var notes = BackupNotes.Read(Folder);
        foreach (var file in Directory.GetFiles(Folder, "*.db"))
        {
            try
            {
                var info = new FileInfo(file);
                backups.Add(BackupInfo.Of(info) with
                {
                    Note = notes.TryGetValue(info.Name, out var note) ? note : new BackupNote()
                });
            }
            catch (IOException)
            {
                // The file went away (or is locked) while listing: leave it out rather than fail the whole list.
            }
        }

        return NewestFirst(backups);
    }

    // Two of the same time: the write time, then the longer name (a second backup in one second ends in "(2)").
    internal static List<BackupInfo> NewestFirst(IEnumerable<BackupInfo> backups) =>
        backups.OrderByDescending(b => b.Created).ThenByDescending(b => b.Written).ThenByDescending(b => b.FileName.Length).ToList();

    /// <summary>Until when the automatic backups surely hold the work; null without one.</summary>
    private static DateTime? CoveredUntil() => GetBackups().Where(b => b.IsAutomatic).Max(b => (DateTime?)b.CoversUntil);

    /// <summary>True when automatic backups are on and the last one is older than the interval (or there is none).</summary>
    public static bool IsDue(DateTime now) =>
        Settings.AutomaticBackups &&
        (CoveredUntil() is not { } last || now - last >= TimeSpan.FromHours(Settings.IntervalHours));

    /// <summary>At start-up: makes an automatic backup when one is due. Never throws.</summary>
    public static BackupInfo? RunScheduledBackup(DateTime now)
    {
        try
        {
            lock (BackupGate)
            {
                if (!HasDatabase() || !IsDue(now)) return null;
                var backup = CreateBackup(AutomaticPrefix, now);
                Prune();
                return backup;
            }
        }
        catch (Exception e)
        {
            LogService.Error("Automatic backup failed", e);
            return null;
        }
    }

    /// <summary>
    /// When Olympus closes: makes an automatic backup if the database changed since the last one, so a day's
    /// work is never only in the live file. Never throws.
    /// </summary>
    public static BackupInfo? RunExitBackup(DateTime now)
    {
        try
        {
            // Waits for a scheduled backup that is still running, then decides against the copy it made.
            lock (BackupGate)
            {
                if (!Settings.AutomaticBackups || !Settings.BackupOnExit || !HasDatabase()) return null;
                var changed = LastChanged(GlobalConfig.currentDBPath);
                if (CoveredUntil() is { } last && changed <= last) return null;
                var backup = CreateBackup(AutomaticPrefix, now);
                Prune();
                return backup;
            }
        }
        catch (Exception e)
        {
            LogService.Error("Backup on exit failed", e);
            return null;
        }
    }

    /// <summary>
    /// When the database at <paramref name="dbPath"/> last changed: the later of its file's and its write-ahead log's (<c>-wal</c>)
    /// last-write times. In WAL mode a commit goes to the <c>-wal</c> file and reaches the main file only at a checkpoint, so the main
    /// file's time alone can be hours old and the exit backup missed the day's work. A read leaves both times alone; no <c>-wal</c>
    /// file (checkpointed, or not WAL) means the main file's time.
    /// </summary>
    internal static DateTime LastChanged(string dbPath)
    {
        var changed = File.GetLastWriteTime(dbPath);
        var wal = dbPath + "-wal";
        if (!File.Exists(wal)) return changed;
        var walChanged = File.GetLastWriteTime(wal);
        return walChanged > changed ? walChanged : changed;
    }

    private static bool HasDatabase()
    {
        var file = new FileInfo(GlobalConfig.currentDBPath);
        return file.Exists && file.Length > 0;
    }

    /// <summary>Deletes automatic backups beyond the keep count and old safety copies; returns how many were removed.</summary>
    public static int Prune()
    {
        lock (BackupGate) return PruneLocked();
    }

    // Beyond the number kept by the date in the name and by the write time too. The write time can be wrong after a copy, and the name after
    // a journey to another time zone; a backup that one of the two calls new stays until newer ones have taken its place in both.
    private static IEnumerable<BackupInfo> TooOld(IEnumerable<BackupInfo> newestFirst, int keep)
    {
        var all = newestFirst.ToList();
        var newlyWritten = all.OrderByDescending(b => b.Written).Take(keep).ToHashSet();
        return all.Skip(keep).Where(b => !newlyWritten.Contains(b));
    }

    private static int PruneLocked()
    {
        DeleteStalePartials();
        // ADM.04: a backup kept forever is never removed and does not count towards the number kept.
        // The backups from before a person started empty in place of a lost database stay too: only a person deletes them.
        var startedEmpty = DatabaseEncryption.StartedEmptyAt;
        var backups = GetBackups().Where(b => !b.IsPinned && !(b.CoversUntil < startedEmpty)).ToList();
        var remove = TooOld(backups.Where(b => b.IsAutomatic), Settings.KeepCount)
            .Concat(TooOld(backups.Where(b => b.IsBeforeRestore), BeforeRestoreKeepCount))
            .ToList();
        var removed = 0;
        foreach (var backup in remove)
        {
            try
            {
                File.Delete(backup.Path);
                removed++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"Could not delete old backup {backup.FileName}: {e.Message}");
            }
        }

        // A shared ZIP whose own backup went stays while a newer backup still references it.
        DeleteUnusedAssets();
        SealPlainAssetZips();
        return removed;
    }

    // ------------------------------------------------------------------ checking and restoring

    /// <summary>
    /// Checks that a file is a readable, undamaged Olympus database: SQLite's integrity check passes and the
    /// core tables are there. The message says what it holds (or what is wrong). A plain file (a backup from before
    /// Stage 1d) is read as it is; an encrypted one with <paramref name="backupKey"/> when given, else with this
    /// computer's device key. An encrypted file the key does not open is reported with <see cref="BackupCheck.NeedsRecoveryKey"/>.
    /// </summary>
    public static BackupCheck Validate(string path, DatabaseKey? backupKey = null)
    {
        if (!File.Exists(path)) return new BackupCheck(false, "The file doesn't exist.");
        if (new FileInfo(path).Length == 0) return new BackupCheck(false, "The file is empty.");
        var key = KeyFor(path, backupKey);
        if (!DatabaseEncryption.IsPlainFile(path) && !DatabaseEncryption.CanOpen(path, key))
            return backupKey is null
                ? new BackupCheck(false, "This backup is encrypted with another computer's key. Enter that computer's recovery key to open it.", NeedsRecoveryKey: true)
                : new BackupCheck(false, "That recovery key doesn't open this backup. Check it, or use the recovery key of the computer that made the backup.", NeedsRecoveryKey: true);
        try
        {
            using var connection = Db.Open(Db.ConnectionStringFor(path, key, readOnly: true, pooling: false));

            var integrity = Db.Query(connection, "PRAGMA integrity_check", r => r.Str(0) ?? string.Empty);
            if (integrity is not ["ok"])
                return new BackupCheck(false, "The database is damaged: " + string.Join("; ", integrity.Take(3)));

            var tables = Db.Query(connection, "SELECT name FROM sqlite_master WHERE type = 'table'", r => r.Str(0) ?? string.Empty)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = RequiredTables.Where(t => !tables.Contains(t)).ToList();
            if (missing.Count > 0)
                return new BackupCheck(false, $"This isn't an Olympus database (no {string.Join(", ", missing)} table).");

            long Count(string table) => tables.Contains(table) ? Db.ScalarLong(connection, $"SELECT COUNT(*) FROM {table}") : 0;
            var c = CultureInfo.CurrentCulture;
            return new BackupCheck(true,
                $"{Count("Sites").ToString(c)} sites, {Count("Units").ToString(c)} units, " +
                $"{Count("TestSessions").ToString(c)} test sessions, {Count("Users").ToString(c)} accounts");
        }
        catch (SqliteException e)
        {
            return new BackupCheck(false, $"This isn't a readable database: {e.Message}");
        }
    }

    /// <summary>
    /// Replaces the current database with the backup: checks it, saves a safety copy of the current database
    /// (returned), copies the backup in, then upgrades it to this version's schema. A backup from before the
    /// test-suite upgrade is seeded again; the safety copy protects it, so no before-upgrade backup is taken, and
    /// a seed failure doesn't stop the restore. Raises <see cref="DatabaseRestoring"/> before and <see cref="DatabaseRestored"/> after.
    /// Simulated studies the backup holds as Running become Interrupted.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file is not a valid backup, is the current database, or a
    /// <see cref="DatabaseRestoring"/> handler refused (a simulation is still stopping).</exception>
    public static BackupInfo Restore(string path, DateTime now, DatabaseKey? backupKey = null)
    {
        ClientAccess.EnsureAdministrator(RestoreRefusal);
        var safety = RestoreChecked(path, now, backupKey, by: null);
        DatabaseEncryption.NoteRestored(now);
        return safety;
    }

    /// <param name="by">Who the audit entry names; null for the signed-in account.</param>
    private static BackupInfo RestoreChecked(string path, DateTime now, DatabaseKey? backupKey, string? by)
    {
        var check = Validate(path, backupKey);
        if (!check.IsValid) throw new InvalidOperationException(check.Message);
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(GlobalConfig.currentDBPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("That is the database Olympus is using now.");

        // Background work that writes to the database stops before it is replaced (outside the gate: it may wait).
        DatabaseRestoring?.Invoke(null, EventArgs.Empty);

        // No backup may read the database while it is being replaced.
        BackupInfo safety;
        lock (BackupGate) safety = RestoreLocked(path, now, KeyFor(path, backupKey), by);

        // Raised after leaving the gate, so a handler that starts a backup is not holding it.
        DatabaseRestored?.Invoke(null, EventArgs.Empty);
        return safety;
    }

    /// <summary>Runs <paramref name="action"/> while no backup or restore is running (they take the same gate).</summary>
    internal static void Serialised(Action action)
    {
        lock (BackupGate) action();
    }

    /// <param name="note">What the audit entry adds about the reason.</param>
    private static BackupInfo RestoreLocked(string path, DateTime now, DatabaseKey? sourceKey, string? by, string? note = null)
    {
        var safety = CreateBackup(BeforeRestorePrefix, now);
        // The asset keys of the database being replaced stay usable after the restore (D300).
        var assetKeys = AssetEncryption.Stored();

        // The SQLite backup API copies between encrypted databases (re-encrypting another computer's backup with this
        // computer's key) but refuses a plain source: a plain backup is encrypted into a temporary copy first (D148).
        var source = path;
        string? encrypted = null;
        if (sourceKey is null)
        {
            // A .partial name: the backup pruning sweeps it (and its -wal/-shm) if a crash leaves this plain-then-encrypted copy.
            encrypted = PartialPathFor(Path.Combine(Folder, "restore.db"));
            DatabaseEncryption.EncryptCopy(path, null, encrypted, GlobalConfig.databaseKey ?? throw new InvalidOperationException("The database is locked."));
            source = encrypted;
            sourceKey = GlobalConfig.databaseKey;
        }

        try
        {
            // Pooled connections would keep the old pages cached; close them before and after the copy.
            SqliteConnection.ClearAllPools();
            using (var from = new SqliteConnection(Db.ConnectionStringFor(source, sourceKey, readOnly: true, pooling: false)))
            using (var target = new SqliteConnection(Db.ConnectionStringFor(GlobalConfig.currentDBPath, GlobalConfig.databaseKey, pooling: false)))
            {
                from.Open();
                target.Open();
                from.BackupDatabase(target);
            }

            SqliteConnection.ClearAllPools();
        }
        finally
        {
            if (encrypted is not null) DeletePartial(encrypted);
        }

        try
        {
            AssetEncryption.KeepKeys(assetKeys);
        }
        catch (SqliteException e)
        {
            LogService.Error("Could not keep the asset keys across the restore", e);
        }

        // The photos saved with the backup (older backups have none).
        try
        {
            var assets = RestoreAssetsCore(ResolveAssetsPath(path));
            if (assets > 0) LogService.Info($"Restored {assets.ToString(CultureInfo.InvariantCulture)} asset files with the backup");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            LogService.Error("Could not restore the backup's asset files", e);
        }

        // The answer about the old database no longer applies; if the seed below fails, the restored one is pending.
        Models.Testing.Suites.SuiteSeeder.ResetState();
        Models.Testing.Suites.SuiteSeeder.PrepareStartup(desktopLifetime: false, now);

        // An older backup may be missing tables and columns added since: bring it up to date.
        DatabaseSchema.EnsureCreated();

        // A backup taken while a simulation ran holds its study as Running, but no job runs it here (they stopped before
        // the copy): it becomes Interrupted, as at start-up, so it can be acquired again.
        var interrupted = Models.Simulation.SimulationManager.InterruptRunning();
        if (interrupted > 0)
            LogService.Info($"Restore: {interrupted.ToString(CultureInfo.InvariantCulture)} simulated studies left running in the backup were marked Interrupted");
        RecordRestore(path, by, note);
        Prune();

        // The restored file passed Validate, so a finding about the old database no longer applies.
        StartupTasks.IntegrityProblem = null;

        LogService.Info($"Database restored from {Path.GetFileName(path)} (previous database saved as {safety.FileName})");
        return safety;
    }

    /// <summary>
    /// The last steps of a restore in the place of a missing database (<see cref="DatabaseEncryption.RestoreMissing"/>), after the schema
    /// step: the photos that were saved with the backup, and the audit entry. The database itself is in place whatever happens here.
    /// </summary>
    internal static void FinishRestoreInPlace(string path, string? note = null)
    {
        lock (BackupGate)
        {
            try
            {
                RestoreAssetsCore(ResolveAssetsPath(path));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                LogService.Error("Could not restore the backup's asset files", e);
            }

            RecordRestore(path, note: note);
        }
    }

    /// <summary>The key a backup file is opened with: none for a plain file, else the given one or the device key.</summary>
    private static DatabaseKey? KeyFor(string path, DatabaseKey? backupKey) =>
        DatabaseEncryption.IsPlainFile(path) ? null : backupKey ?? GlobalConfig.databaseKey;

    /// <summary>The audit entity of a restore; the entity ID is <see cref="RestoreEntityId"/>.</summary>
    public const string RestoreEntity = "Backup";

    public const string RestoreEntityId = "Restore";

    /// <summary>
    /// Writes the restore into the restored database's own audit trail, as its newest row: action Restored, the backup's
    /// file name and when it was taken (UTC), by the signed-in administrator (WP-03d, M03-3). The restore has already
    /// happened, so a failure here is logged, not thrown.
    /// </summary>
    private static void RecordRestore(string path, string? by = null, string? note = null)
    {
        try
        {
            var backup = BackupInfo.Of(new FileInfo(path));
            var taken = backup.Created.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            AuditTrail.Record(transaction, RestoreEntity, RestoreEntityId, AuditTrail.Restored, null, null,
                $"{Path.GetFileName(path)}, {(backup.IsFileDate ? "file date" : "taken")} {taken} UTC{(note is null ? "" : ", " + note)}", user: by);
            transaction.Commit();
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            LogService.Error("Could not record the restore in the audit trail", e);
        }
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " KB",
        _ => (bytes / (1024.0 * 1024)).ToString("0.#", CultureInfo.CurrentCulture) + " MB"
    };
}
