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
    /// Connection string that works identically on every OS. The builder quotes the path, so
    /// folders containing spaces or semicolons (e.g. macOS "Application Support") are safe.
    /// </summary>
    public static string ConnectionString
    {
        get
        {
            var path = currentDBPath;
            var cached = connectionStringCache;
            if (cached.Path == path) return cached.Value;
            var value = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
            connectionStringCache = new ConnectionStringCache(path, value);
            return value;
        }
    }

    // Rebuilt only when the database path changes (tests switch databases by assigning dbLocation_test).
    // One immutable object in one field, so a reader on another thread never sees a new path with an old value.
    private sealed record ConnectionStringCache(string? Path, string Value);

    private static volatile ConnectionStringCache connectionStringCache = new(null, "");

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
    /// </summary>
    public static string? ResolveAssetPath(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return null;

        try
        {
            if (Path.IsPathRooted(stored) && File.Exists(stored))
                return stored;

            var normalized = stored.Replace('\\', '/');
            var looksLikeWindowsAbsolute = normalized.Length > 1 && normalized[1] == ':';

            // Portable relative path
            if (!looksLikeWindowsAbsolute && !normalized.StartsWith('/'))
            {
                var candidate = CombineUnderAssets(normalized);
                if (candidate is not null && File.Exists(candidate))
                    return candidate;
            }

            // Legacy absolute path: keep the part after ".../Assets/"
            var marker = normalized.LastIndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            if (marker >= 0)
            {
                var candidate = CombineUnderAssets(normalized[(marker + "/Assets/".Length)..]);
                if (candidate is not null && File.Exists(candidate))
                    return candidate;
            }

            // Last resort: look for the bare file name in each asset folder
            var fileName = normalized.Split('/').LastOrDefault();
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                foreach (var sub in AssetSubfolders)
                {
                    var candidate = Path.Combine(assetsRoot, sub, fileName);
                    if (File.Exists(candidate))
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

    /// <summary>The path under the assets folder, or null when a ".." segment would climb out of it.</summary>
    private static string? CombineUnderAssets(string relative)
    {
        var parts = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Contains(".."))
            return null;
        return Path.Combine(new[] { assetsRoot }.Concat(parts).ToArray());
    }
}
