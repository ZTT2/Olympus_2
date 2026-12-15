using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The Uids a visit reminder (Q65) gets on the practice's computers: its conversation and its message take a Uid worked out from the visit's Uid and
/// its day, so two computers that both send the reminder write the same records. A client account never writes a record under such a Uid: it could
/// otherwise claim it first and keep the reminder from going out. A visit that moved is covered for a week either side of its day.
/// </summary>
public static class VisitReminderUids
{
    public const string Prefix = "visit-reminder:";
    private const int DaysEitherSide = 7;

    /// <summary>True when <paramref name="uid"/> is the Uid of the reminder record of <paramref name="table"/> (Messages or Conversations) for a visit of the site.</summary>
    public static bool IsReserved(IRowStore rows, string siteUid, string table, string uid) => IsReserved(rows.LiveOfSite("CalendarTasks", siteUid), table, uid);

    public static bool IsReserved(IReadOnlyList<StoredRow> siteTasks, string table, string uid)
    {
        if (table is not ("Messages" or "Conversations")) return false;
        foreach (var task in siteTasks)
        {
            if (JsonNode.Parse(task.Payload)?["row"]?["StartAt"] is not JsonValue start || !start.TryGetValue<string>(out var text)
                || ClientWrites.ParseDate(text) is not { } at) continue;
            for (var day = -DaysEitherSide; day <= DaysEitherSide; day++)
                if (uid == SyncUid.Deterministic(table, Prefix + task.Uid + ":" + at.AddDays(day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) return true;
        }

        return false;
    }
}
