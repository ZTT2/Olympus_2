using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>Whether a client write adds a new record or changes columns of one the service already holds.</summary>
public enum ClientWriteKind
{
    Insert,
    Update
}

/// <summary>
/// One thing a client account may write (D305). <see cref="Columns"/> are the only columns it may set; every other column of
/// the record must stay as the service holds it (an update) or be empty (an insert). <see cref="Before"/> is the condition the
/// stored record must meet (an update), <see cref="After"/> the condition the record must meet once written.
/// <see cref="OwnColumn"/> is a link to <c>Users</c> that must name the client account itself. <see cref="TechnologistOnly"/>:
/// only a client account marked "Can enter Daily QC" (<c>Users.CanEnterDailyQc</c>). <see cref="SameParent"/>: the record the
/// first link names must belong to the record the second names (a QC check of the same unit).
/// </summary>
public sealed record ClientWriteRule(
    string Table,
    ClientWriteKind Kind,
    IReadOnlyList<string> Columns,
    string? Before = null,
    string? After = null,
    string? OwnColumn = null,
    bool TechnologistOnly = false,
    (string Link, string Parent)? SameParent = null)
{
    public bool Allows(string column) => Columns.Contains(column, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The allow-list of what a client account may write (D305; the user, 2026-12-08: "each limited to the client's own sites and
/// checked by the sync service"). Every other write by a client account is refused, by the app (<c>ClientAccess</c>) and by the
/// sync service on push (<c>forbidden</c>, as for the administrator-only tables of D297). On top of each rule: the record's site
/// (directly or through its unit or session) must be one of the account's own sites, every link the client sets must point at
/// a live record of that site (or at the account itself), and a client account never deletes these records.
/// </summary>
public static class ClientWrites
{
    /// <summary>A request's or a QC record's state values.</summary>
    public const string Open = "Open", Scheduled = "Scheduled", Declined = "Declined", Withdrawn = "Withdrawn";

    public const string AwaitingReview = "Awaiting review";

    /// <summary>The client's answers to a follow-up.</summary>
    public const string ServiceBooked = "Service booked", Fixed = "Fixed";

    public static IReadOnlyList<ClientWriteRule> Rules { get; } =
    [
        // #18: acknowledge a sent report, once.
        new("ReportDeliveries", ClientWriteKind.Update, ["AcknowledgedDate"],
            Before: "SentDate IS NOT NULL AND AcknowledgedDate IS NULL",
            After: "AcknowledgedDate IS NOT NULL"),

        // #40: answer an open follow-up the site was told about (never resolve it).
        new("TestIssues", ClientWriteKind.Update, ["ClientResponse", "ClientResponseDate", "ClientResponseNote", "ClientResponseBy"],
            Before: "SessionID IS NOT NULL AND NotifiedDate IS NOT NULL AND ResolvedDate IS NULL",
            After: "ClientResponse IN ('" + ServiceBooked + "', '" + Fixed + "') AND ClientResponseDate IS NOT NULL",
            OwnColumn: "ClientResponseBy"),

        // #41: ask for a visit or a retest, then withdraw your own open request.
        new("ClientRequests", ClientWriteKind.Insert,
            ["SiteID", "UnitID", "Kind", "PreferredFrom", "PreferredTo", "Note", "Status", "CreatedByUserID", "CreatedByName", "CreatedDate"],
            After: "Kind IN ('Visit', 'Retest') AND (Kind = 'Visit' OR UnitID IS NOT NULL) AND Status IN ('" + Open + "', '" + Withdrawn + "')",
            OwnColumn: "CreatedByUserID"),
        new("ClientRequests", ClientWriteKind.Update, ["Status"],
            Before: "Status = '" + Open + "'",
            After: "Status = '" + Withdrawn + "'",
            OwnColumn: "CreatedByUserID"),

        // #39: a site technologist adds a Daily QC record, which waits for a physicist's review.
        new("QcRecords", ClientWriteKind.Insert,
            ["CheckID", "UnitID", "PerformedDate", "PerformedBy", "ResultValue", "Status", "Notes", "ReviewState", "EnteredByUserID"],
            After: "ReviewState = '" + AwaitingReview + "' AND Status IN ('Pass', 'Fail', 'Recorded') AND PerformedDate IS NOT NULL",
            OwnColumn: "EnteredByUserID", TechnologistOnly: true, SameParent: ("CheckID", "UnitID")),
    ];

    private static readonly FrozenSet<string> TableNames = Rules.Select(r => r.Table).ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when client accounts may write some records of the table (under a rule).</summary>
    public static bool Covers(string table) => TableNames.Contains(table);

    /// <summary>The rule for this kind of write to the table, or null (refused).</summary>
    public static ClientWriteRule? Find(string table, ClientWriteKind kind) =>
        Rules.FirstOrDefault(r => string.Equals(r.Table, table, StringComparison.OrdinalIgnoreCase) && r.Kind == kind);

    /// <summary>The <c>Users</c> column that marks a client account as a site technologist (set by administrators only).</summary>
    public const string TechnologistColumn = "CanEnterDailyQc";

    /// <summary>True when a <c>Users</c> row (synced columns) marks the account as a site technologist.</summary>
    public static bool IsTechnologist(JsonObject? userRow) =>
        userRow?[TechnologistColumn] is JsonValue v
        && (v.TryGetValue<long>(out var l) ? l != 0
            : v.TryGetValue<double>(out var d) ? d != 0
            : v.TryGetValue<bool>(out var b) ? b
            : v.TryGetValue<string>(out var s) && s.Trim() is "1" or "true" or "True");

    /// <summary>
    /// The column part of a rule (no sites, no links): every column outside <see cref="ClientWriteRule.Columns"/> is unchanged
    /// (an update: equal to <paramref name="stored"/>) or empty (an insert), the stored record meets <see cref="ClientWriteRule.Before"/>
    /// and the written one <see cref="ClientWriteRule.After"/>, and <see cref="ClientWriteRule.OwnColumn"/> names
    /// <paramref name="userUid"/>. Rows are a record's synced columns (links as <c>{"uid": …}</c>). Returns null when allowed,
    /// else the reason.
    /// </summary>
    public static string? ColumnProblem(ClientWriteRule rule, JsonObject written, JsonObject? stored, string? userUid)
    {
        if (userUid is null) return "the account has no synced user record";
        if (rule.Kind == ClientWriteKind.Update && stored is null) return "there is no record to change";
        if (rule.Kind == ClientWriteKind.Insert && stored is not null) return "the record already exists";

        var names = written.Select(p => p.Key).Concat(stored?.Select(p => p.Key) ?? []).Distinct(StringComparer.Ordinal);
        foreach (var column in names)
        {
            if (rule.Allows(column)) continue;
            var now = SyncPayload.Canonical(written[column]);
            if (rule.Kind == ClientWriteKind.Insert ? now != "null" : now != SyncPayload.Canonical(stored![column]))
                return $"the column {column} may not be set by a client account";
        }

        if (rule.Before is { } before && !RowPredicate.Parse(before).Matches(stored!)) return "the record is not in a state a client may change";
        if (rule.After is { } after && !RowPredicate.Parse(after).Matches(written)) return "the values are not ones a client may write";
        if (rule.OwnColumn is { } own && SyncPayload.LinkUid(written, own) != userUid) return $"{own} must name the client account itself";
        return null;
    }
}
