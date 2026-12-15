using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The accounts that held a test session's draft (<c>TestSessions.DraftHolders</c>, Q69): their Uids with a space between, set when the
/// draft is handed to a colleague or the name on the test changes to or from an account's. None of them reviews the test (D306), so the
/// list only grows: handing the draft back does not make a former holder independent. The Uids are the accounts' synced ones, the same
/// on every installation. The list is a column of the session, so a signature locks it with the rest of the record; it is not part
/// of <see cref="ReviewContent"/>, and a session without one reads as before.
/// </summary>
public static class DraftHolders
{
    public const string Table = "TestSessions";
    public const string Column = "DraftHolders";

    public static IReadOnlyList<string> Parse(string? stored) =>
        stored?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList() ?? [];

    /// <summary>The stored list with <paramref name="uids"/> added, the earliest holder first; null when nobody ever held it but its author.</summary>
    public static string? With(string? stored, IEnumerable<string?> uids)
    {
        var all = Parse(stored).Concat(uids.OfType<string>().Where(u => u.Length > 0)).Distinct(StringComparer.Ordinal).ToList();
        return all.Count == 0 ? null : string.Join(' ', all);
    }

    public static IReadOnlyList<string> Of(JsonObject row) => Parse(Text(row, Column));

    /// <summary>True when <paramref name="written"/> lacks a holder that <paramref name="stored"/> names.</summary>
    public static bool Removes(JsonObject written, JsonObject stored) => Of(stored).Except(Of(written), StringComparer.Ordinal).Any();

    /// <summary>
    /// True when the write puts the name <paramref name="myName"/> on a test session another account started, or takes it off, while
    /// <paramref name="me"/> is not among the holders.
    /// </summary>
    public static bool TakesOverUnnamed(JsonObject written, JsonObject stored, string me, string myName)
    {
        string? now = Text(written, TraineeWrites.PhysicistColumn), before = Text(stored, TraineeWrites.PhysicistColumn);
        return !SameName(now, before) && (SameName(now, myName) || SameName(before, myName))
               && SyncPayload.LinkUid(stored, TraineeWrites.CreatorColumn) != me && !Of(written).Contains(me, StringComparer.Ordinal);
    }

    /// <summary>True when both are the same display name (a blank one is nobody's).</summary>
    public static bool SameName(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
