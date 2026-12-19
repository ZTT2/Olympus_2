using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>
/// Which notifications are unread (pure). The read keys kept are only those of notifications still listed, so the stored list
/// never grows: a notification that goes away and comes back later is unread again.
/// </summary>
public static class NotificationReads
{
    /// <summary>How many of <paramref name="items"/> are not in <paramref name="read"/>.</summary>
    public static int UnreadCount(IEnumerable<NotificationItem> items, IReadOnlyCollection<string> read)
    {
        var set = read as ISet<string> ?? read.ToHashSet(StringComparer.Ordinal);
        return items.Count(i => !set.Contains(i.Key));
    }

    /// <summary>The read keys after reading one notification: <paramref name="key"/> added, keys no longer listed dropped.</summary>
    public static List<string> MarkRead(IReadOnlyCollection<string> read, string key, IEnumerable<NotificationItem> items)
    {
        var listed = items.Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        return read.Append(key).Where(listed.Contains).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Mark all read: the keys of every notification listed now.</summary>
    public static List<string> MarkAllRead(IEnumerable<NotificationItem> items) =>
        items.Select(i => i.Key).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The flyout's groups, in <see cref="NotificationKind"/> order, each row marked unread or not.</summary>
    public static List<NotificationGroup> Groups(IEnumerable<NotificationItem> items, IReadOnlyCollection<string> read,
        Action<NotificationRow, SnoozeUntil>? snoozer = null)
    {
        var set = read.ToHashSet(StringComparer.Ordinal);
        return items.GroupBy(i => i.Kind).OrderBy(g => g.Key)
            .Select(g => new NotificationGroup(g.Key, g.Select(i => new NotificationRow(i, !set.Contains(i.Key), snoozer)).ToList()))
            .ToList();
    }
}

/// <summary>
/// The daily summary (pure): once a day, at or after <see cref="ShowAt"/> local time (the first start after 07:00, or 07:00 while
/// the app runs), a toast that counts the notifications by kind and opens the notification centre.
/// </summary>
public static class DailySummary
{
    /// <summary>The time of day from which the day's summary is shown.</summary>
    public static readonly TimeSpan ShowAt = TimeSpan.FromHours(7);

    /// <summary>How a day is stored (<c>NotificationUserState.LastSummaryDay</c>).</summary>
    public static string DayKey(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>True when the summary is on, it is 07:00 or later, and it has not been shown today.</summary>
    public static bool IsDue(DateTime now, bool enabled, string? lastShownDay) =>
        enabled && now.TimeOfDay >= ShowAt && lastShownDay != DayKey(now);

    /// <summary>"3 units due this week · 1 calibration due · 2 escalated follow-ups"; empty when there is nothing.</summary>
    public static string Text(IEnumerable<NotificationItem> items)
    {
        var counts = items.GroupBy(i => i.Kind).ToDictionary(g => g.Key, g => g.Sum(i => i.Count));
        var parts = new List<string>();
        foreach (var kind in Enum.GetValues<NotificationKind>())
        {
            if (!counts.TryGetValue(kind, out var n) || n == 0) continue;
            parts.Add(kind switch
            {
                NotificationKind.UnitDown => $"{n.Plural("unit")} reported down or back",
                NotificationKind.EngineerAnswer => $"{n.Plural("answer")} from service engineers",
                NotificationKind.UnitOverdue => $"{n.Plural("unit")} overdue",
                NotificationKind.UnitDueThisWeek => $"{n.Plural("unit")} due this week",
                NotificationKind.Calibration => $"{n.Plural("calibration")} due",
                NotificationKind.FollowUp => n.Plural("escalated follow-up"),
                NotificationKind.SiteDocument => $"{n.Plural("site document")} expiring",
                NotificationKind.AgreementRenewal => $"{n.Plural("agreement")} to renew",
                NotificationKind.Task => $"{n.Plural("task")} due today",
                NotificationKind.QcOutOfLimit => $"{n.Plural("QC result")} out of limit",
                NotificationKind.QcMissedStreak => $"{n.Plural("QC check")} missed days running",
                NotificationKind.QcWeeklyDigest => n.Plural("weekly QC digest"),
                NotificationKind.Compliance => $"{n} to look at in Compliance",
                NotificationKind.LoneWorker => n.Plural("lone-worker check-in") + " run out",
                NotificationKind.Mention => n.Plural("mention"),
                NotificationKind.Reminder => n.Plural("reminder"),
                NotificationKind.Watch => n.Plural("change at a watched unit or site"),
                NotificationKind.ClientRequest => n.Plural("client request"),
                NotificationKind.Message => n.Plural("new message"),
                NotificationKind.MessageWaiting => $"{n.Plural("conversation")} waiting too long",
                NotificationKind.SyncConflict => n.Plural("sync conflict"),
                _ => n.Plural("notification")
            });
        }
        return string.Join(" · ", parts);
    }
}
