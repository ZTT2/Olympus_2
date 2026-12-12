using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.OfflinePack;

/// <summary>One site of the next working day and the state of its offline pack on this computer.</summary>
public sealed record OfflineReadinessSite(int SiteId, string SiteName, DateTime? PreparedAt, bool IsReady, string Summary)
{
    public bool IsPrepared => PreparedAt is not null;

    /// <summary>"North Clinic ready", "Cedar Ridge: not prepared", "Cedar Ridge: incomplete (floor maps missing…)".</summary>
    public string Text => !IsPrepared ? $"{SiteName}: not prepared"
        : IsReady ? $"{SiteName} ready · {PreparedAt!.Value:yyyy-MM-dd HH:mm}"
        : $"{SiteName}: incomplete · {PreparedAt!.Value:yyyy-MM-dd HH:mm}";
}

/// <summary>
/// The offline readiness indicator (SHL.16): the sites of the account's next working day (its tasks linked to a site or unit on that
/// day: visits, retests, tests due), each with its offline pack's state (shared block #24, <see cref="OfflinePacks.Last"/>), and
/// Prepare Offline Packs for all of them. No cache and no provider of its own: the packs and their providers are the offline pack's.
/// </summary>
public static class OfflineReadiness
{
    /// <summary>The day after <paramref name="today"/>, skipping Saturday and Sunday.</summary>
    public static DateTime NextWorkingDay(DateTime today)
    {
        var day = today.Date.AddDays(1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        return day;
    }

    /// <summary>The account's tasks on <paramref name="day"/> that are linked to a site (by their site or their unit's site).</summary>
    public static List<CalendarTask> SiteTasks(User me, DateTime day) =>
        CalendarTaskRepository.GetTasksForDay(day, me)
            .Where(t => t.AssignedUserId == me.UserId && (t.SiteId ?? t.UnitSiteId) is not null && !t.IsCompleted)
            .ToList();

    /// <summary>The sites of the account's tasks on <paramref name="day"/>, each with its offline pack's state; staff accounts only.</summary>
    public static List<OfflineReadinessSite> Sites(User? me, DateTime day)
    {
        if (me is null || !ClientAccess.CanEdit(me)) return [];
        var siteIds = SiteTasks(me, day).Select(t => (t.SiteId ?? t.UnitSiteId)!.Value).Distinct().ToList();
        var visible = ClientAccess.VisibleSiteIds(me);
        return siteIds
            .Where(id => visible is null || visible.Contains(id))
            .Select(id => (Id: id, Site: EquipmentManager.GetSite(id)))
            .Where(x => x.Site is not null)
            .Select(x =>
            {
                var last = OfflinePacks.Last(x.Id);
                return new OfflineReadinessSite(x.Id, x.Site!.Name.TextOr("Site"), last?.PreparedAt, last?.IsReady ?? false, last?.Summary ?? "");
            })
            .OrderBy(s => s.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>The pack's scope for a site on a day: its units in service and their modalities (as the Site Workspace builds it).</summary>
    public static OfflinePackScope ScopeFor(int siteId, string siteName, DateTime day)
    {
        var units = EquipmentManager.GetUnitsOfSite(siteId);
        return new OfflinePackScope(siteId, siteName,
            units.Where(u => u.id is not null && !u.IsRetired).Select(u => u.id!.Value).ToList(),
            units.Select(u => u.Modality).OfType<string>().Distinct().ToList(), day);
    }
}
