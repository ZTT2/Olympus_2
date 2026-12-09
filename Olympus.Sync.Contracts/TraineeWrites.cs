using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// What a supervised trainee account may write besides its own education work (D306; Zack, 2026-12-08: trainees test under a
/// supervisor, "only a physicist can sign"). A trainee with a supervisor (<c>Users.SupervisorID</c>) may write test sessions
/// (<c>TestSessions</c> with its <c>TestResults</c> and <c>TestSessionInstruments</c>) as a physicist does, except anything that
/// signs one or changes a signed one, and may add a review request of its own to its supervisor (<c>TestReviews</c>). It never
/// deletes these records. The desktop checks the same in <c>ClientAccess.EnsureCanTest</c> and <c>TestReviews</c>; the sync
/// service checks it again on push (<c>TraineeWriteCheck</c>), as it does the client writes of <see cref="ClientWrites"/>.
/// </summary>
public static class TraineeWrites
{
    /// <summary>The signature columns of a test session: a trainee never sets them.</summary>
    public static IReadOnlyList<string> SignatureColumns { get; } = ["SignedBy", "SignedCredentials", "SignedDate"];

    /// <summary>The test session states a trainee writes.</summary>
    public static IReadOnlyList<string> SessionStates { get; } = ["Draft", "Complete"];

    /// <summary>A review request's state, the only one a trainee writes.</summary>
    public const string Requested = "Requested";

    /// <summary>The <c>Users</c> column naming a trainee's supervisor.</summary>
    public const string SupervisorColumn = "SupervisorID";

    /// <summary>The <c>TestSessions</c> link to the account that started the test: a trainee changes only its own sessions.</summary>
    public const string CreatorColumn = "CreatedByUserID";

    /// <summary>The <c>TestSessions</c> column naming who tested: on a trainee's write, the trainee's display name.</summary>
    public const string PhysicistColumn = "Physicist";

    private static readonly FrozenSet<string> TableNames = new[] { "TestSessions", "TestReviews" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when a supervised trainee may write some records of the table (under <see cref="Problem"/>).</summary>
    public static bool Covers(string table) => TableNames.Contains(table);

    /// <summary>
    /// Null when a trainee (<paramref name="traineeUid"/>, supervised by <paramref name="supervisorUid"/>) may write
    /// <paramref name="written"/> over <paramref name="stored"/> (a record's synced columns; null for a new record), else the reason.
    /// A test session: no signature column set, the stored one not signed, the state Draft or Complete, started by the trainee
    /// (<see cref="CreatorColumn"/>: a new one names the trainee; only its own is changed, never moved to another unit). A review:
    /// a new row only, State Requested, asked by the trainee of its supervisor, not decided and marked Supervised.
    /// </summary>
    public static string? Problem(string table, JsonObject written, JsonObject? stored, string? traineeUid, string? supervisorUid)
    {
        if (traineeUid is null) return "the account has no synced user record";
        if (supervisorUid is null) return "the trainee has no supervisor";
        if (string.Equals(table, "TestSessions", StringComparison.OrdinalIgnoreCase))
        {
            if (stored is not null && SignatureColumns.Any(c => IsSet(stored[c]))) return "a trainee may not change a signed test session";
            if (SignatureColumns.FirstOrDefault(c => IsSet(written[c])) is { } signed) return $"a trainee may not set {signed}";
            if (Text(written, "Status") is not { } status || !SessionStates.Contains(status, StringComparer.Ordinal))
                return "a trainee writes only Draft and Complete test sessions";
            var creator = SyncPayload.LinkUid(written, CreatorColumn);
            if (stored is null) return creator == traineeUid ? null : "a trainee's new test session names the trainee as its creator";
            if (SyncPayload.LinkUid(stored, CreatorColumn) != traineeUid) return "a trainee changes only the test sessions it started";
            if (creator != traineeUid) return "the creator of a test session does not change";
            if (SyncPayload.Canonical(written["UnitID"]) != SyncPayload.Canonical(stored["UnitID"]))
                return "a trainee does not move a test session to another unit";
            return null;
        }

        if (string.Equals(table, "TestReviews", StringComparison.OrdinalIgnoreCase))
        {
            if (stored is not null) return "a review row is never changed";
            if (Text(written, "State") != Requested) return "a trainee only asks for a review";
            if (SyncPayload.LinkUid(written, "RequestedByUserID") != traineeUid) return "RequestedByUserID must name the trainee itself";
            if (SyncPayload.LinkUid(written, "RequestedToUserID") != supervisorUid) return "a trainee asks its supervisor for the review";
            if (IsSet(written["DecidedDate"])) return "a request is not decided";
            if (SyncPayload.Integer(written, "Supervised") != 1) return "a trainee's request is marked Supervised";
            return null;
        }

        return "a trainee may not write this table";
    }

    private static bool IsSet(JsonNode? node) => node is JsonValue v && !(v.TryGetValue<string>(out var s) && string.IsNullOrWhiteSpace(s));

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
