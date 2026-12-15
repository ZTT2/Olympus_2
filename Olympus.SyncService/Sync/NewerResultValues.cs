using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Sync;

/// <summary>
/// What an app from before catalogue 67 drops when it saves a test: the measurement uncertainty (Q40) and the missing feature (Q11) of a
/// result, which live inside the <c>InputData</c> JSON of <c>TestResults</c>. Children are replaced whole, so only the service can see it.
/// The narrow rule (not <see cref="SyncSchema.MinimumPushVersion"/>): a change that keeps them, and every test without them, goes on.
/// </summary>
internal static class NewerResultValues
{
    /// <summary>The catalogue version whose apps know the values.</summary>
    public const int Since = 67;

    private static readonly string[] Keys = [":uncertainty", ":missingFeature"];

    /// <summary>True when a result of the stored test holds one of the values and the pushed results no longer do.</summary>
    public static bool Dropped(TableDef table, JsonObject? stored, JsonObject? pushedChildren)
    {
        if (table.Name != "TestSessions" || stored is null || pushedChildren?["TestResults"] is not JsonArray pushed) return false;
        var before = Held(SyncPayload.Children(stored)?["TestResults"] as JsonArray);
        return before.Count > 0 && !before.IsSubsetOf(Held(pushed));
    }

    private static HashSet<string> Held(JsonArray? results)
    {
        var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in (results ?? []).OfType<JsonObject>())
        {
            if (Text(result["InputData"]) is not { } inputs || !Keys.Any(k => inputs.Contains(k, StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                if (JsonNode.Parse(inputs) is not JsonObject values) continue;
                foreach (var (key, value) in values)
                    if (Text(value) is { Length: > 0 } && Keys.Contains(key, StringComparer.OrdinalIgnoreCase)) held.Add($"{Text(result["TestID"])}\n{key}");
            }
            catch (JsonException)
            {
                // Not JSON: no app reads values from it.
            }
        }

        return held;
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
}
