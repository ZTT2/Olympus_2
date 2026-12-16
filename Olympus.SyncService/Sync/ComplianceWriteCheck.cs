using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of a write to the compliance tables (QoL D4, <see cref="ComplianceWrites"/>). Staff accounts only: a client or trainee
/// account writes none. A physicist's credentials and continuing education entries (Q41) are written and deleted by the account they belong to or by an
/// administrator, and only for a staff account. A staff badge result (Q45) is written and deleted by an administrator or by the site's primary physicist,
/// and its site never changes. A logbook test (Q98) is written by staff for a trainee, from a test session that the trainee started; a signature in the
/// logbook must be the test's own. Every other row is checked for known values (states, kinds, results), valid dates and doses, and a limit on the text.
/// Whatever can't be read is a refusal. Sending back the stored row unchanged is no change, for the accounts that may read the row.
/// </summary>
public static class ComplianceWriteCheck
{
    public static bool Covers(string table) => ComplianceWrites.Covers(table);

    private static bool Is(string table, string name) => string.Equals(table, name, StringComparison.OrdinalIgnoreCase);

    public static bool Allows(Account account, string table, string uid, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || account.UserUid is not { } me || rows is null) return false;
        var administrator = account.AccessLevel == AccessLevel.Administrator;
        var row = SyncPayload.Row(merged);
        if (stored is { Deleted: false } && storedPayload is not null && SyncPayload.Canonical(merged) == SyncPayload.Canonical(storedPayload))
            return MayTouch(account, me, table, stored, rows);
        if (stored is { Deleted: false } && !MayTouch(account, me, table, stored, rows)) return false;
        if (!ValuesFit(table, row)) return false;
        if (!StampsAreOurs(table, row, storedPayload, account, me, rows)) return false;
        // The yearly checks are evidence: after they are written only an administrator changes one (a wrong one gets a correcting check with a note).
        if (stored is { Deleted: false } && Is(table, ComplianceWrites.ApronChecks) && !administrator) return false;

        if (Is(table, ComplianceWrites.Credentials) || Is(table, ComplianceWrites.Education))
        {
            var owner = SyncPayload.LinkUid(row, "UserID");
            if (owner is null || (owner != me && !administrator)) return false;
            if (stored is not null && stored.OwnerUid != owner) return false;
            if (LevelOf(rows, owner) is not { } level || !AccessLevel.IsStaff(level)) return false;
            if (Is(table, ComplianceWrites.Education))
                return Text(row, "Title") is { Length: > 0 } && IsDay(row, "CompletedDate", required: true) && Number(row, "Credits") is { } credits && credits is >= 0 and <= 1000;
            return Text(row, "Title") is { Length: > 0 } && IsDay(row, "IssuedDate") && IsDay(row, "ExpiryDate");
        }

