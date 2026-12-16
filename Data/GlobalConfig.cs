using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;

namespace Olympus_2.Data;

/// <summary>
/// Application-wide paths and state.
///
/// Data folder per platform:
///   Windows : %APPDATA%\Olympus\Olympus2                    (unchanged from earlier builds)
///   macOS   : ~/Library/Application Support/Olympus/Olympus2
///   Linux   : $XDG_DATA_HOME/Olympus/Olympus2  (default ~/.local/share/Olympus/Olympus2)
/// Set the OLYMPUS_DATA_DIR environment variable to override the location on any platform.
/// </summary>
public static class GlobalConfig
{
    public static string appDataFolder = ResolveBaseDataFolder();
    public static string appFolder = ResolveAppFolder();

    /// <summary>The signed-in account; null while nobody is signed in.</summary>
    public static User? currentUser;

    public static string assetsRoot = Path.Combine(appFolder, "Assets");
    public static string assetPath_Sites = Path.Combine(assetsRoot, "Sites");
    public static string assetPath_Units = Path.Combine(assetsRoot, "Units");
    public static string assetPath_Personnel = Path.Combine(assetsRoot, "Personnel");
    public static string assetPath_Shielding = Path.Combine(assetsRoot, "Shielding");

    /// <summary>Publications, manuals and other documents copied in from the Resources page (one folder per modality).</summary>
    public static string assetPath_Resources = Path.Combine(assetsRoot, "Resources");
    public static string assetPath_Reports = Path.Combine(assetsRoot, "Reports");

    /// <summary>Saved, anonymised image series: <c>Images/&lt;unitId&gt;/&lt;series uid&gt;/0001.dcm …</c>.</summary>
    public static string assetPath_Images = Path.Combine(assetsRoot, "Images");

    /// <summary>Default size above which the simulation cache warns (glossary: Simulation cache): 20 GB (binary), plan step 4.3.</summary>
    public const long DefaultSimulationCacheQuotaBytes = 20L * 1024 * 1024 * 1024;

    /// <summary>The simulation cache size that raises the quota warning. Settings › Simulation stores it (<c>SimulationStorageSettings.LoadAndApply</c> reads it at start-up); this is the default until then.</summary>
    public static long simulationCacheQuotaBytes = DefaultSimulationCacheQuotaBytes;

    /// <summary>
    /// Default cap of the stage cache on disk (<c>SimulationCache/.stages</c>): 5 GB (binary), our choice in the Phase 4
    /// review; above it the least recently used stage results are deleted (<c>DiskStageCache</c>).
    /// </summary>
    public const long DefaultSimulationStageCacheCapBytes = 5L * 1024 * 1024 * 1024;

    /// <summary>The stage cache's size cap. Settings › Simulation stores it beside the quota (read at start-up); this is the default until then.</summary>
    public static long simulationStageCacheCapBytes = DefaultSimulationStageCacheCapBytes;

    /// <summary>
    /// The one database file every installation uses. The name <c>Olympus2_Test.db</c> is historical and kept on purpose:
    /// renaming it would make an installation's data look lost. A real production file belongs with the sync client.
    /// Tests point this at a temporary file (the field name is kept for the same reason).
    /// </summary>
    public static string dbLocation_test = Path.Combine(appFolder, "Olympus2_Test.db");

    public static string currentDBPath => dbLocation_test;

    /// <summary>
    /// The device key the database is encrypted with (D148), set by <c>DatabaseEncryption.Prepare</c> or <c>Unlock</c>
    /// before anything opens the database; null only while the database is locked (or plain, in a test that wants it).
    /// The test run sets a fixed test key.
    /// </summary>
    public static volatile DatabaseKey? databaseKey;

    /// <summary>
    /// The database of a practice that was used before is gone (<c>DatabaseEncryption.IsMissing</c>): every connection is read only, so
    /// nothing makes a new empty file before the person has decided.
    /// </summary>
    public static volatile bool databaseMissing;

