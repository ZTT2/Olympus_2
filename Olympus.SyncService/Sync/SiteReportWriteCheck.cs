using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The service's extra checks on what a site tells the practice (QoL D2). A unit down mark (Q76) is only ever added: a client account writes Down and
/// Back (<see cref="SiteReportWrites.Rules"/>), a staff account its answer in its own name, never a site's mark. A visit rating (Q48) belongs to
/// a visit with an acknowledged report, is one per visit and contact, and changes for 7 days after the service received it; staff, administrators too, write none.
/// </summary>
public static class SiteReportWriteCheck
{
    public const string Marks = "UnitDownMarks", Ratings = "VisitRatings";

    public static bool Covers(string table) =>
        string.Equals(table, Marks, StringComparison.OrdinalIgnoreCase) || string.Equals(table, Ratings, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the staff account may write <paramref name="merged"/>: its own answer to a site's mark, or a record sent back unchanged.</summary>
    public static bool AllowsStaff(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows, DateTimeOffset now)
    {
        if (account.UserUid is not { } me || rows is null) return false;
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload)) return true;
        if (stored is not null || !string.Equals(table.Name, Marks, StringComparison.OrdinalIgnoreCase)) return false;
        var row = SyncPayload.Row(merged);
        if (Text(row, "Kind") is not (SiteReportWrites.Confirmed or SiteReportWrites.NotDown or SiteReportWrites.Returned)) return false;
        if (SyncPayload.LinkUid(row, "MarkedByUserID") != me || rows.Find(me) is not { Deleted: false } user) return false;
        if (ClientWrites.ParseDate(Text(row, "MarkedDate")) is null || Text(row, "Note") is { Length: > ClientWrites.MaxNoteLength }) return false;
        row["MarkedByName"] = ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject()));
        row["ReceivedDate"] = ClientWrites.Stamp(now);
        return true;
    }

    /// <summary>The part of a client's visit rating that its rule can't say: the visit, its acknowledged report and the 7 days.</summary>
    public static bool AllowsRating(JsonObject row, JsonObject? before, IRowWriter rows, DateTimeOffset now)
    {
        if (!IsWholeStars(row["Stars"])) return false;
        if (before is not null)
            return DateTimeOffset.TryParse(Text(before, "RatedDate"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var rated)
                   && now - rated <= TimeSpan.FromDays(SiteReportWrites.RatingDays);

        if (Text(row, "VisitDate") is not { Length: 10 } visit || ClientWrites.ParseDate(visit) is null) return false;
        if (SyncPayload.LinkUid(row, "SessionID") is not { } sessionUid || rows.Find(sessionUid) is not { Deleted: false, Table: "TestSessions" } session) return false;
        // The site of that test, by the record that stays when it was merged (Q72): the natural key is the site, so each other Uid of the same
        // site would take a rating of its own. One that the contact gave before the merge still counts.
        if (SyncPayload.LinkUid(row, "SiteID") is not { } site || session.SiteUid != site) return false;
        if (SyncPayload.LinkUid(row, "RatedByUserID") is not { } by || rows.LiveNaming(Ratings, null, "RatedByUserID", [by]).Select(rows.Find).OfType<StoredRow>()
                .Any(r => r.SiteUid == site && Text(SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject()), "VisitDate") == visit && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject()), "SiteID") != site)) return false;
        if (Text(SyncPayload.Row(JsonNode.Parse(session.Payload)!.AsObject()), "TestDate") is not { Length: >= 10 } tested || tested[..10] != visit) return false;
        return rows.ChildStubs(sessionUid, "ReportDeliveries", "AcknowledgedDate").Any(d => !string.IsNullOrWhiteSpace(d[0]));
    }

    private static bool IsWholeStars(JsonNode? node) => node is JsonValue v && v.TryGetValue<long>(out var stars) && stars is >= 1 and <= 5;

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
