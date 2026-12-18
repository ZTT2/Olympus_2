using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Sync;

/// <summary>
/// What an older app drops when it saves a test: the measurement uncertainty (Q40) and the missing feature (Q11) of a result (before
/// catalogue 67), and its authority verdicts (regulatory limits, before catalogue 80), which live inside the <c>InputData</c> JSON of <c>TestResults</c>. Children are replaced whole, so only the service can see it.
/// The narrow rule (not <see cref="SyncSchema.MinimumPushVersion"/>): a change that keeps them, and every test without them, goes on.
/// </summary>
internal static class NewerResultValues
{
    /// <summary>The newest catalogue version whose apps know every value.</summary>
    public const int Since = 80;

    /// <summary>Each value's key and the catalogue version from which apps know it.</summary>
    private static readonly Dictionary<string, int> KeysSince = new(StringComparer.OrdinalIgnoreCase)
    {
        [":uncertainty"] = 67, [":missingFeature"] = 67, [":verdicts"] = 80
    };

    private static readonly string[] Keys = [.. KeysSince.Keys];

    /// <summary>
    /// The newest catalogue version among the values that a result of the stored test holds and the pushed results no longer do, when the pushing
    /// data is from before it (<paramref name="version"/>); null when nothing such was dropped.
    /// </summary>
    public static int? Dropped(TableDef table, JsonObject? stored, JsonObject? pushedChildren, int version)
    {
        if (version >= Since || table.Name != "TestSessions" || stored is null || pushedChildren?["TestResults"] is not JsonArray pushed) return null;
        var before = Held(SyncPayload.Children(stored)?["TestResults"] as JsonArray);
        before.ExceptWith(Held(pushed));
        var lost = before.Select(h => KeysSince[h[(h.LastIndexOf('\n') + 1)..]]).Where(since => since > version).ToList();
        return lost.Count == 0 ? null : lost.Max();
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
