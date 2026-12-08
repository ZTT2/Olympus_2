using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Services;

// Backups in the Backups folder share one assets ZIP while the photos and brand files do not change, so ten automatic
// backups no longer keep ten copies of every verification photo. A backup whose files match the newest earlier ZIP gets a
// small reference file (" assets.ref", holding that ZIP's file name) in place of a ZIP of its own; restore and the backup
// list follow the reference. A ZIP is deleted only when no backup is left that owns or references it.
public static partial class BackupService
{
    /// <summary>Suffix of the file that points a backup at another backup's assets ZIP in the same folder.</summary>
    public const string AssetsReferenceSuffix = " assets.ref";

    /// <summary>The entry at the root of an assets ZIP that lists its files (path, length, SHA-256); restore ignores it.</summary>
    internal const string ManifestEntry = "olympus-assets.manifest";

    /// <summary>The entry that marks an assets ZIP whose files are sealed with the asset key (D300).</summary>
    internal const string EncryptedEntry = "olympus-assets.encrypted";

    /// <summary>The reference file that goes with a backup file.</summary>
    public static string AssetsReferencePathFor(string backupPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(backupPath)) ?? "", Path.GetFileNameWithoutExtension(backupPath) + AssetsReferenceSuffix);

    /// <summary>
    /// The assets ZIP that holds a backup's files: its own ZIP when there is one, else the ZIP its reference names (only a
    /// file name in the same folder ending in <see cref="AssetsSuffix"/> is followed), else its own ZIP's path (which does not exist).
    /// </summary>
    public static string ResolveAssetsPath(string backupPath)
    {
        var own = AssetsPathFor(backupPath);
        if (File.Exists(own)) return own;
        if (ReferencedZipName(AssetsReferencePathFor(backupPath)) is { } name)
        {
            var shared = Path.Combine(Path.GetDirectoryName(own) ?? "", name);
            if (File.Exists(shared)) return shared;
        }

        return own;
    }

    /// <summary>The ZIP file name a reference file holds, or null when it is missing, unreadable or not a plain assets ZIP name.</summary>
    private static string? ReferencedZipName(string referencePath)
    {
        try
        {
            if (!File.Exists(referencePath)) return null;
            var name = File.ReadAllText(referencePath, Encoding.UTF8).Trim();
            return name.Length > 0 && Path.GetFileName(name) == name && name.EndsWith(AssetsSuffix, StringComparison.OrdinalIgnoreCase)
                ? name
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The included asset files under Assets (see <see cref="IncludedAssetFolders"/>), sorted by path.</summary>
    private static List<string> IncludedAssetFiles() => IncludedAssetFolders
        .Select(f => Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(f.Split('/')).ToArray()))
        .Where(Directory.Exists)
        .SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories))
        .Where(f => !Path.GetRelativePath(GlobalConfig.assetsRoot, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => part.StartsWith('_')))
        .OrderBy(f => f, StringComparer.Ordinal)
        .ToList();

    private static string ManifestLine(string entry, byte[] bytes) =>
        $"{entry}\t{bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)}\t{Convert.ToHexString(SHA256.HashData(bytes))}";

    /// <summary>The manifest of the current included files, as it would be written into a new ZIP.</summary>
    private static string CurrentManifest(IEnumerable<string> files) =>
        string.Join("\n", files.Select(f => ManifestLine(EntryName(f), File.ReadAllBytes(f))));

    private static string EntryName(string file) => Path.GetRelativePath(GlobalConfig.assetsRoot, file).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>The manifest inside an assets ZIP, or null for a ZIP without one (made before shared assets) or one that can't be read.</summary>
    private static string? ManifestOf(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            // A plain ZIP from before D300 is never shared by a new backup: its files would stay readable.
            if (zip.GetEntry(EncryptedEntry) is null || zip.GetEntry(ManifestEntry) is not { } entry) return null;
            if (AssetEncryption.Stored() is not { } keyring) return null;
            using var buffer = new MemoryStream();
            using (var stream = entry.Open()) stream.CopyTo(buffer);
            return Encoding.UTF8.GetString(AssetEncryption.Open(keyring, buffer.ToArray(), ManifestEntry));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The assets of a backup written into the Backups folder: a reference to the newest earlier backup's ZIP when that ZIP
    /// holds exactly the current files, else a new ZIP. Any other folder (a manual backup elsewhere) always gets a ZIP of its own.
    /// </summary>
    private static void WriteBackupAssets(string backupFull)
    {
        var own = AssetsPathFor(backupFull);
        var reference = AssetsReferencePathFor(backupFull);
        DeleteQuietly(reference);
        var inBackupsFolder = string.Equals(Path.GetDirectoryName(backupFull), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase);
        if (inBackupsFolder && SharedZipFor(backupFull) is { } shared)
        {
            WriteReference(reference, Path.GetFileName(shared));
            DeleteQuietly(own);
            return;
        }

        WriteAssets(own);
    }

    /// <summary>The newest earlier backup's ZIP in the Backups folder when its manifest matches the current files exactly.</summary>
    private static string? SharedZipFor(string backupFull)
    {
        var files = IncludedAssetFiles();
        if (files.Count == 0) return null;
        var previous = GetBackups()
            .Where(b => !string.Equals(b.Path, backupFull, StringComparison.OrdinalIgnoreCase))
            .Select(b => b.AssetsPath)
            .FirstOrDefault(File.Exists);
        if (previous is null || ManifestOf(previous) is not { } stored) return null;
        return stored == CurrentManifest(files) ? previous : null;
    }

    private static void WriteReference(string referencePath, string zipName)
    {
        var partial = PartialPathFor(referencePath);
        try
        {
            File.WriteAllText(partial, zipName, new UTF8Encoding(false));
            MoveIntoPlace(partial, referencePath);
        }
        finally
        {
            DeleteQuietly(partial);
        }
    }

    /// <summary>
    /// Deletes the assets ZIPs and reference files in the Backups folder that no backup owns or references any more
    /// (after pruning). A ZIP whose own backup was pruned stays while a newer backup still references it.
    /// </summary>
    private static void DeleteUnusedAssets()
    {
        if (!Directory.Exists(Folder)) return;
        var backups = GetBackups();
        var stems = new HashSet<string>(backups.Select(b => Path.GetFileNameWithoutExtension(b.Path)), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in backups)
        {
            used.Add(Path.GetFileName(AssetsPathFor(b.Path)));
            if (ReferencedZipName(AssetsReferencePathFor(b.Path)) is { } name) used.Add(name);
        }

        foreach (var reference in Directory.GetFiles(Folder, "*" + AssetsReferenceSuffix))
        {
            var stem = Path.GetFileName(reference)[..^AssetsReferenceSuffix.Length];
            if (!stems.Contains(stem)) DeleteQuietly(reference);
        }

        foreach (var zip in Directory.GetFiles(Folder, "*" + AssetsSuffix))
            if (!used.Contains(Path.GetFileName(zip))) DeleteQuietly(zip);
    }

    /// <summary>
    /// Seals the plain assets ZIPs (from before 2.53.1) in the Backups folder in place, so no readable copy of the
    /// verification photos stays beside the backups: each entry is sealed under its own name, the manifest under
    /// <see cref="ManifestEntry"/>, and the encrypted marker is added. The backup still restores the same files. Returns how
    /// many ZIPs were sealed; a ZIP that can't be read or written is left as it is and logged.
    /// </summary>
    internal static int SealPlainAssetZips()
    {
        if (!Directory.Exists(Folder)) return 0;
        AssetEncryption.Keyring? keyring = null;
        var sealedCount = 0;
        foreach (var zipPath in Directory.GetFiles(Folder, "*" + AssetsSuffix))
        {
            var partial = PartialPathFor(zipPath);
            try
            {
                using (var plain = ZipFile.OpenRead(zipPath))
                {
                    if (plain.GetEntry(EncryptedEntry) is not null) continue;
                    keyring ??= AssetEncryption.Current();
                    using var output = ZipFile.Open(partial, ZipArchiveMode.Create);
                    using (var marker = output.CreateEntry(EncryptedEntry, CompressionLevel.NoCompression).Open()) marker.Write("1"u8);
                    foreach (var entry in plain.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        using var buffer = new MemoryStream();
                        using (var stream = entry.Open()) stream.CopyTo(buffer);
                        var copy = output.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                        copy.LastWriteTime = entry.LastWriteTime;
                        using var target = copy.Open();
                        target.Write(AssetEncryption.Seal(keyring, buffer.ToArray(), entry.FullName));
                    }
                }

                MoveIntoPlace(partial, zipPath);
                sealedCount++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                                          or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
            {
                LogService.Warn($"Could not encrypt the plain assets ZIP {Path.GetFileName(zipPath)}", e);
            }
            finally
            {
                DeleteQuietly(partial);
            }
        }

        if (sealedCount > 0) LogService.Info($"Backups: {sealedCount} plain assets ZIP(s) from before 2.53.1 encrypted in place");
        return sealedCount;
    }
}