    /// <summary>
    /// The connection string of the installation's database (<see cref="Db.ConnectionStringFor"/>): a <c>file:</c> URI
    /// that works identically on every OS, with the device key. It holds the key: never log it.
    /// </summary>
    public static string ConnectionString
    {
        get
        {
            var path = currentDBPath;
            var key = databaseKey;
            if (databaseMissing) return Db.ConnectionStringFor(path, key, readOnly: true, pooling: false);
            var cached = connectionStringCache;
            if (cached.Path == path && ReferenceEquals(cached.Key, key)) return cached.Value;
            var value = Db.ConnectionStringFor(path, key);
            connectionStringCache = new ConnectionStringCache(path, key, value);
            return value;
        }
    }

    // Rebuilt only when the database path or key changes (tests switch databases by assigning dbLocation_test).
    // One immutable object in one field, so a reader on another thread never sees a new path with an old value.
    private sealed record ConnectionStringCache(string? Path, DatabaseKey? Key, string Value)
    {
        // The value holds the key: a record's own ToString would print it.
        public override string ToString() => nameof(ConnectionStringCache);
    }

    private static volatile ConnectionStringCache connectionStringCache = new(null, null, "");

    private static readonly string[] AssetSubfolders = { "Sites", "Units", "Personnel", "Shielding", "Resources", "Images" };

    private static string ResolveBaseDataFolder()
    {
        if (OperatingSystem.IsWindows())
            return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        // On .NET 8+ LocalApplicationData maps to ~/Library/Application Support on macOS
        // and to $XDG_DATA_HOME (~/.local/share) on Linux - the conventional homes for app data.
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (!string.IsNullOrWhiteSpace(local))
            return local;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return OperatingSystem.IsMacOS()
            ? Path.Combine(home, "Library", "Application Support")
            : Path.Combine(home, ".local", "share");
    }

    private static string ResolveAppFolder()
    {
        var overrideDir = Environment.GetEnvironmentVariable("OLYMPUS_DATA_DIR");
        return string.IsNullOrWhiteSpace(overrideDir)
            ? Path.Combine(appDataFolder, "Olympus", "Olympus2")
            : Path.GetFullPath(overrideDir);
    }

    /// <summary>Creates the data folder and every asset folder if they are missing.</summary>
    public static void EnsureFolders()
    {
        Directory.CreateDirectory(appFolder);
        Directory.CreateDirectory(assetPath_Sites);
        Directory.CreateDirectory(assetPath_Units);
        Directory.CreateDirectory(assetPath_Personnel);
        Directory.CreateDirectory(assetPath_Shielding);
        Directory.CreateDirectory(assetPath_Resources);
        Directory.CreateDirectory(assetPath_Reports);
        Directory.CreateDirectory(assetPath_Images);
    }

    /// <summary>
    /// Points the data folder, the database file and every asset folder at <paramref name="folder"/> until the returned scope
    /// is disposed, which puts every value back (design OLY-19 §16.4; D144: a design or demonstration copy is a separate data
    /// folder). It moves <see cref="Models.Testing.TestProtocolService.Folder"/> too, the one path a class keeps a copy of.
    /// The sync engine never reads these (it takes a <c>SyncContext</c>); the two-installation harness swaps them around the
    /// manager calls it makes as each installation. Not thread-safe: one caller at a time, like the rest of this class.
    /// </summary>
    internal static IDisposable UseDataFolder(string folder)
    {
        var scope = new DataFolderScope();
        SetDataFolder(folder);
        return scope;
    }

    /// <summary>
    /// Opens another practice's data folder for the life of the process (Q86, <see cref="PracticeStore"/>). Called once, first in
    /// <c>Main</c>: before the database, a log, a settings file or an account has been touched. A switch of practice starts Olympus
    /// again instead of calling this a second time.
    /// </summary>
    /// <exception cref="InvalidOperationException">The process already opened a database or an account.</exception>
    internal static void OpenDataFolder(string folder)
    {
        if (databaseKey is not null || currentUser is not null)
            throw new InvalidOperationException("The data folder can't change while Olympus is open.");
        SetDataFolder(folder);
    }

