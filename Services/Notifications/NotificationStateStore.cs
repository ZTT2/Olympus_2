using System;
using System.Collections.Generic;
using System.IO;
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
/// Keeps each account's <see cref="NotificationUserState"/> in <c>notifications.json</c> in the data folder, keyed by account ID
/// (<see cref="AccountStateStore{T}"/>: local to this computer, never synced).
/// </summary>
/// <param name="path">The file; read each time, so the store follows the data folder in use.</param>
public sealed class NotificationStateStore(Func<string> path) : AccountStateStore<NotificationUserState>(path, FileName)
{
    public const string FileName = "notifications.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static NotificationStateStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
