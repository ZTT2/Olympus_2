using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// What a client account tells the practice about its units and visits (QoL D2), as values and <see cref="ClientWriteRule"/>s: a unit change
/// (Q29, a <c>ClientRequests</c> row), a unit marked down or back (Q76, a <c>UnitDownMarks</c> row) and a visit rating (Q48, a
/// <c>VisitRatings</c> row). A client only reports: none of these rows changes a unit, its status or a due date.
/// </summary>
public static class SiteReportWrites
{
    /// <summary>The kinds of a reported unit change (Q29).</summary>
    public const string UnitAdded = "Unit added", UnitRemoved = "Unit removed", UnitReplaced = "Unit replaced";

    /// <summary>Staff made the reported change in Olympus (Q29).</summary>
    public const string Accepted = "Accepted";

    public static bool IsUnitChange(string? kind) => kind is UnitAdded or UnitRemoved or UnitReplaced;

    /// <summary>A site's marks on a unit (Q76).</summary>
    public const string Down = "Down", Back = "Back";

    /// <summary>The practice's answers to a mark (Q76): the unit is down (staff set it out of service), it is not down, it is in use again.</summary>
    public const string Confirmed = "Confirmed", NotDown = "Not down", Returned = "Returned";

    /// <summary>The longest values of a reported unit (characters).</summary>
    public const int MaxUnitTextLength = 100;

    /// <summary>A visit rating (Q48): the longest line of text, and how long the contact may change it.</summary>
    public const int MaxCommentLength = 500, RatingDays = 7;

    private const string NoNewUnit = "Modality IS NULL AND Make IS NULL AND Model IS NULL AND SerialNumber IS NULL AND Room IS NULL";
    private const string NewUnit = "Modality IS NOT NULL AND Make IS NOT NULL AND Model IS NOT NULL";

    public static IReadOnlyList<ClientWriteRule> Rules { get; } =
    [
        // #41: ask for a visit or a retest (a retest may name the follow-up it is for, D309). Q29: report a unit added, removed or replaced.
        // B3.08: ask for a fetal dose estimate (the patient is in the account's own FetalDoseRequests row, never here).
        new("ClientRequests", ClientWriteKind.Insert,
            ["SiteID", "UnitID", "Kind", "PreferredFrom", "PreferredTo", "Note", "Status", "CreatedByUserID", "CreatedByName", "CreatedDate", "TestIssueID",
             "Modality", "Make", "Model", "SerialNumber", "Room", "EventDate"],
            After: "Status IN ('" + ClientWrites.Open + "', '" + ClientWrites.Withdrawn + "') AND (" +
                   "(Kind IN ('Visit', 'Retest') AND (Kind = 'Visit' OR UnitID IS NOT NULL) AND (Kind = 'Retest' OR TestIssueID IS NULL) AND " + NoNewUnit + " AND EventDate IS NULL) " +
                   "OR (TestIssueID IS NULL AND PreferredFrom IS NULL AND PreferredTo IS NULL AND EventDate IS NOT NULL AND (" +
                   "(Kind = '" + UnitAdded + "' AND UnitID IS NULL AND " + NewUnit + ") " +
                   "OR (Kind = '" + UnitRemoved + "' AND UnitID IS NOT NULL AND " + NoNewUnit + ") " +
                   "OR (Kind = '" + UnitReplaced + "' AND UnitID IS NOT NULL AND " + NewUnit + "))) " +
                   "OR " + FetalDoseWrites.RequestRule + ")",
            OwnColumn: "CreatedByUserID", NameColumn: "CreatedByName"),

        // Q76: mark a unit down, or back, with a reason. Insert only: the newest mark counts, and staff answer with their own rows.
        new("UnitDownMarks", ClientWriteKind.Insert, ["UnitID", "Kind", "Note", "MarkedByUserID", "MarkedByName", "MarkedDate", "ReceivedDate"],
            After: "Kind IN ('" + Down + "', '" + Back + "') AND MarkedDate IS NOT NULL AND (Kind = '" + Back + "' OR Note IS NOT NULL)",
            OwnColumn: "MarkedByUserID", NameColumn: "MarkedByName", StampColumn: "ReceivedDate"),

        // Q48: rate a visit once, after acknowledging one of its reports; change the stars and the line for 7 days.
        new("VisitRatings", ClientWriteKind.Insert, ["SiteID", "SessionID", "VisitDate", "Stars", "Comment", "RatedByUserID", "RatedByName", "RatedDate"],
            After: "SessionID IS NOT NULL AND VisitDate IS NOT NULL AND " + StarsRule,
            OwnColumn: "RatedByUserID", NameColumn: "RatedByName", StampColumn: "RatedDate"),
        new("VisitRatings", ClientWriteKind.Update, ["Stars", "Comment", "ModifiedDate"],
            Before: "RatedDate IS NOT NULL", After: StarsRule,
            OwnColumn: "RatedByUserID", StampColumn: "ModifiedDate"),
    ];

    private const string StarsRule = "Stars IN ('1', '2', '3', '4', '5')";

    /// <summary>Null when the values of these rows are ones a client may write, else the reason (<see cref="ClientWrites.ValueProblem"/> calls it).</summary>
    public static string? ValueProblem(string table, JsonObject row)
    {
        if (string.Equals(table, "ClientRequests", StringComparison.OrdinalIgnoreCase) && IsUnitChange(Text(row, "Kind")))
        {
            foreach (var column in new[] { "Make", "Model", "SerialNumber", "Room" })
                if (row[column] is not null && (Text(row, column) is not { } text || text.Trim().Length == 0 || text.Length > MaxUnitTextLength))
                    return $"{column} is empty or longer than {MaxUnitTextLength} characters";
            if (row["Modality"] is not null && (Text(row, "Modality") is not { } modality || !ModalityNames.All.Contains(modality))) return "Modality is not one of Olympus";
            if (TooLong(row, "Note", ClientWrites.MaxNoteLength)) return "Note is too long";
        }

        if (string.Equals(table, "UnitDownMarks", StringComparison.OrdinalIgnoreCase))
        {
            if (Text(row, "Kind") == Down && string.IsNullOrWhiteSpace(Text(row, "Note"))) return "Note is empty";
            if (TooLong(row, "Note", ClientWrites.MaxNoteLength)) return "Note is too long";
        }

        if (string.Equals(table, "VisitRatings", StringComparison.OrdinalIgnoreCase) && TooLong(row, "Comment", MaxCommentLength)) return "Comment is too long";
        return null;
    }

    private static bool TooLong(JsonObject row, string column, int max) => row[column] is not null && (Text(row, column) is not { } text || text.Length > max);

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