    private static void SetDataFolder(string folder)
    {
        appFolder = Path.GetFullPath(folder);
        assetsRoot = Path.Combine(appFolder, "Assets");
        assetPath_Sites = Path.Combine(assetsRoot, "Sites");
        assetPath_Units = Path.Combine(assetsRoot, "Units");
        assetPath_Personnel = Path.Combine(assetsRoot, "Personnel");
        assetPath_Shielding = Path.Combine(assetsRoot, "Shielding");
        assetPath_Resources = Path.Combine(assetsRoot, "Resources");
        assetPath_Reports = Path.Combine(assetsRoot, "Reports");
        assetPath_Images = Path.Combine(assetsRoot, "Images");
        dbLocation_test = Path.Combine(appFolder, "Olympus2_Test.db");
        Models.Testing.TestProtocolService.Folder = Path.Combine(appFolder, "TestProtocols");
    }

    /// <summary>
    /// The folder that holds the practice list and the folders of the second and later practices (Q86): the parent of the
    /// shipped data folder. Null while <c>OLYMPUS_DATA_DIR</c> fixes the data folder: there is one practice then.
    /// </summary>
    internal static string? PracticesRoot =>
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OLYMPUS_DATA_DIR")) ? Path.Combine(appDataFolder, "Olympus") : null;

