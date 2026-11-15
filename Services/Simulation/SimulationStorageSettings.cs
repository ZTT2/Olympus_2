using System;
using System.IO;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// This computer's simulation cache limits (Settings › Simulation): the quota above which the Studies tab warns and the stage
/// cache's cap, in bytes. Stored as <c>simulation-settings.json</c> in the data folder (like <c>backup-settings.json</c>), because
/// the simulation cache is per computer and never travels with a backup; read at start-up into <see cref="GlobalConfig"/>.
/// </summary>
public sealed record SimulationStorageSettings(long CacheQuotaBytes, long StageCacheCapBytes)
{
    public const string FileName = "simulation-settings.json";

    /// <summary>The smallest quota or cap the settings accept: 1 GB (binary). Our choice, so a typo can't make every study warn.</summary>
    public const long MinimumBytes = 1L * BytesPerGiB;

    /// <summary>The largest quota or cap the settings accept: 10 TB (binary), above any disk the app runs on.</summary>
    public const long MaximumBytes = 10L * 1024 * BytesPerGiB;

    public const long BytesPerGiB = 1024L * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>The defaults of <see cref="GlobalConfig"/> (20 GB quota, 5 GB stage cache).</summary>
    public static SimulationStorageSettings Default { get; } =
        new(GlobalConfig.DefaultSimulationCacheQuotaBytes, GlobalConfig.DefaultSimulationStageCacheCapBytes);

    /// <summary>The settings in effect now.</summary>
    public static SimulationStorageSettings Current => new(GlobalConfig.simulationCacheQuotaBytes, GlobalConfig.simulationStageCacheCapBytes);

    private static string PathIn(string appFolder) => Path.Combine(appFolder, FileName);

    /// <summary>Start-up: reads the file (the defaults when it is missing or unreadable, logged) and applies it to <see cref="GlobalConfig"/>.</summary>
    public static SimulationStorageSettings LoadAndApply()
    {
        var settings = Load(GlobalConfig.appFolder);
        Apply(settings);
        return settings;
    }

    /// <summary>The settings stored in <paramref name="appFolder"/>, or the defaults; values out of range are clamped.</summary>
    public static SimulationStorageSettings Load(string appFolder)
    {
        var path = PathIn(appFolder);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<SimulationStorageSettings>(File.ReadAllText(path), Options) is { } read)
                return read.Clamped();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Using the default simulation cache settings ({FileName} unreadable)", e);
        }
        return Default;
    }

    /// <summary>Saves the settings to the data folder and applies them; returns false (logged) when the file can't be written.</summary>
    public static bool Save(SimulationStorageSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var clamped = settings.Clamped();
        try
        {
            Directory.CreateDirectory(GlobalConfig.appFolder);
            File.WriteAllText(PathIn(GlobalConfig.appFolder), JsonSerializer.Serialize(clamped, Options));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error($"Could not save {FileName}", e);
            return false;
        }
        Apply(clamped);
        return true;
    }

    private static void Apply(SimulationStorageSettings settings)
    {
        GlobalConfig.simulationCacheQuotaBytes = settings.CacheQuotaBytes;
        GlobalConfig.simulationStageCacheCapBytes = settings.StageCacheCapBytes;
    }

    /// <summary>Both values within <see cref="MinimumBytes"/>–<see cref="MaximumBytes"/>.</summary>
    public SimulationStorageSettings Clamped() =>
        new(Math.Clamp(CacheQuotaBytes, MinimumBytes, MaximumBytes), Math.Clamp(StageCacheCapBytes, MinimumBytes, MaximumBytes));
}
