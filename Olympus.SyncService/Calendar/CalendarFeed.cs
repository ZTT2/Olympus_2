using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.Sync.Contracts.Calendar;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Calendar;

/// <summary>
/// One account's calendar feed (BRD.19, D328): its open calendar tasks with a date (planned visits and other tasks assigned to
/// it), from 30 days back to a year ahead, as an iCalendar file. Each entry carries only the task's name, its times and its site's
/// name and address: never the description, notes, checklist, units or anything about a patient. Task times are the practice's
/// clock times, so they are written as floating times (the calendar shows them as they are). The entry's UID is the task's sync
/// Uid, so a calendar that reads the feed again moves the entry instead of adding a copy.
/// </summary>
public static class CalendarFeed
{
    public const int DaysBack = 30;
    public const int DaysAhead = 366;

    /// <summary>The feed for the account (an empty calendar for an account with no <c>Users</c> record yet).</summary>
    public static string Build(IRowStore store, Account account, DateTimeOffset now)
    {
        var events = account.UserUid is { } userUid ? Events(store, userUid, now.UtcDateTime.Date) : [];
        return IcsWriter.Build(events, now.UtcDateTime, "Olympus: " + account.Username);
    }

    /// <summary>The account's entries, in start order.</summary>
    public static List<IcsEvent> Events(IRowStore store, string userUid, DateTime today)
    {
        var first = today.AddDays(-DaysBack);
        var last = today.AddDays(DaysAhead);
        var sites = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var unitSites = new Dictionary<string, string>(StringComparer.Ordinal);
        var events = new List<IcsEvent>();
        foreach (var row in store.LiveRows("CalendarTasks"))
        {
            if (Parse(row.Payload) is not { } task || SyncPayload.LinkUid(task, "AssignedUserID") != userUid) continue;
            if (Flag(task, "IsCompleted") || !Flag(task, "IsScheduled", whenMissing: true)) continue;
            if (Time(task, "StartAt") is not { } start || Time(task, "EndAt") is not { } end) continue;
            if (end.Date < first || start.Date > last) continue;
            var allDay = start.TimeOfDay == TimeSpan.Zero && end.TimeOfDay == TimeSpan.Zero && end > start;
            var name = Text(task, "Name") ?? "Task";
            var siteUid = SyncPayload.LinkUid(task, "SiteID") ?? UnitSite(store, SyncPayload.LinkUid(task, "UnitID"), unitSites);
            if (ArchivedSites.Is(store.Find, siteUid)) continue;   // the plans of an archived site (Q75) wait until it is restored
            events.Add(new IcsEvent(row.Uid + "@olympus", start, end, allDay, name, Location(store, siteUid, sites), Floating: true));
        }

        return events.OrderBy(e => e.Start).ToList();
    }

    private static string? UnitSite(IRowStore store, string? unitUid, Dictionary<string, string> cache)
    {
        if (unitUid is null) return null;
        if (cache.TryGetValue(unitUid, out var known)) return known;
        var site = store.Find(unitUid) is { Deleted: false } unit ? unit.SiteUid : null;
        if (site is not null) cache[unitUid] = site;
        return site;
    }

    /// <summary>"Providence Imaging, 1 Main St, Anchorage AK": the site's name and address, no more.</summary>
    private static string? Location(IRowStore store, string? siteUid, Dictionary<string, JsonObject> cache)
    {
        if (siteUid is null) return null;
        if (!cache.TryGetValue(siteUid, out var site))
        {
            if (store.Find(MergedRecords.Resolve(store.Find, siteUid)) is not { Deleted: false } row || Parse(row.Payload) is not { } payload) return null;
            cache[siteUid] = site = payload;
        }

        var place = string.Join(" ", new[] { Text(site, "State"), Text(site, "ZIP") }.Where(s => s is not null));
        var parts = new[] { Text(site, "SiteName"), Text(site, "AddressLine1"), Text(site, "City"), place.Length == 0 ? null : place }
            .Where(s => s is not null);
        var text = string.Join(", ", parts);
        return text.Length == 0 ? null : text;
    }

    private static JsonObject? Parse(string payload)
    {
        try
        {
            return JsonNode.Parse(payload) is JsonObject stored ? SyncPayload.Row(stored) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.ToString().Trim() is { Length: > 0 } text ? text : null;

    private static bool Flag(JsonObject row, string column, bool whenMissing = false) =>
        Text(row, column) is not { } text ? whenMissing : text is "1" or "true" or "True";

    private static DateTime? Time(JsonObject row, string column) =>
        Text(row, column) is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? DateTime.SpecifyKind(time, DateTimeKind.Unspecified)
            : null;
}
