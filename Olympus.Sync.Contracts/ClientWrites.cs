using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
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
/// first link names must belong to the record the second names (a QC check of the same unit). <see cref="NameColumn"/>: a
/// column holding the account's name as text, which the sync service sets to the account's display name on accept.
/// <see cref="OwnLink"/>: the record the link names must have the column naming the client account itself (a file on the
/// account's own message). <see cref="StampColumn"/>: a date column the sync service sets to its own time (UTC, <see cref="ClientWrites.Stamp"/>) on
/// accept, so the date of an answer is never the client's clock.
/// </summary>
public sealed record ClientWriteRule(
    string Table,
    ClientWriteKind Kind,
    IReadOnlyList<string> Columns,
    string? Before = null,
    string? After = null,
    string? OwnColumn = null,
    bool TechnologistOnly = false,
    (string Link, string Parent)? SameParent = null,
    string? NameColumn = null,
    (string Link, string Column)? OwnLink = null,
    string? StampColumn = null)
{
    public bool Allows(string column) => Columns.Contains(column, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The allow-list of what a client account may write (D305; the user, 2026-12-08: "each limited to the client's own sites and
/// checked by the sync service"). Every other write by a client account is refused, by the app (<c>ClientAccess</c>) and by the
/// sync service on push (<c>forbidden</c>, as for the administrator-only tables of D297). On top of each rule: the record's site
/// (directly or through its unit or session) must be one of the account's own sites, every link the client sets must point at
/// a live record of that site (or at the account itself), every required link of the record points at a live record, an
/// update is of a record the account can see, the values pass <see cref="ValueProblem"/>, and a client account never deletes
/// these records.
/// </summary>
public static class ClientWrites
{
    /// <summary>A request's or a QC record's state values. Acknowledged: the practice saw the request and will plan it (D309).</summary>
    public const string Open = "Open", Acknowledged = "Acknowledged", Scheduled = "Scheduled", Declined = "Declined", Withdrawn = "Withdrawn";

    /// <summary>Who wrote a message (D309): someone of the practice (staff) or someone of the site (a client account).</summary>
    public const string PracticeSide = "Practice", SiteSide = "Site";

    /// <summary>What a conversation is about (D309): a free message, a client request, or a follow-up the site was told about.</summary>
    public const string MessageConversation = "Message", RequestConversation = "Request", FollowUpConversation = "FollowUp";

    /// <summary>The longest subject and message text a client may write (characters).</summary>
    public const int MaxSubjectLength = 200, MaxBodyLength = 10_000;

    /// <summary>The longest note a client writes with a visit answer, and the longest requested document's name (characters).</summary>
    public const int MaxNoteLength = 2_000, MaxLabelLength = 200;

    /// <summary>A site's visit answer to a planned visit (BRD.17): the visit suits the site, or the site asks to move it.</summary>
    public const string VisitConfirmed = "Confirmed", VisitMoveAsked = "Asked to move";

    /// <summary>The columns that hold a file inside the row (<c>{"blob": base64}</c>), as <c>Table.Column</c> (D309).</summary>
    private static readonly FrozenSet<string> FileColumns = new[] { "MessageAttachments.Data" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the column holds a file inside the row (<c>{"blob": base64}</c>): a client may send a file only there.</summary>
    public static bool IsFileColumn(string table, string column) => FileColumns.Contains(table + "." + column);

    /// <summary>
    /// How much one client account may add in a day (the last 24 hours), by table (D309): rows, and for files their total size in
    /// bytes. A table not listed has no daily limit.
    /// </summary>
    public static IReadOnlyDictionary<string, (int Rows, long Bytes)> DailyLimits { get; } =
        new Dictionary<string, (int Rows, long Bytes)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Conversations"] = (50, long.MaxValue),
            ["Messages"] = (200, long.MaxValue),
            ["MessageReads"] = (2_000, long.MaxValue),
            ["MessageAttachments"] = (50, 50L * 1024 * 1024),
            ["VisitAnswers"] = (50, long.MaxValue),
            ["ClientRequests"] = (100, long.MaxValue),
            ["UnitDownMarks"] = (50, long.MaxValue),
            ["VisitRatings"] = (50, long.MaxValue),
            [FetalDoseWrites.Table] = (20, long.MaxValue),
        };

    /// <summary>
    /// True when <paramref name="fileName"/> is a plain file name (no folder, no ".."): a message may carry a file of any type
    /// (Zack, 2026-12-11: "dont block any file types"); the size limit is the in-row file limit (<see cref="SyncPayload.MaxBlobColumnBytes"/>).
    /// </summary>
    public static bool IsAllowedAttachment(string? fileName) =>
        !string.IsNullOrWhiteSpace(fileName) && fileName.Length <= 255 && fileName.IndexOfAny(['/', '\\', ':', '\0']) < 0
        && fileName.Trim() is { Length: > 0 } trimmed && trimmed is not ("." or "..");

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

        // #41, Q29, Q76, Q48: requests and unit changes, unit down marks, visit ratings.
        .. SiteReportWrites.Rules,
        // B3.08: the patient and exams of the account's own fetal dose request.
        .. FetalDoseWrites.Rules,
        // #41: withdraw your own open or acknowledged request.
        new("ClientRequests", ClientWriteKind.Update, ["Status"],
            Before: "Status IN ('" + Open + "', '" + Acknowledged + "')",
            After: "Status = '" + Withdrawn + "'",
            OwnColumn: "CreatedByUserID"),

        // Messages (item 30, D309): start a conversation with the practice about the site, a request or a told follow-up; write in a
        // conversation of the site; mark your own reads (read receipts); attach a file to your own message. Insert only.
        new("Conversations", ClientWriteKind.Insert,
            ["SiteID", "Subject", "Kind", "RequestID", "TestIssueID", "StartedByUserID", "StartedByName", "StartedDate"],
            After: "Subject IS NOT NULL AND ((Kind = '" + MessageConversation + "' AND RequestID IS NULL AND TestIssueID IS NULL) " +
                   "OR (Kind = '" + RequestConversation + "' AND RequestID IS NOT NULL AND TestIssueID IS NULL) " +
                   "OR (Kind = '" + FollowUpConversation + "' AND TestIssueID IS NOT NULL AND RequestID IS NULL))",
            OwnColumn: "StartedByUserID", NameColumn: "StartedByName"),
        new("Messages", ClientWriteKind.Insert,
            ["ConversationID", "Side", "Body", "SentByUserID", "SentByName", "SentDate", "UnitID", "ReportDeliveryID"],
            After: "Side = '" + SiteSide + "' AND Body IS NOT NULL AND SentDate IS NOT NULL",
            OwnColumn: "SentByUserID", NameColumn: "SentByName"),
        new("MessageReads", ClientWriteKind.Insert, ["MessageID", "UserID", "ReaderName", "ReadDate"],
            After: "ReadDate IS NOT NULL",
            OwnColumn: "UserID", NameColumn: "ReaderName"),
        new("MessageAttachments", ClientWriteKind.Insert, ["MessageID", "FileName", "Data", "AddedDate"],
            After: "FileName IS NOT NULL AND Data IS NOT NULL AND AddedDate IS NOT NULL",
            OwnLink: ("MessageID", "SentByUserID")),

        // BRD.17: confirm a planned visit of the site, or ask to move it (preferred days and a note). Insert only: the newest answer
        // is the one shown.
        new("VisitAnswers", ClientWriteKind.Insert,
            ["TaskID", "VisitDate", "Answer", "PreferredFrom", "PreferredTo", "Note", "AnsweredByUserID", "AnsweredByName", "AnsweredDate"],
            After: "AnsweredDate IS NOT NULL AND VisitDate IS NOT NULL AND (Answer = '" + VisitMoveAsked + "' OR (Answer = '" + VisitConfirmed + "' " +
                   "AND PreferredFrom IS NULL AND PreferredTo IS NULL AND Note IS NULL))",
            OwnColumn: "AnsweredByUserID", NameColumn: "AnsweredByName", StampColumn: "AnsweredDate"),

        // MSG.04: send a document the practice asked for. The file is on the account's own message in the item's conversation
        // (the sync service checks it); once, until staff ask again.
        new("RequestedDocuments", ClientWriteKind.Update, ["AttachmentID", "ProvidedByUserID", "ProvidedByName", "ProvidedDate"],
            Before: "AttachmentID IS NULL AND ProvidedDate IS NULL",
            After: "AttachmentID IS NOT NULL AND ProvidedDate IS NOT NULL",
            OwnColumn: "ProvidedByUserID", NameColumn: "ProvidedByName", StampColumn: "ProvidedDate"),

        // #39: a site technologist adds a Daily QC record, which waits for a physicist's review.
        new("QcRecords", ClientWriteKind.Insert,
            ["CheckID", "UnitID", "PerformedDate", "PerformedBy", "ResultValue", "Status", "Notes", "ReviewState", "EnteredByUserID"],
            After: "ReviewState = '" + AwaitingReview + "' AND Status IN ('Pass', 'Fail', 'Recorded') AND PerformedDate IS NOT NULL",
            OwnColumn: "EnteredByUserID", TechnologistOnly: true, SameParent: ("CheckID", "UnitID"), NameColumn: "PerformedBy"),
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

        // Every column the client sets has the shape of its kind: a plain value, a link ({"uid": …}) only in a link column, a file
        // ({"blob": …}) only in a file column. Anything else would slip past the value checks below.
        foreach (var column in rule.Columns)
            if (ShapeProblem(rule.Table, column, written[column]) is { } shape) return shape;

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

    /// <summary>
    /// Null when <paramref name="node"/> is a value the column may hold: null, a plain text, number or true/false in a plain
    /// column, <c>{"uid": text}</c> in a link column, <c>{"blob": base64}</c> in a file column (<see cref="IsFileColumn"/>).
    /// </summary>
    public static string? ShapeProblem(string table, string column, JsonNode? node)
    {
        if (node is null) return null;
        var isLink = SyncSchema.Find(table)?.Column(column) is { Kind: ColumnKind.Link };
        var isFile = IsFileColumn(table, column);
        var ok = node switch
        {
            JsonObject { Count: 1 } o when isLink => o["uid"] is JsonValue u && u.GetValueKind() == JsonValueKind.String,
            JsonObject { Count: 1 } o when isFile => o["blob"] is JsonValue b && b.GetValueKind() == JsonValueKind.String,
            JsonValue v when !isLink && !isFile =>
                v.GetValueKind() is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False,
            _ => false
        };
        return ok ? null : $"{column} is not a value a client may write";
    }

    /// <summary>Dates a client writes for something that has happened: never later than tomorrow (clock skew allowed).</summary>
    private static readonly FrozenSet<string> EventDates =
        new[] { "AcknowledgedDate", "ClientResponseDate", "CreatedDate", "PerformedDate", "StartedDate", "SentDate", "ReadDate", "AddedDate",
                "AnsweredDate", "ProvidedDate", "MarkedDate", "ReceivedDate", "RatedDate", "ModifiedDate", "ExamDate", "PatientBirthDate" }
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Text a client writes with a length limit (characters).</summary>
    private static readonly (string Column, int Max)[] TextLimits = [("Subject", MaxSubjectLength), ("Body", MaxBodyLength)];

    /// <summary>Dates a client writes for something planned (a request's preferred days): any real date.</summary>
    private static readonly FrozenSet<string> PlanDates = new[] { "PreferredFrom", "PreferredTo", "EventDate" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>A date a client writes and the date it may not be before (the stored one, or another the client writes).</summary>
    private static readonly (string Earlier, string Later)[] DateOrder =
        [("SentDate", "AcknowledgedDate"), ("NotifiedDate", "ClientResponseDate"), ("PreferredFrom", "PreferredTo")];

    /// <summary>Numbers a client writes (a QC record's value: QC values are numbers; a pass/fail check has none).</summary>
    private static readonly FrozenSet<string> Numbers = new[] { "ResultValue", "Stars", "GestationalWeeks" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>A date as written: an ISO date (<c>yyyy-MM-dd</c>, optionally with a time) that parses, else null.</summary>
    public static DateTime? ParseDate(string? text) =>
        text is { Length: >= 10 } && text[4] == '-' && text[7] == '-' && (text.Length == 10 || text[10] is 'T' or ' ')
        && text[..10].Remove(7, 1).Remove(4, 1).All(char.IsAsciiDigit)
        && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    /// <summary>
    /// The value part of a rule: every date column the client may set is an ISO date that parses; a date of something that
    /// happened (<see cref="EventDates"/>) is no later than tomorrow by <paramref name="now"/> (UTC, clock skew allowed); an
    /// acknowledgement is not before the report was sent, an answer not before the site was told, a last preferred day not
    /// before the first; and a QC value is a number. <paramref name="row"/> is the record as it would be written (an update:
    /// merged over the stored one). Returns null when allowed, else the reason.
    /// </summary>
    public static string? ValueProblem(ClientWriteRule rule, JsonObject row, DateTimeOffset now)
    {
        var latest = now.UtcDateTime.Date.AddDays(1);
        foreach (var column in rule.Columns)
        {
            if (row[column] is not JsonValue value) continue;
            var isEvent = EventDates.Contains(column);
            if (isEvent || PlanDates.Contains(column))
            {
                if (ParseDate(value.TryGetValue<string>(out var text) ? text : null) is not { } date) return $"{column} is not a date";
                if (isEvent && date.Date > latest) return $"{column} is in the future";
            }
            if (Numbers.Contains(column) && !IsNumber(value)) return $"{column} is not a number";
        }
        foreach (var column in rule.Columns)
            if (ShapeProblem(rule.Table, column, row[column]) is { } shape) return shape;
        foreach (var (column, max) in TextLimits)
        {
            if (!rule.Allows(column)) continue;
            if (row[column] is not JsonValue text) return $"{column} is empty";
            if (!text.TryGetValue<string>(out var s) || s.Trim().Length == 0) return $"{column} is empty";
            if (s.Length > max) return $"{column} is longer than {max} characters";
        }
        if (string.Equals(rule.Table, "VisitAnswers", StringComparison.OrdinalIgnoreCase)
            && row["Note"] is JsonValue note && note.TryGetValue<string>(out var noteText) && noteText.Length > MaxNoteLength)
            return $"Note is longer than {MaxNoteLength} characters";
        if (SiteReportWrites.ValueProblem(rule.Table, row) is { } report) return report;
        if (FetalDoseWrites.ValueProblem(rule.Table, row) is { } fetal) return fetal;
        // A preferred day of a visit answer is not in the past (yesterday allowed for time zones), as the app checks.
        if (string.Equals(rule.Table, "VisitAnswers", StringComparison.OrdinalIgnoreCase))
            foreach (var column in PlanDates)
                if (DateOf(row, column) is { } planned && planned.Date < now.UtcDateTime.Date.AddDays(-1)) return $"{column} is in the past";
        if (rule.Allows("FileName") && !IsAllowedAttachment(row["FileName"] is JsonValue f && f.TryGetValue<string>(out var name) ? name : null))
            return "the file name is not a plain file name";
        foreach (var column in rule.Columns.Where(c => IsFileColumn(rule.Table, c)))
            if (row[column] is not JsonObject { Count: 1 } file || file["blob"] is not JsonValue blob || !blob.TryGetValue<string>(out _))
                return $"{column} is not a file";
        if (SyncPayload.LargestBlobBytes(row, null) > SyncPayload.MaxBlobColumnBytes) return "the file is larger than the file limit";
        foreach (var (earlier, later) in DateOrder)
        {
            if (!rule.Allows(later) || DateOf(row, later) is not { } after || DateOf(row, earlier) is not { } before) continue;
            if (after.Date < before.Date) return $"{later} is before {earlier}";
        }
        return null;
    }

    private static DateTime? DateOf(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var text) ? ParseDate(text) : null;

    private static bool IsNumber(JsonValue value) =>
        value.TryGetValue<double>(out var d) ? double.IsFinite(d)
        : value.TryGetValue<long>(out _) || value.TryGetValue<decimal>(out _)
          || (value.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && double.IsFinite(p));

    /// <summary>An account's display name: "First Last", falling back to the username (as <c>User.DisplayName</c> in the app).</summary>
    public static string DisplayName(string? firstName, string? lastName, string? username)
    {
        var name = string.Join(" ", new[] { firstName, lastName }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return name.Length > 0 ? name : username ?? string.Empty;
    }

    /// <summary>A date the sync service or the app stamps (<see cref="ClientWriteRule.StampColumn"/>): UTC, the same on every computer.</summary>
    public static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>The display name of a <c>Users</c> row (synced columns).</summary>
    public static string DisplayName(JsonObject userRow) =>
        DisplayName(Text(userRow, "FirstName"), Text(userRow, "LastName"), Text(userRow, "Username"));

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
