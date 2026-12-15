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

    /// <summary>Settings › Notifications › Show in bell (SET-09): the kinds (by name) the account turned off in the bell.</summary>
    public List<string> HiddenFromBell { get; set; } = new();

    /// <summary>Settings › Notifications › In daily summary (SET-09): the kinds (by name) left out of the daily summary.</summary>
    public List<string> LeftOutOfSummary { get; set; } = new();

    /// <summary>Settings › Notifications › Toast (SET.03): the kinds (by name) whose new notices also pop up as a toast.</summary>
    public List<string> ToastKinds { get; set; } = new();

    /// <summary>Settings › Notifications › Taskbar (SET.03): the kinds (by name) whose new notices flash the taskbar button.</summary>
    public List<string> TaskbarKinds { get; set; } = new();

    /// <summary>Settings › Notifications › Email (SET.03): the kinds (by name) whose new notices the sync service emails to the account.</summary>
    public List<string> EmailKinds { get; set; } = new();

    /// <summary>Settings › Notifications › Quiet hours (SET.02): when new notices wait silently.</summary>
    public QuietHoursSetting QuietHours { get; set; } = new();

    /// <summary>Snoozed notices (Q9): out of the bell, its count and the toasts until their time or until they change.</summary>
    public List<SnoozeMark> Snoozed { get; set; } = new();

    /// <summary>The practice notices (by Uid) this account pressed Got it on (Q83).</summary>
    public List<string> DismissedNotices { get; set; } = new();
}

/// <summary>
/// Quiet hours (SET.02): from <see cref="From"/> to <see cref="Until"/> (local "HH:mm", overnight when From is later) and, when
/// <see cref="Weekends"/>, all of Saturday and Sunday, new notices wait silently: no badge, toast, taskbar flash or daily summary;
/// they are counted together when quiet hours end.
/// </summary>
public sealed class QuietHoursSetting
{
    public bool On { get; set; }
    public string From { get; set; } = "18:00";
    public string Until { get; set; } = "07:00";
    public bool Weekends { get; set; } = true;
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

/// <summary>
/// A snoozed notice, kept per account beside its read marks (<see cref="NotificationUserState.Snoozed"/>). <see cref="UntilUtc"/> is
/// set for the timed choices; <see cref="Fingerprint"/> always holds what the notice said when it was snoozed.
/// </summary>
public sealed class SnoozeMark
{
    public string Key { get; set; } = "";
    public DateTime? UntilUtc { get; set; }
    public string Fingerprint { get; set; } = "";
}
