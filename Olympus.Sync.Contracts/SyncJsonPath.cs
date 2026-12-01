using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The JSON paths of a <see cref="ColumnKind.JsonPaths"/> column (design OLY-19 F12): where file paths sit inside a JSON
/// value. <c>$.A.B</c> names a property; <c>$.Items[*].ImagePath</c> names a property of each element of an array;
/// <c>$.FloorplanData|$.UnderlayPath</c> reads the string at the left as JSON of its own and the path at the right inside it.
/// </summary>
public static class SyncJsonPath
{
    /// <summary>The string values <paramref name="path"/> names in <paramref name="json"/>. Missing, null and non-string
    /// values are skipped; text that isn't JSON names none. Throws <see cref="FormatException"/> for a malformed path.</summary>
    public static IReadOnlyList<string> Values(string? json, string path)
    {
        var parts = path.Split('|');
        foreach (var part in parts) Segments(part);   // a malformed path fails even when the JSON is empty
        var results = new List<string>();
        Collect(json, parts, 0, results);
        return results;
    }

    private static void Collect(string? json, string[] parts, int index, List<string> results)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return; }

        foreach (var node in Walk(root, Segments(parts[index]), 0))
        {
            if (node is not JsonValue value || !value.TryGetValue<string>(out var text)) continue;
            if (index == parts.Length - 1) results.Add(text);
            else Collect(text, parts, index + 1, results);
        }
    }

    private static string[] Segments(string path)
    {
        if (!path.StartsWith("$.", StringComparison.Ordinal) || path.Length == 2)
            throw new FormatException($"A sync JSON path starts with \"$.\" and names a property: \"{path}\".");
        var segments = path[2..].Split('.');
        if (segments.Any(s => s.Length == 0 || s == "[*]"))
            throw new FormatException($"A sync JSON path has an empty step: \"{path}\".");
        return segments;
    }

    private static IEnumerable<JsonNode?> Walk(JsonNode? node, string[] segments, int i)
    {
        if (i == segments.Length)
        {
            yield return node;
            yield break;
        }

        var each = segments[i].EndsWith("[*]", StringComparison.Ordinal);
        var name = each ? segments[i][..^3] : segments[i];
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(name, out var child)) yield break;
        if (!each)
        {
            foreach (var found in Walk(child, segments, i + 1)) yield return found;
            yield break;
        }

        if (child is not JsonArray array) yield break;
        foreach (var element in array)
        foreach (var found in Walk(element, segments, i + 1))
            yield return found;
    }
}
