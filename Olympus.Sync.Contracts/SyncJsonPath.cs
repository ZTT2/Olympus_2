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

    /// <summary>
    /// <paramref name="json"/> with every string value <paramref name="path"/> names replaced by <paramref name="map"/> of it
    /// (a nested JSON string is rewritten and stored back as a string). JSON that doesn't parse, and values that aren't
    /// strings, are left as they are; <paramref name="json"/> comes back unchanged when nothing was replaced.
    /// </summary>
    public static string? Map(string? json, string path, Func<string, string> map)
    {
        var parts = path.Split('|');
        foreach (var part in parts) Segments(part);
        return MapAt(json, parts, 0, map);
    }

    private static string? MapAt(string? json, string[] parts, int index, Func<string, string> map)
    {
        if (string.IsNullOrWhiteSpace(json)) return json;
        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException) { return json; }

        var changed = false;
        foreach (var (owner, name, value) in Slots(root, Segments(parts[index]), 0).ToList())
        {
            var next = index == parts.Length - 1 ? map(value) : MapAt(value, parts, index + 1, map);
            if (next is null || next == value) continue;
            switch (owner)
            {
                case JsonObject o: o[name!] = next; break;
                case JsonArray a: a[int.Parse(name!, System.Globalization.CultureInfo.InvariantCulture)] = next; break;
            }
            changed = true;
        }

        return changed ? root!.ToJsonString() : json;
    }

    /// <summary>Where each string the path names sits: its object (with the property name) and its value.</summary>
    private static IEnumerable<(JsonNode Owner, string? Name, string Value)> Slots(JsonNode? node, string[] segments, int i)
    {
        var each = segments[i].EndsWith("[*]", StringComparison.Ordinal);
        var name = each ? segments[i][..^3] : segments[i];
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(name, out var child)) yield break;
        var last = i == segments.Length - 1;
        if (!each)
        {
            if (last)
            {
                if (child is JsonValue v && v.TryGetValue<string>(out var text)) yield return (obj, name, text);
                yield break;
            }
            foreach (var slot in Slots(child, segments, i + 1)) yield return slot;
            yield break;
        }

        if (child is not JsonArray array) yield break;
        for (var k = 0; k < array.Count; k++)
        {
            if (last)
            {
                if (array[k] is JsonValue v && v.TryGetValue<string>(out var text)) yield return (array, k.ToString(System.Globalization.CultureInfo.InvariantCulture), text);
                continue;
            }
            foreach (var slot in Slots(array[k], segments, i + 1)) yield return slot;
        }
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