    /// <summary>What <see cref="UseDataFolder"/> replaced, restored on dispose.</summary>
    private sealed class DataFolderScope : IDisposable
    {
        private readonly string[] _saved =
        [
            appFolder, assetsRoot, assetPath_Sites, assetPath_Units, assetPath_Personnel, assetPath_Shielding,
            assetPath_Resources, assetPath_Reports, assetPath_Images, dbLocation_test, Models.Testing.TestProtocolService.Folder
        ];

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            appFolder = _saved[0];
            assetsRoot = _saved[1];
            assetPath_Sites = _saved[2];
            assetPath_Units = _saved[3];
            assetPath_Personnel = _saved[4];
            assetPath_Shielding = _saved[5];
            assetPath_Resources = _saved[6];
            assetPath_Reports = _saved[7];
            assetPath_Images = _saved[8];
            dbLocation_test = _saved[9];
            Models.Testing.TestProtocolService.Folder = _saved[10];
        }
    }

    /// <summary>
    /// Converts a full path inside the Assets folder into the portable form stored in the
    /// database ("Sites/My Site_Alaska.png"). Portable paths survive moving the data folder
    /// between machines and operating systems (and the future company-wide sync).
    /// </summary>
    public static string ToStoredAssetPath(string fullPath)
    {
        var relative = Path.GetRelativePath(assetsRoot, fullPath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return fullPath;
        return relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>
    /// Turns any stored photo path into a real file on this machine, or null.
    /// Accepts the new portable form ("Units/2_SN123.png") as well as legacy absolute
    /// paths written on another OS (e.g. "C:\Users\...\Assets\Sites\x.png" read on macOS).
    /// A network or device path (<see cref="IsNetworkOrDevicePath"/>) is never probed where it is: stored paths are untrusted
    /// (a restored database, sync). It still maps into the local Assets folder by its ".../Assets/..." part or its bare file
    /// name (a roaming-profile "\\server\share\...\Assets\Sites\x.png" finds Assets/Sites/x.png), which never touches the
    /// network. Only a linked resource opts in to the share itself, with the overload below.
    /// </summary>
    public static string? ResolveAssetPath(string? stored) => ResolveAssetPath(stored, allowNetworkPath: false);

    /// <summary>
    /// <see cref="ResolveAssetPath(string?)"/>; <paramref name="allowNetworkPath"/> true only for a path the user chose to
    /// link where it is (<c>ResourceItem.FilePath</c>), which may be on a share (\\server\share\…) and resolves as it is.
    /// </summary>
    public static string? ResolveAssetPath(string? stored, bool allowNetworkPath) => Resolve(stored, allowNetworkPath, within: null);

    /// <summary>
    /// <see cref="ResolveAssetPath(string?)"/>, but only a file inside <paramref name="folder"/> (under Assets): for a stored path
    /// whose file is read and shown or put in a report (a photo, the practice logo, a report). A stored path is untrusted, so a
    /// file elsewhere on this computer is never read through it (null: shown as missing); a legacy absolute path outside still
    /// finds its copy in the local Assets folder. Files the user picks are copied in before they are stored, so this does not
    /// touch them.
    /// </summary>
    public static string? ResolveAssetFileIn(string? stored, string folder) => Resolve(stored, allowNetworkPath: false, within: folder);

    private static string? Resolve(string? stored, bool allowNetworkPath, string? within)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return null;
        var probeRooted = allowNetworkPath || !IsNetworkOrDevicePath(stored);
        bool Accepted(string candidate) => within is null || IsUnder(candidate, within);

        try
        {
            // Only a fully qualified path: a drive-relative "Z:x.png" or root-relative "\x.png" is not followed.
            if (probeRooted && Path.IsPathFullyQualified(stored) && Accepted(stored) && RootedFileExists(stored))
                return stored;

            var normalized = stored.Replace('\\', '/');
            var looksLikeWindowsAbsolute = normalized.Length > 1 && normalized[1] == ':';

            // Portable relative path
            if (!looksLikeWindowsAbsolute && !normalized.StartsWith('/'))
            {
                var candidate = CombineUnderAssets(normalized);
                if (candidate is not null && Accepted(candidate) && File.Exists(candidate))
                    return candidate;
            }

            // Legacy absolute path: keep the part after ".../Assets/"
            var marker = normalized.LastIndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            if (marker >= 0)
            {
                var candidate = CombineUnderAssets(normalized[(marker + "/Assets/".Length)..]);
                if (candidate is not null && Accepted(candidate) && File.Exists(candidate))
                    return candidate;
            }

            // Last resort: look for the bare file name in each asset folder (never a name with a drive in it, "Z:x.png")
            var fileName = normalized.Split('/').LastOrDefault();
            if (!string.IsNullOrWhiteSpace(fileName) && !fileName.Contains(':') && fileName is not ("." or ".."))
            {
                foreach (var sub in AssetSubfolders)
                {
                    var candidate = Path.Combine(assetsRoot, sub, fileName);
                    if (Accepted(candidate) && File.Exists(candidate))
                        return candidate;
                }
            }
        }
        catch (Exception e)
        {
            Services.LogService.Error($"Could not resolve asset path '{stored}'", e);
        }

        return null;
    }

    /// <summary>
    /// True for a UNC or device path, whose existence check can reach a server, so a stored path in this form is never probed:
    /// two leading separators in any mix (\\server\share, //server, \\?\…, \\.\…); a separator, "?", "??" or "." and a
    /// separator (\??\UNC\server\… is passed to Windows unnormalised and reaches the share; \.\, /??/); and on macOS a path
    /// under /net/ or /Network/ (autofs: reading it makes automountd contact the host). A file check resolves ".." first, so
    /// the path is checked again with its "." and ".." segments resolved ("/Users/../net/host/x.png" is under /net/). Not
    /// network paths: macOS /Volumes/, a Windows mapped drive and /home (a share the user mounted and chose).
    /// </summary>
    public static bool IsNetworkOrDevicePath(string? path) => IsNetworkOrDevicePath(path, OperatingSystem.IsMacOS());

    /// <summary><see cref="IsNetworkOrDevicePath(string?)"/> with the macOS rule on or off (tests check both on any OS).</summary>
    internal static bool IsNetworkOrDevicePath(string? path, bool macOS)
    {
        if (IsNetworkOrDeviceForm(path, macOS)) return true;
        var p = path?.TrimStart();
        if (p is not { Length: >= 2 }) return false;
        // macOS (any OS here, for tests): File.Exists resolves "." and ".." as strings, with '/' the only separator
        if (macOS && p[0] == '/' && IsNetworkOrDeviceForm(ResolveDotSegments(p), macOS)) return true;
        if (!OperatingSystem.IsWindows() || !Path.IsPathRooted(p)) return false;
        try
        {
            return IsNetworkOrDeviceForm(Path.GetFullPath(p), macOS);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;   // a path Windows cannot normalise is not probed
        }
    }

    /// <summary>A '/'-rooted path with empty, "." and ".." segments resolved, as .NET does on Unix ("/a/../net/x" is "/net/x").</summary>
    private static string ResolveDotSegments(string path)
    {
        var parts = new System.Collections.Generic.List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else parts.Add(part);
        }
        return "/" + string.Join('/', parts);
    }

    private static bool IsNetworkOrDeviceForm(string? path, bool macOS)
    {
        var p = path?.TrimStart();
        if (p is not { Length: >= 2 } || !IsSeparator(p[0])) return false;
        if (IsSeparator(p[1])) return true;
        if (p.Length >= 3 && p[1] is '?' or '.' && IsSeparator(p[2])) return true;
        if (p.Length >= 4 && p[1] == '?' && p[2] == '?' && IsSeparator(p[3])) return true;
        return macOS && (IsInFolder(p, "/net") || IsInFolder(p, "/Network"));

        static bool IsSeparator(char c) => c is '\\' or '/';
        static bool IsInFolder(string p, string folder) =>
            p.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && (p.Length == folder.Length || p[folder.Length] == '/');
    }

    /// <summary>Tests: stands in for <see cref="File.Exists(string)"/> in the rooted-path check of <see cref="ResolveAssetPath(string?, bool)"/>, for this async flow only.</summary>
    internal static readonly System.Threading.AsyncLocal<Func<string, bool>?> RootedFileExistsForTests = new();

    private static bool RootedFileExists(string path) => RootedFileExistsForTests.Value is { } probe ? probe(path) : File.Exists(path);

    /// <summary>
    /// Makes a string safe to use as a file name on Windows, macOS and Linux
    /// (Linux/macOS allow characters such as ':' or '?' that Windows rejects, so the
    /// Windows rule set is applied everywhere to keep the data folder portable).
    /// </summary>
    public static string SafeFileName(string? name, string fallback = "image")
    {
        if (string.IsNullOrWhiteSpace(name))
            return fallback;

        const string invalid = "<>:\"/\\|?*";
        var chars = name.Trim()
            .Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c)
            .ToArray();
        var cleaned = new string(chars).TrimEnd('.', ' ');
        return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
    }

    /// <summary>
    /// True when <paramref name="path"/> is strictly inside <paramref name="folder"/> (the folder itself is not). Both are made
    /// full paths first, so ".." segments are resolved, and the folder is compared with a trailing separator, so "Reports_old"
    /// is not inside "Reports". Case is ignored on Windows only. A blank or malformed path is never inside. Every delete of a
    /// file or folder named by a stored path checks this first: stored paths are untrusted (a restored database, sync).
    /// </summary>
    public static bool IsUnder(string? path, string folder)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(folder)) return false;
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(folder);
            if (!Path.EndsInDirectorySeparator(root)) root += Path.DirectorySeparatorChar;
            return full.Length > root.Length && full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// True when <paramref name="path"/> is a file directly in <paramref name="folder"/>, not in a subfolder of it (so
    /// Assets/Shielding/Verifications/… is not directly in Assets/Shielding). Same rules as <see cref="IsUnder"/>.
    /// </summary>
    public static bool IsDirectlyIn(string? path, string folder)
    {
        if (!IsUnder(path, folder)) return false;
        var parent = Path.GetDirectoryName(Path.GetFullPath(path!));
        return parent is not null && string.Equals(Path.TrimEndingDirectorySeparator(parent), Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>
    /// The path under the assets folder, or null when a ".." segment would climb out of it or a segment holds a ':' (on Windows
    /// "Z:" restarts the path on another drive, "Sites/Z:/x.png").
    /// </summary>
    private static string? CombineUnderAssets(string relative)
    {
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p == ".." || p.Contains(':')))
            return null;
        return Path.Combine(new[] { assetsRoot }.Concat(parts).ToArray());
    }
}
