using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>
/// The account's choice of notification kinds (Settings › Notifications, SET-09): each kind can be left out of the bell and,
/// separately, out of the daily summary. Kinds are stored by name, so a stored list survives a new kind being added.
/// </summary>
public static class NotificationKinds
{
    /// <summary>The notifications whose kind is not in <paramref name="leftOut"/> (names of <see cref="NotificationKind"/>).</summary>
    public static IReadOnlyList<NotificationItem> Keep(IReadOnlyList<NotificationItem> items, IReadOnlyCollection<string>? leftOut)
    {
        if (leftOut is not { Count: > 0 }) return items;
        var set = leftOut.ToHashSet(StringComparer.Ordinal);
        return items.Where(i => !set.Contains(i.Kind.ToString())).ToList();
    }

    /// <summary>Adds or removes <paramref name="kind"/> from a stored list of left-out kinds.</summary>
    public static void Set(List<string> leftOut, NotificationKind kind, bool shown)
    {
        ArgumentNullException.ThrowIfNull(leftOut);
        leftOut.RemoveAll(k => k == kind.ToString());
        if (!shown) leftOut.Add(kind.ToString());
    }
}
