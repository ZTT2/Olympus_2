using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The content hash a peer review approves (D306): what the reviewer looked at in a test session, taken from the session's sync
/// payload (<see cref="SyncPayload"/>), so the desktop (from its local rows, through the sync translator) and the sync service
/// (from the stored record) compute the same value. It covers the unit, test date, status, overall result and notes, and every
/// result row (readings, Not performed, notes) and instrument; not the version stamps (<c>ModifiedDate</c>, <c>Version</c>),
/// the signature or the physicist's name. A review row stores it in <c>TestReviews.ContentHash</c>; a session is signed only
/// while the newest approval's hash is the session's hash now, so any change of content clears the approval whatever the
/// author's clock says.
/// </summary>
public static class ReviewContent
{
    /// <summary>The session columns the hash covers.</summary>
    public static IReadOnlyList<string> SessionColumns { get; } = ["UnitID", "TestDate", "Status", "OverallResult", "Notes"];

    /// <summary>
    /// Session columns added after the hash form was fixed: each counts only when it has a value, so the hash of a session without
    /// one is the same as before and earlier approvals stay valid (TST.06 room conditions).
    /// </summary>
    public static IReadOnlyList<string> OptionalSessionColumns { get; } = ["RoomConditions", "PhysicistCall"];

    /// <summary>The child tables the hash covers, whole.</summary>
    public static IReadOnlyList<string> ChildTables { get; } = ["TestResults", "TestSessionInstruments"];

    /// <summary>The prefix of a hash of this form, so a stamp of another form never matches.</summary>
    public const string Prefix = "c1:";

    /// <summary>
    /// The content hash of a test session's payload (<c>{"row": …, "children": …}</c>). Child rows are taken in canonical order,
    /// so the order an installation reads them in (by its own row IDs) does not count.
    /// </summary>
    public static string Hash(JsonObject sessionPayload)
    {
        var row = SyncPayload.Row(sessionPayload);
        var children = SyncPayload.Children(sessionPayload);
        var content = new JsonObject();
        foreach (var column in SessionColumns) content[column] = row[column]?.DeepClone();
        foreach (var column in OptionalSessionColumns)
            if (row[column] is { } value && !(value.GetValueKind() == System.Text.Json.JsonValueKind.String && string.IsNullOrEmpty(value.GetValue<string>())))
                content[column] = value.DeepClone();
        foreach (var table in ChildTables)
        {
            IEnumerable<string> rows = children?[table] is JsonArray array ? array.Select(SyncPayload.Canonical).Order(StringComparer.Ordinal) : [];
            content[table] = new JsonArray(rows.Select(r => JsonNode.Parse(r)).ToArray());
        }

        return Prefix + SyncPayload.Hash(content);
    }
}