        if (Is(table, ComplianceWrites.Badges))
        {
            var site = SyncPayload.LinkUid(row, "SiteID");
            if (site is null || !ComplianceReadCheck.MayRead(account, site, rows.Find, ComplianceReadCheck.From(rows))) return false;
            // The row keeps the site it was written with (a merged site stays its own Uid in the row), so compare with that, not with the site it stands under now.
            if (stored is not null && stored.Payload is { } storedText && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(storedText)!.AsObject()), "SiteID") is { } wrote && !string.Equals(wrote, site, StringComparison.OrdinalIgnoreCase)) return false;
            if (Text(row, "WearerName") is not { Length: > 0 } || !IsDay(row, "PeriodStart", required: true) || !IsDay(row, "PeriodEnd", required: true)) return false;
            if (Day(row, "PeriodStart")!.Value > Day(row, "PeriodEnd")!.Value) return false;
            return new[] { "DeepMsv", "ShallowMsv", "LensMsv" }.All(c => row[c] is null || (Number(row, c) is { } dose && dose is >= 0 and <= ComplianceWrites.MaxDoseMsv));
        }

        if (Is(table, ComplianceWrites.Logbook)) return LogbookAllowed(me, administrator, row, stored, rows);

        return table switch
        {
            _ when Is(table, ComplianceWrites.ApronItems) => Text(row, "ItemCode") is { Length: > 0 and <= 100 } && IsDay(row, "InServiceDate") && IsDay(row, "RetiredDate"),
            _ when Is(table, ComplianceWrites.ApronChecks) => IsDay(row, "CheckDate", required: true) && Text(row, "Result") is not null && Text(row, "Kind") is not null,
            _ when Is(table, ComplianceWrites.Notices) => Text(row, "Title") is { Length: > 0 } && Text(row, "Make") is { Length: > 0 } && IsDay(row, "NoticeDate") && IsDay(row, "ClosedDate"),
            _ when Is(table, ComplianceWrites.NoticeUnits) => Text(row, "MatchState") is not null && Text(row, "ActionState") is not null && IsDay(row, "ActionDate"),
            _ when Is(table, ComplianceWrites.Training) => Text(row, "PersonName") is { Length: > 0 } && Text(row, "Checklist") is { Length: > 0 }
                                                          && IsDay(row, "TrainedDate", required: true) && IsDay(row, "ExpiresDate") && ExpiryAfterTraining(row),
            _ when Is(table, ComplianceWrites.Inspections) => IsDay(row, "InspectionDate", required: true),
            _ when Is(table, ComplianceWrites.Citations) => Text(row, "Status") is not null && IsDay(row, "ResponseDue") && IsDay(row, "ResponseSentDate") && IsDay(row, "ClosedDate"),
            _ when Is(table, ComplianceWrites.ReviewItems) => Text(row, "State") is not null && IsDay(row, "ReviewedDate"),
            _ => true
        };
    }

    /// <summary>Its own row (credentials, continuing education), or the badge result of a site the account reads; anyone on staff for the rest.</summary>
    private static bool MayTouch(Account account, string me, string table, StoredRow stored, IRowWriter rows)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel)) return false;
        var administrator = account.AccessLevel == AccessLevel.Administrator;
        if (Is(table, ComplianceWrites.Credentials) || Is(table, ComplianceWrites.Education)) return administrator || stored.OwnerUid == me;
        if (Is(table, ComplianceWrites.Badges)) return ComplianceReadCheck.MayRead(account, stored.SiteUid, rows.Find, ComplianceReadCheck.From(rows));
        return true;
    }

    /// <summary>A delete of one of these rows: the same people as a write; a logbook test only by an administrator (it goes with its account).</summary>
    public static bool MayDelete(Account account, string table, StoredRow stored, IRowWriter? rows)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || account.UserUid is not { } me || rows is null) return false;
        if (account.AccessLevel == AccessLevel.Administrator) return true;
        if (Is(table, ComplianceWrites.Logbook) || Evidence.Any(e => Is(table, e))) return false;   // evidence is kept: a correcting line is added instead
        if (Is(table, ComplianceWrites.Badges) && BadgeKept(stored)) return false;   // a reviewed result, or one at the first investigation level of the default limits, goes only with an administrator
        if (Is(table, ComplianceWrites.ApronItems) && rows.LiveNaming(ComplianceWrites.ApronChecks, null, "ItemID", [stored.Uid]).Count > 0) return false;   // an item with checks goes only with an administrator
        return MayTouch(account, me, table, stored, rows);
    }

    /// <summary>A badge result that only an administrator deletes: it was reviewed, or a dose is at 10 % of the default annual limit (50, 150 and 500 mSv) or more. The app judges by the practice's own levels; this is the floor.</summary>
    private static bool BadgeKept(StoredRow stored)
    {
        if (stored.Payload is null) return false;
        var row = SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject());
        if (!string.IsNullOrWhiteSpace(row["ReviewState"]?.ToString())) return true;
        double? Dose(string column) => row[column] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        return Dose("DeepMsv") >= 5 || Dose("LensMsv") >= 15 || Dose("ShallowMsv") >= 50;
    }

    /// <summary>Tables whose lines are evidence: checks, citations, inspections, reviewed places and training. Only an administrator deletes a line.</summary>
    private static readonly string[] Evidence = [ComplianceWrites.ApronChecks, ComplianceWrites.Citations, ComplianceWrites.Inspections, ComplianceWrites.ReviewItems, ComplianceWrites.Training];

    /// <summary>The columns that name who did a thing; a new or changed one must name the account that pushes, so nobody signs for another person.</summary>
    private static readonly (string Table, string Column)[] Stamps =
    [
        (ComplianceWrites.ApronChecks, "CheckedBy"), (ComplianceWrites.NoticeUnits, "ActionBy"), (ComplianceWrites.Badges, "ReviewedBy"),
        (ComplianceWrites.ReviewItems, "ReviewedBy"), (ComplianceWrites.Revisions, "MarkedBy")
    ];

    private static bool StampsAreOurs(string table, JsonObject row, JsonObject? storedPayload, Account account, string me, IRowWriter rows)
    {
        var mine = rows.Find(me) is { Deleted: false } user ? ClientWrites.DisplayName(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())) : account.Username;
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        foreach (var (t, column) in Stamps)
        {
            if (!Is(table, t) || Text(row, column) is not { Length: > 0 } by) continue;
            if (before is not null && Text(before, column) == by) continue;
            if (by == mine || by == account.Username || WasOurName(rows, me, by)) continue;
            row[column] = mine;   // not refused: a rename or a shared computer must not lose honest work; the stamp is the account that pushes
        }

        return true;
    }

    /// <summary>True when the account's own record held this name before (a rename): it stays as a former name.</summary>
    private static bool WasOurName(IRowWriter rows, string me, string name)
    {
        if (rows.HadValue(me, "Username", name)) return true;
        var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 2 && rows.HadValue(me, "FirstName", parts[0]) && rows.HadValue(me, "LastName", parts[1]);
    }

    /// <summary>
    /// True when a logbook line is refused only because its hours are more than the time recorded so far on that test: the time entry may be in the same push, or come in the next
    /// one, so the line waits (Retry) and is not refused for good. The session uid is returned for the answer.
    /// </summary>
    public static string? WaitsForTime(Account account, string table, JsonObject merged, StoredRow? stored, IRowWriter? rows)
    {
        if (!Is(table, ComplianceWrites.Logbook) || rows is null || account.AccessLevel != AccessLevel.Physicist || account.UserUid is not { } me) return null;
        var row = SyncPayload.Row(merged);
        if (Number(row, "Hours") is not { } claimed || Text(row, "SessionUid") is not { } session) return null;
        if (!LogbookAllowed(me, false, row, stored, rows, assumeTimeRecorded: true)) return null;
        return claimed > RecordedHours(rows, session) + 0.01 ? session : null;
    }

    private static bool LogbookAllowed(string me, bool administrator, JsonObject row, StoredRow? stored, IRowWriter rows, bool assumeTimeRecorded = false)
    {
        var trainee = SyncPayload.LinkUid(row, "UserID");
        var sessionUid = Text(row, "SessionUid");
        if (trainee is null || sessionUid is null || LevelOf(rows, trainee) != AccessLevel.Trainee) return false;
        if (stored is not null && (stored.OwnerUid != trainee || Text(SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject()), "SessionUid") != sessionUid)) return false;
        if (rows.Find(sessionUid) is not { Deleted: false } session || !Is(session.Table, "TestSessions")) return false;
        var test = SyncPayload.Row(JsonNode.Parse(session.Payload)!.AsObject());
        if (SyncPayload.LinkUid(test, TraineeWrites.CreatorColumn) != trainee) return false;
        // The line says what the test says: its modality, type and day. Nothing typed.
        var unitRow = SyncPayload.LinkUid(test, "UnitID") is { } unitUid && rows.Find(unitUid) is { Deleted: false } unit ? SyncPayload.Row(JsonNode.Parse(unit.Payload)!.AsObject()) : null;
        var modality = (unitRow is null ? null : Text(unitRow, "Modality")) ?? Text(test, "UnitType");
        if (modality is not null && !string.Equals(modality, Text(row, "Modality"), StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(Text(test, "TestType") ?? "", Text(row, "TestType") ?? "", StringComparison.OrdinalIgnoreCase)) return false;
        if (Day(test, "TestDate") is { } testDay && Day(row, "TestDate") != testDay) return false;
        // A signature in the logbook is the test's own, never typed.
        var signed = Day(row, "SignedDate");
        var testSigned = Day(test, "SignedDate");
        if (signed is null != testSigned is null) return false;
        if (signed is not null && (!string.Equals(Text(row, "SignedBy"), Text(test, "SignedBy"), StringComparison.Ordinal)
                                   || signed != testSigned)) return false;
        if (Text(row, "SignedDate") is not null && signed is null) return false;
        if (!IsDay(row, "TestDate", required: true) || !IsDay(row, "DraftedDate")) return false;
        var hours = Number(row, "Hours");
        if (row["Hours"] is not null && hours is not { } h) return false;
        if (hours is { } value && (value < 0 || value > ComplianceWrites.MaxLogbookHours || Text(row, "HoursSource") is not { Length: > 0 })) return false;
        // Hours are at most the time recorded on that test; more is for an administrator to set.
        if (!assumeTimeRecorded && hours is { } claimed && !administrator && claimed > RecordedHours(rows, sessionUid) + 0.01) return false;
        // Hours need their source, and a source needs hours: no hours are guessed.
        return hours is not null || Text(row, "HoursSource") is null;
    }

    /// <summary>The hours recorded on a test session: the seconds of its live time entries.</summary>
    private static double RecordedHours(IRowWriter rows, string sessionUid) =>
        rows.LiveNaming("TimeEntries", null, "EntityUid", [sessionUid]).Select(rows.Find).OfType<StoredRow>()
            .Select(e => Number(SyncPayload.Row(JsonNode.Parse(e.Payload)!.AsObject()), "Seconds") ?? 0).Sum() / 3600.0;

    private static bool ExpiryAfterTraining(JsonObject row) =>
        Day(row, "ExpiresDate") is not { } expires || Day(row, "TrainedDate") is not { } trained || expires >= trained;

    /// <summary>The state values, kinds and the length of every text column.</summary>
    private static bool ValuesFit(string table, JsonObject row)
    {
        foreach (var (key, node) in row)
            if (node is JsonValue v && v.TryGetValue<string>(out var text) && text.Length > ComplianceWrites.MaxTextLength) return false;
        foreach (var (name, allowed) in ComplianceWrites.Values)
        {
            var dot = name.IndexOf('.');
            if (!string.Equals(name[..dot], table, StringComparison.OrdinalIgnoreCase)) continue;
            if (row.ContainsKey(name[(dot + 1)..]) && !allowed.Contains(Text(row, name[(dot + 1)..]) ?? "", StringComparer.Ordinal)) return false;
        }
        return true;
    }

    private static string? LevelOf(IRowWriter rows, string userUid) =>
        rows.FindHead(userUid) is { Deleted: false, Table: "Users" } && rows.Find(userUid) is { } user
            ? AccessLevel.FromPayload(SyncPayload.Row(JsonNode.Parse(user.Payload)!.AsObject())["AccessLevel"])
            : null;

    /// <summary>The day of a column that holds a day (2026-12-15) or a time (2026-12-15T09:30:00.0000000); anything else is no day.</summary>
    private static DateOnly? Day(JsonObject row, string column) =>
        Text(row, column) is { Length: >= 10 } text && (text.Length == 10 || text[10] is 'T' or ' ')
        && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static bool IsDay(JsonObject row, string column, bool required = false) =>
        Text(row, column) is null ? !required : Day(row, column) is not null;

    private static double? Number(JsonObject row, string column) => row[column] switch
    {
        JsonValue v when v.TryGetValue<double>(out var d) && double.IsFinite(d) => d,
        JsonValue v when v.TryGetValue<long>(out var l) => l,
        JsonValue v when v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && double.IsFinite(p) => p,
        _ => null
    };

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;
}
