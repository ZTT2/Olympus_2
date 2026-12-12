using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>Where a kind of notice goes (SET.03): the bell, the daily summary, a toast, the taskbar button, an email to the account.</summary>
public enum NotificationChannel
{
    Bell,
    Summary,
    Toast,
    Taskbar,

    /// <summary>An email to the account's own address, sent by the sync service (D-NEW-W6MAIL); only when a mail server is set there.</summary>
    Email
}

/// <summary>
/// The account's routing of notices (SET.02, SET.03): quiet hours and the channels of each kind. Pure: the notification centre
/// asks it which new notices to pop up and whether it is quiet now.
/// </summary>
public static class NotificationRouting
{
    /// <summary>The times quiet hours can start or end, every half hour.</summary>
    public static IReadOnlyList<string> Times { get; } =
        Enumerable.Range(0, 48).Select(i => TimeSpan.FromMinutes(i * 30).ToString(@"hh\:mm", CultureInfo.InvariantCulture)).ToList();

    /// <summary>True when <paramref name="now"/> falls inside the account's quiet hours.</summary>
    public static bool IsQuiet(QuietHoursSetting? quiet, DateTime now)
    {
        if (quiet is not { On: true }) return false;
        if (quiet.Weekends && now.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return true;
        if (!TryTime(quiet.From, out var from) || !TryTime(quiet.Until, out var until) || from == until) return false;
        var t = now.TimeOfDay;
        return from < until ? t >= from && t < until : t >= from || t < until;
    }

    /// <summary>"HH:mm" as a time of day; false for anything else.</summary>
    public static bool TryTime(string? text, out TimeSpan time) =>
        TimeSpan.TryParseExact(text, @"hh\:mm", CultureInfo.InvariantCulture, out time) && time < TimeSpan.FromDays(1);

    /// <summary>The stored list of a channel (Bell and Summary hold the kinds left out; Toast, Taskbar and Email the kinds put in).</summary>
    public static List<string> ListOf(NotificationUserState state, NotificationChannel channel) => channel switch
    {
        NotificationChannel.Bell => state.HiddenFromBell,
        NotificationChannel.Summary => state.LeftOutOfSummary,
        NotificationChannel.Toast => state.ToastKinds,
        NotificationChannel.Email => state.EmailKinds,
        _ => state.TaskbarKinds
    };

    /// <summary>The email of a new notice (SET.03): the key sends it once, the title is the subject, the state text the body.</summary>
    public static Olympus.Sync.Contracts.NoticeMailRequest EmailOf(NotificationItem item) =>
        new(item.Key, item.Title, string.IsNullOrWhiteSpace(item.StateText) ? item.Title : $"{item.Title}\n{item.StateText}");

    /// <summary>True when <paramref name="kind"/> goes to <paramref name="channel"/>.</summary>
    public static bool Uses(NotificationUserState state, NotificationKind kind, NotificationChannel channel)
    {
        var listed = ListOf(state, channel).Contains(kind.ToString());
        return channel is NotificationChannel.Bell or NotificationChannel.Summary ? !listed : listed;
    }

    /// <summary>Turns <paramref name="channel"/> on or off for <paramref name="kind"/>.</summary>
    public static void Set(NotificationUserState state, NotificationKind kind, NotificationChannel channel, bool on)
    {
        var list = ListOf(state, channel);
        var listed = channel is NotificationChannel.Bell or NotificationChannel.Summary ? !on : on;
        list.RemoveAll(k => k == kind.ToString());
        if (listed) list.Add(kind.ToString());
    }

    /// <summary>
    /// The notices in <paramref name="items"/> that are new since <paramref name="seen"/> (by key) and unread. A null
    /// <paramref name="seen"/> is the first read: nothing is new (what was there at sign-in does not pop up).
    /// </summary>
    public static IReadOnlyList<NotificationItem> NewSince(IReadOnlyCollection<string>? seen, IReadOnlyList<NotificationItem> items,
        IReadOnlyCollection<string> read)
    {
        if (seen is null) return Array.Empty<NotificationItem>();
        var readSet = read as ISet<string> ?? read.ToHashSet(StringComparer.Ordinal);
        var seenSet = seen as ISet<string> ?? seen.ToHashSet(StringComparer.Ordinal);
        return items.Where(i => !seenSet.Contains(i.Key) && !readSet.Contains(i.Key)).ToList();
    }

    /// <summary>The toast text of a new notice: "QC out of limit: CT 2 · Failed".</summary>
    public static string ToastText(NotificationItem item) =>
        string.IsNullOrWhiteSpace(item.StateText) ? item.Title : $"{item.Title} · {item.StateText}";

    /// <summary>The notice at the end of quiet hours: "4 new notices while quiet hours were on".</summary>
    public static string HeldText(int count) =>
        count == 1 ? "1 new notice while quiet hours were on" : $"{count} new notices while quiet hours were on";
}
