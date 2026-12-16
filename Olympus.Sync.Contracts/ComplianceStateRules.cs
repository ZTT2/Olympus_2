using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// How a version made on an older base meets the state and done columns of the compliance tables (<see cref="ComplianceWrites.StateColumns"/>). The service and the desktop
/// (<i>Use This Version</i>) use the same rule: a state only moves forward through its list of values; a column that was empty takes the sender's value; a blank, an earlier state
/// or another value never takes back what is set. So a "Done" that a person set on an old copy is not dropped, and a stale edit of a note does not reopen anything.
/// </summary>
public static class ComplianceStateRules
{
    /// <summary>
    /// Puts the stored value back into <paramref name="incoming"/> wherever the stored one wins. Companion columns (dates, names, reasons) follow the sender when one state column of the table
    /// moved forward. True when <paramref name="incoming"/> changed.
    /// </summary>
    public static bool Merge(string table, JsonObject incoming, JsonObject stored, JsonObject? basePayload = null)
    {
        if (!ComplianceWrites.StateColumns.TryGetValue(table, out var columns)) return false;
        var forward = columns.Any(c => Ranked(table, c) && Rank(table, c, incoming[c]) > Rank(table, c, stored[c]) && !IsEmpty(incoming[c]));
        var changed = false;
        foreach (var column in columns)
        {
            if (Same(incoming[column], stored[column])) continue;
            if (basePayload is not null)
            {
                // A value the sender did not change (it is the one in its own base) is an old copy's: the stored one stays, whatever its place in the list, and also when it is empty. So a reopening is not closed again by a copy that never saw it.
                if (Same(incoming[column], basePayload[column])) { incoming[column] = stored[column]?.DeepClone(); changed = true; continue; }
                // A value the sender changed on purpose: a column without a place in a list (a date, a name, a reason) takes it, also when it is now empty (a reopening); a step back in a list is a deliberate reopening and wins.
                if (!Ranked(table, column)) continue;
                if (!IsEmpty(incoming[column]) && Rank(table, column, incoming[column]) < Rank(table, column, stored[column])) continue;
            }

            if (IsEmpty(stored[column])) continue;   // nothing set yet: the sender's value is the first
            var takeIncoming = Ranked(table, column)
                ? !IsEmpty(incoming[column]) && Rank(table, column, incoming[column]) > Rank(table, column, stored[column])
                : forward && !IsEmpty(incoming[column]);
            if (takeIncoming) continue;
            incoming[column] = stored[column]?.DeepClone();
            changed = true;
        }

        return changed;
    }

    private static bool Same(JsonNode? a, JsonNode? b) => IsEmpty(a) && IsEmpty(b) || JsonNode.DeepEquals(a, b);

    private static bool IsEmpty(JsonNode? value) => value is null || value is JsonValue v && v.TryGetValue<string>(out var text) && text.Length == 0;

    private static bool Ranked(string table, string column) => ComplianceWrites.Values.ContainsKey($"{table}.{column}");

    /// <summary>The place of the value in its list; -1 for a blank, -2 for a value the list does not hold.</summary>
    private static int Rank(string table, string column, JsonNode? value)
    {
        if (IsEmpty(value)) return -1;
        var list = ComplianceWrites.Values[$"{table}.{column}"];
        return value is JsonValue v && v.TryGetValue<string>(out var text) ? Array.FindIndex(list, x => string.Equals(x, text, StringComparison.OrdinalIgnoreCase)) is var i and >= 0 ? i : -2 : -2;
    }
}
