using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>Which update channel this computer follows (B3.12): everyone (the normal feed) or the pilot channel.</summary>
public enum AppUpdateChannel
{
    /// <summary>The normal update feed every computer follows.</summary>
    Everyone,
    /// <summary>The pilot channel: each new version comes here first, before it is promoted to everyone.</summary>
    Pilot,
}

/// <summary>
/// This computer's app update choices (B3.12, B3.13), in <c>app-updates.json</c> in <see cref="ComputerFolder"/>: the update channel, and the
/// app version that a roll back left behind, which the updater skips so it does not install it again at once.
/// </summary>
public sealed class AppUpdateSettings
{
    public const string FileName = "app-updates.json";

    /// <summary>The suffix of the pilot channel's name: "win-pilot", "osx-pilot" (the release scripts use the same).</summary>
    public const string PilotSuffix = "-pilot";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public AppUpdateChannel Channel { get; set; } = AppUpdateChannel.Everyone;

    /// <summary>The app version rolled back from: the updater does not offer it again. A newer one installs as usual.</summary>
    public string? SkipVersion { get; set; }

    /// <summary>
    /// The per-computer folder of app update files: the install is per computer, not per practice, so this is beside the practice
    /// folders (<c>Olympus/AppUpdates</c>), or in the data folder while <c>OLYMPUS_DATA_DIR</c> fixes it (one practice then).
    /// </summary>
    public static string ComputerFolder => Path.Combine(GlobalConfig.PracticesRoot ?? GlobalConfig.appFolder, "AppUpdates");

    /// <summary>The settings file in <paramref name="folder"/> (<see cref="ComputerFolder"/> by default).</summary>
    public static string PathIn(string? folder = null) => Path.Combine(folder ?? ComputerFolder, FileName);

    /// <summary>The saved settings, or the defaults when there is no file or it can't be read. Never throws.</summary>
    public static AppUpdateSettings Load(string? folder = null)
    {
        var path = PathIn(folder);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<AppUpdateSettings>(File.ReadAllText(path), JsonOptions) is { } loaded)
                return loaded;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"App updates: could not read {path}; using the defaults", e);
        }

        return new AppUpdateSettings();
    }

    /// <summary>Saves to <see cref="ComputerFolder"/> (or <paramref name="folder"/>); false when it could not (logged).</summary>
    public bool Save(string? folder = null)
    {
        var path = PathIn(folder);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"App updates: could not save {path}", e);
            return false;
        }
    }

    /// <summary>The operating system's normal channel: "win" or "osx"; null elsewhere (no app updates there).</summary>
    public static string? BaseChannel(bool windows, bool mac) => windows ? "win" : mac ? "osx" : null;

    /// <summary>The Velopack channel for <paramref name="channel"/> on this kind of computer: "win", "win-pilot", "osx", "osx-pilot".</summary>
    public static string? ChannelName(AppUpdateChannel channel, bool windows, bool mac) =>
        BaseChannel(windows, mac) is { } name ? channel == AppUpdateChannel.Pilot ? name + PilotSuffix : name : null;

    /// <summary><see cref="ChannelName(AppUpdateChannel, bool, bool)"/> for this computer.</summary>
    public static string? ChannelName(AppUpdateChannel channel) =>
        ChannelName(channel, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS());
}
