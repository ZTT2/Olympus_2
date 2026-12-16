using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// A record's payload as the sync service stores it: the root's synced columns (<c>row</c>, links as <c>{"uid": …}</c>, paths
/// as <c>{"file": …}</c>) and its aggregate children (<c>children</c>, one array per child table in catalogue sort order),
/// with the one canonical form both sides hash (§6.2: the no-op filter and the server's unchanged-payload check).
/// </summary>
public static class SyncPayload
{
    /// <summary>
    /// The stored form of a record: <c>{"row": …, "children": …}</c>. For an aggregate root, <c>children</c> always holds one
    /// array per child table (empty when it has none), so "no children" has one form and one hash; other tables have none.
    /// </summary>
    public static JsonObject Compose(TableDef table, JsonObject row, JsonObject? children)
    {
        var payload = new JsonObject { ["row"] = row.DeepClone() };
        var childTables = SyncSchema.ChildrenOf(table.Name);
        if (childTables.Count == 0 && children is not { Count: > 0 }) return payload;
        var kids = children is null ? new JsonObject() : (JsonObject)children.DeepClone();
        foreach (var child in childTables)
            if (kids[child.Name] is not JsonArray) kids[child.Name] = new JsonArray();
        payload["children"] = kids;
        return payload;
    }

    /// <summary>
    /// The largest file a record may carry inside its row (a BLOB column such as a calendar task attachment's <c>Data</c>):
    /// 10 MB (design §9 item 5, D203). The app refuses larger attachments when they are added; the service refuses a change that
    /// carries one, and the packer holds such a record back as <i>too large</i>.
    /// </summary>
    public const long MaxBlobColumnBytes = 10L * 1024 * 1024;

    /// <summary>The size in bytes of the largest BLOB value (<c>{"blob": base64}</c>) in a row or its children; 0 when none.</summary>
    public static long LargestBlobBytes(JsonObject? row, JsonObject? children)
    {
        long largest = 0;
        void Visit(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o when o.Count == 1 && o["blob"] is JsonValue v && v.TryGetValue<string>(out var text):
                    var padding = text.EndsWith("==", StringComparison.Ordinal) ? 2 : text.EndsWith('=') ? 1 : 0;
                    largest = Math.Max(largest, text.Length / 4L * 3 - padding);
                    break;
                case JsonObject o:
                    foreach (var (_, value) in o) Visit(value);
                    break;
                case JsonArray a:
                    foreach (var item in a) Visit(item);
                    break;
            }
        }

        Visit(row);
        Visit(children);
        return largest;
    }

    public static JsonObject Row(JsonObject payload) => payload["row"] as JsonObject ?? new JsonObject();

    public static JsonObject? Children(JsonObject payload) => payload["children"] as JsonObject;

    /// <summary>
    /// A partial root push (§6.2): the columns the change sends replace the stored ones, the others stay. Children are
    /// replaced a child table at a time when the change sends it (an aggregate is saved whole, empty arrays included); a child table
    /// the change leaves out keeps its stored rows.
    /// </summary>
    public static JsonObject Merge(TableDef table, JsonObject? stored, JsonObject row, JsonObject? children)
    {
        var merged = stored is null ? new JsonObject() : (JsonObject)Row(stored).DeepClone();
        foreach (var (key, value) in row) merged[key] = value?.DeepClone();
        var kids = stored is null ? null : Children(stored)?.DeepClone().AsObject();
        if (kids is null) return Compose(table, merged, children);
        if (children is not null)
            foreach (var (name, rows) in children) kids[name] = rows?.DeepClone();
        return Compose(table, merged, kids);
    }

    /// <summary>JSON with every object's keys in ordinal order and no white space.</summary>
    public static string Canonical(JsonNode? node)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
            Write(writer, node);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Lower-case hex SHA-256 of <see cref="Canonical"/>.</summary>
    public static string Hash(JsonNode? node) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(node))));

    /// <summary>The Uid a link column holds (<c>{"uid": "…"}</c>), or null.</summary>
    public static string? LinkUid(JsonObject row, string column) =>
        row.TryGetPropertyValue(column, out var node) && node is JsonObject link && link["uid"] is JsonValue v && v.TryGetValue<string>(out var uid)
            ? uid
            : null;

    /// <summary>An integer column (a record version), or null.</summary>
    public static long? Integer(JsonObject row, string column)
    {
        if (!row.TryGetPropertyValue(column, out var node) || node is not JsonValue value) return null;
        if (value.TryGetValue<long>(out var l)) return l;
        if (value.TryGetValue<int>(out var i)) return i;   // a row made in code, not read from JSON
        if (value.TryGetValue<double>(out var d) && d == Math.Floor(d)) return (long)d;
        return value.TryGetValue<string>(out var s) && long.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : null;
    }

    private static void Write(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonObject obj:
                writer.WriteStartObject();
                foreach (var (key, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(key);
                    Write(writer, value);
                }
                writer.WriteEndObject();
                break;
            case JsonArray array:
                writer.WriteStartArray();
                foreach (var item in array) Write(writer, item);
                writer.WriteEndArray();
                break;
            default:
                node.WriteTo(writer);
                break;
        }
    }
}
