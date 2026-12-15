using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The accounts that held a test session's draft (<c>TestSessions.DraftHolders</c>, Q69): their Uids with a space between, set when the
/// draft is handed to a colleague or the name on the test changes to or from an account's. None of them reviews the test (D306), so the
/// list only grows: handing the draft back does not make a former holder independent, and the sync service puts back what a push
/// leaves out (<see cref="Union"/>) without refusing it or changing who wins. The Uids are the accounts' synced ones, the same
/// on every installation. The list is a column of the session, so a signature locks it with the rest of the record; it is not part
/// of <see cref="ReviewContent"/>, and a session without one reads as before.
/// </summary>
public static class DraftHolders
{
    public const string Table = "TestSessions";
    public const string Column = "DraftHolders";

    /// <summary>The most holders the sync service keeps for one test session.</summary>
    public const int Most = 50;

    public static IReadOnlyList<string> Parse(string? stored) =>
        stored?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList() ?? [];

    /// <summary>The stored list with <paramref name="uids"/> added, the earliest holder first; null when nobody ever held it but its author.</summary>
    public static string? With(string? stored, IEnumerable<string?> uids)
    {
        var all = Parse(stored).Concat(uids.OfType<string>().Where(u => u.Length > 0)).Distinct(StringComparer.Ordinal).ToList();
        return all.Count == 0 ? null : string.Join(' ', all);
    }

    public static IReadOnlyList<string> Of(JsonObject row) => Parse(Text(row, Column));

    /// <summary>
    /// The holders the sync service keeps when <paramref name="written"/> (the merged session) replaces <paramref name="stored"/>: the
    /// stored ones as they are, then the written ones that <paramref name="isAccount"/> knows as a live account, at most
    /// <see cref="Most"/>. With nothing to add the column stays exactly as stored, absent too, so a signed record keeps its hash.
    /// </summary>
    public static void Union(JsonObject written, JsonObject? stored, Func<string, bool> isAccount)
    {
        var held = stored is null ? [] : Of(stored);
        var added = Of(written).Except(held, StringComparer.Ordinal).Take(Most * 4).Where(isAccount).Take(Math.Max(0, Most - held.Count)).ToList();
        if (added.Count > 0) written[Column] = string.Join(' ', held.Concat(added));
        else if (stored is null)
        {
            if (Of(written).Count > 0) written[Column] = null;
        }
        else if (stored.TryGetPropertyValue(Column, out var before)) written[Column] = before?.DeepClone();
        else written.Remove(Column);
    }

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
