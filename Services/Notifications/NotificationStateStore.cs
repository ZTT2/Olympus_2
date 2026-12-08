using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Services.Notifications;

/// <summary>
/// One account's notification centre state on this computer: the notifications it has read (by key), whether the daily summary
/// is on, and the day the daily summary was last shown (yyyy-mm-dd).
/// </summary>
public sealed class NotificationUserState
{
    public List<string> Read { get; set; } = new();

    /// <summary>Settings › Notifications › Daily summary; on unless the account turned it off.</summary>
    public bool DailySummary { get; set; } = true;

    public string? LastSummaryDay { get; set; }
}

/// <summary>
/// Keeps each account's <see cref="NotificationUserState"/> in <c>notifications.json</c> in the data folder, keyed by account ID.
/// Local to this computer and never synced, like <c>display-settings.json</c>: not in <c>AppSettings</c>, which travels with the
/// database and syncs (CODEBASE.md §14.3). A file that can't be read gives the defaults (logged); a failed write is logged.
/// </summary>
public sealed class NotificationStateStore
{
    public const string FileName = "notifications.json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly Func<string> _path;

    /// <param name="path">The file; read each time, so the store follows the data folder in use.</param>
    public NotificationStateStore(Func<string> path) => _path = path;

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static NotificationStateStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>The account's state, or the defaults when it has none or the file can't be read.</summary>
    public NotificationUserState Load(int userId) =>
        ReadAll().TryGetValue(Key(userId), out var state) && state is not null ? state : new NotificationUserState();

    /// <summary>Stores the account's state, keeping every other account's; false (logged) when the file can't be written.</summary>
    public bool Save(int userId, NotificationUserState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var all = ReadAll();
        all[Key(userId)] = state;
        var path = _path();
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonSerializer.Serialize(all, Options));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not save {FileName}", e);
            return false;
        }
    }

    private static string Key(int userId) => userId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private Dictionary<string, NotificationUserState> ReadAll()
    {
        var path = _path();
        try
        {
            if (File.Exists(path) &&
                JsonSerializer.Deserialize<Dictionary<string, NotificationUserState>>(File.ReadAllText(path), Options) is { } read)
                return read;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Using the default notification state ({FileName} unreadable)", e);
        }
        return new Dictionary<string, NotificationUserState>();
    }
}
