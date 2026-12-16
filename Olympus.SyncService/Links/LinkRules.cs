using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Links;

/// <summary>What the page of an engineer's link shows of the unit: nothing of the practice's own notes, names or other follow-ups.</summary>
public sealed record LinkUnit(string? Uid, string? SiteUid, string Site, string Make, string Model, string Serial, string Room)
{
    /// <summary>"Providence · GE Revolution CT · S/N 123 · Room 2".</summary>
    public string Label => string.Join(" · ", new[] { Site, $"{Make} {Model}".Trim(), Serial.Length == 0 ? "" : "S/N " + Serial, Room.Length == 0 ? "" : "Room " + Room }.Where(t => t.Length > 0));
}

/// <summary>
/// When an expiring link works (Q87, Q91), judged from the service's own rows at every use and for the list, never by the app: the
/// practice setting is on, the link is not revoked, answered, past its end or from before a restore, the account that made it is staff
/// and can sign in, and its record is still what it was made for.
/// </summary>
public static class LinkRules
{
    private static readonly string SettingUid = SyncUid.Deterministic("AppSettings", ExpiringLinks.SettingKey);

    public static bool IsOn(Func<string, StoredRow?> find) => OnSince(find) is not null;

    /// <summary>
    /// The change number with which the practice setting was turned on; null while it is off. A link works only under the one it was made
    /// under, so turning the setting off ends every link for good, also when it is turned on again.
    /// </summary>
    public static long? OnSince(Func<string, StoredRow?> find) =>
        find(SettingUid) is { Deleted: false, Table: "AppSettings" } setting && ExpiringLinks.IsOnValue(Text(RowOf(setting), "Value")) ? setting.Seq : null;

    /// <summary>Why the link has ended (<see cref="LinkEnd"/>); null while it works.</summary>
    public static string? EndOf(ExpiringLinkRow link, Func<string, StoredRow?> find, Account? maker, string restoreId, DateTimeOffset now)
    {
        if (link.RevokedAt is not null) return LinkEnd.Revoked;
        if (link.UsedAt is not null) return LinkEnd.Answered;
        if (now >= link.ExpiresAt) return LinkEnd.Expired;
        if (link.RestoreId != restoreId) return LinkEnd.Restored;
        if (link.Opens >= ExpiringLinks.MaxOpens || link.FileOpens >= ExpiringLinks.MaxOpens) return LinkEnd.OpenedTooOften;
        if (RecordProblem(link.Purpose, link.RecordUid, link.RecordMark, find) is { } gone) return gone;
        if (!MayMake(maker, now)) return LinkEnd.MakerEnded;
        return OnSince(find) == link.SettingSeq ? null : LinkEnd.Off;
    }

    /// <summary>An administrator or physicist that can sign in now; an account that must choose a new password can't until it has.</summary>
    public static bool MayMake(Account? account, DateTimeOffset now) =>
        account is not null && account.CanSignIn(now) && !account.PasswordChangeRequired && AccessLevel.IsStaff(account.AccessLevel);

    /// <summary>Why the record can't have the link: deleted, a report that is not signed or not the one the link was made for, a follow-up that is resolved or about another test, unit or site.</summary>
    public static string? RecordProblem(string purpose, string recordUid, string? mark, Func<string, StoredRow?> find)
    {
        if (find(recordUid) is not { Deleted: false } record || record.Table != TableOf(purpose)) return LinkEnd.RecordGone;
        if (purpose == ExpiringLinks.Report) return ReportMark(record) is { } now && (mark is null || mark == now) ? null : LinkEnd.ReportChanged;
        if (Text(RowOf(record), "ResolvedDate") is not null) return LinkEnd.FollowUpResolved;
        return mark is null || mark == FollowUpMark(record, find) ? null : LinkEnd.FollowUpMoved;
    }

    /// <summary>What the record of a new link is marked with, so that the link ends when it becomes another thing.</summary>
    public static string? MarkOf(string purpose, StoredRow record, Func<string, StoredRow?> find) =>
        purpose == ExpiringLinks.Report ? ReportMark(record) : FollowUpMark(record, find);

    /// <summary>What identifies a follow-up for an engineer: its test, its unit and the unit's site. A note, a severity or a date may change.</summary>
    private static string FollowUpMark(StoredRow issue, Func<string, StoredRow?> find)
    {
        var unit = UnitOf(issue, find);
        return new JsonArray(Text(RowOf(issue), "TestName"), unit?.Uid, unit?.SiteUid).ToJsonString();
    }

    public static string TableOf(string purpose) => purpose == ExpiringLinks.Report ? "TestSessions" : "TestIssues";

    /// <summary>
    /// What identifies a signed report: the hash of the signed test session with its results, without the list of who held its draft. Null
    /// for one that a client account would not see as a report: not complete, or not signed. An amendment gives another mark.
    /// </summary>
    public static string? ReportMark(StoredRow session)
    {
        var payload = JsonNode.Parse(session.Payload)!.AsObject();
        var row = SyncPayload.Row(payload);
        if (Text(row, "Status") != "Complete" || Text(row, "SignedDate") is null) return null;
        row.Remove("DraftHolders");
        return SyncPayload.Hash(payload);
    }

    /// <summary>The unit of a test session or a follow-up, with the name of the site it stands under now.</summary>
    public static LinkUnit? UnitOf(StoredRow record, Func<string, StoredRow?> find)
    {
        var row = RowOf(record);
        var unitUid = SyncPayload.LinkUid(row, "UnitID");
        foreach (var column in (string[])["SessionID", "VerificationID", "QcRecordID"])
            if (unitUid is null && SyncPayload.LinkUid(row, column) is { } via && find(via) is { Deleted: false } on) unitUid = SyncPayload.LinkUid(RowOf(on), "UnitID");
        if (unitUid is null || find(MergedRecords.Resolve(find, unitUid)) is not { Deleted: false, Table: "Units" } unit) return null;
        var fields = RowOf(unit);
        var site = unit.SiteUid is { } siteUid && find(siteUid) is { Deleted: false } s ? RowOf(s) : new JsonObject();
        return new LinkUnit(unit.Uid, unit.SiteUid, Text(site, "SiteName") ?? Text(site, "FacilityName") ?? "", Text(fields, "Make") ?? "", Text(fields, "Model") ?? "",
            Text(fields, "SerialNumber") ?? "", Text(fields, "Room") ?? "");
    }

    public static JsonObject RowOf(StoredRow row) => SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());

    /// <summary>The text of a column, trimmed; null when it is empty.</summary>
    public static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.ToString().Trim() is { Length: > 0 } text ? text : null;
}
