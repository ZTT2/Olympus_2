using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>How long a notice is snoozed (QoL Q9).</summary>
public enum SnoozeUntil
{
    /// <summary>The start of the next work day (a weekday, 08:00).</summary>
    Tomorrow,

    /// <summary>Next Monday, 08:00.</summary>
    Monday,

    /// <summary>Until the notice changes: its title, detail, state or count is no longer the same.</summary>
    Changes
}

/// <summary>
/// Snoozing notices (pure, Q9): a snoozed notice leaves the bell list, its count, toasts and the daily summary until its time, or
/// until its content changes. Marks of notices no longer listed are dropped, so the stored list never grows.
/// </summary>
public static class NotificationSnooze
{
    /// <summary>The start of the work day a snooze ends at.</summary>
    public static readonly TimeSpan WorkDayStart = TimeSpan.FromHours(8);

    /// <summary>The next weekday after <paramref name="now"/>, at 08:00 (Friday and the weekend give Monday).</summary>
    public static DateTime TomorrowStart(DateTime now)
    {
        var day = now.Date.AddDays(1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        return day + WorkDayStart;
    }

    /// <summary>The Monday after <paramref name="now"/>, at 08:00.</summary>
    public static DateTime MondayStart(DateTime now)
    {
        var day = now.Date.AddDays(1);
        while (day.DayOfWeek != DayOfWeek.Monday) day = day.AddDays(1);
        return day + WorkDayStart;
    }

    /// <summary>What the notice says: it changes when its words or count change.</summary>
    public static string Fingerprint(NotificationItem item) =>
        string.Join("|", item.Title, item.Detail, item.StateText, item.Count.ToString(CultureInfo.InvariantCulture));

    /// <summary>The marks with <paramref name="item"/> snoozed (a new choice replaces an older mark of the same notice); <paramref name="now"/> is local time.</summary>
    public static List<SnoozeMark> Snooze(IEnumerable<SnoozeMark> marks, NotificationItem item, SnoozeUntil choice, DateTime now)
    {
        var until = choice switch
        {
            SnoozeUntil.Tomorrow => TomorrowStart(now).ToUniversalTime(),
            SnoozeUntil.Monday => MondayStart(now).ToUniversalTime(),
            _ => (DateTime?)null
        };
        var list = marks.Where(m => m.Key != item.Key).ToList();
        list.Add(new SnoozeMark { Key = item.Key, UntilUtc = until, Fingerprint = Fingerprint(item) });
        return list;
    }

    /// <summary>True when <paramref name="item"/> is snoozed at <paramref name="now"/> (local): its mark has not run out and its content is the same.</summary>
    public static bool IsSnoozed(NotificationItem item, IEnumerable<SnoozeMark> marks, DateTime now) =>
        marks.FirstOrDefault(m => m.Key == item.Key) is { } mark && Holds(mark, item, now);

    private static bool Holds(SnoozeMark mark, NotificationItem item, DateTime now) =>
        mark.Fingerprint == Fingerprint(item) && (mark.UntilUtc is not { } until || now.ToUniversalTime() < until);

    /// <summary>
    /// Splits <paramref name="items"/> into the visible ones and the snoozed ones, and returns the marks to keep (the ones still
    /// holding a listed notice) with the keys whose snooze ended, which the caller makes unread again.
    /// </summary>
    public static SnoozeSplit Split(IReadOnlyList<NotificationItem> items, IReadOnlyList<SnoozeMark> marks, DateTime now)
    {
        var visible = new List<NotificationItem>();
        var snoozed = new List<NotificationItem>();
        var keep = new List<SnoozeMark>();
        var woken = new List<string>();
        var byKey = marks.GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.Last());
        foreach (var item in items)
        {
            if (byKey.TryGetValue(item.Key, out var mark))
            {
                if (Holds(mark, item, now))
                {
                    snoozed.Add(item);
                    keep.Add(mark);
                    continue;
                }
                woken.Add(item.Key);
            }
            visible.Add(item);
        }
        return new SnoozeSplit(visible, snoozed, keep, woken);
    }

    /// <summary>"Until tomorrow 08:00", "Until Monday 08:00" or "Until it changes".</summary>
    public static string UntilText(SnoozeMark? mark)
    {
        if (mark?.UntilUtc is not { } until) return "Until it changes";
        var local = DateTime.SpecifyKind(until, DateTimeKind.Utc).ToLocalTime();
        return $"Until {local.ToString("ddd", CultureInfo.CurrentCulture)} {local.ToString("HH:mm", CultureInfo.CurrentCulture)}";
    }
}

/// <summary>The result of <see cref="NotificationSnooze.Split"/>.</summary>
public sealed record SnoozeSplit(IReadOnlyList<NotificationItem> Visible, IReadOnlyList<NotificationItem> Snoozed,
    List<SnoozeMark> Marks, IReadOnlyList<string> Woken);
