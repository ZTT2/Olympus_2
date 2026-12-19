using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of the recycled image guard's stored side (B4.13) in a write to <c>ImageSeries</c>, for every account,
/// administrators included. A file's fingerprints (<c>ImageSeriesFiles.PixelSha256</c>, <c>SopUidHash</c>) never change once stored, and
/// once a test session the series belongs to is signed (or Complete) a fingerprinted file is not taken out. On such a series the note that
/// acknowledged a warning (<c>RecycleNote</c>) is set or changed only to non-empty text, never cleared. Everything else of the write is
/// judged by the other rules.
/// </summary>
public static class RecycledImageWriteCheck
{
    public const string Table = "ImageSeries";

    public const string NoteColumn = "RecycleNote";

    public const string FilesTable = "ImageSeriesFiles";

    /// <summary>The fingerprint columns of a file that are kept as first stored.</summary>
    public static readonly string[] HashColumns = ["PixelSha256", "SopUidHash"];

    public static bool Covers(string table) => string.Equals(table, Table, StringComparison.OrdinalIgnoreCase);

    /// <param name="rows">The push's writer, to read the series' test sessions; without it a signed session can't be ruled out.</param>
    public static bool Allows(JsonObject merged, JsonObject? storedPayload, IRowWriter? rows)
    {
        if (storedPayload is null) return true;   // a new series has nothing to keep
        var signed = IsSigned(merged, rows) || IsSigned(storedPayload, rows);
        var after = Text(SyncPayload.Row(merged), NoteColumn);
        // On a signed series the note is set or changed only to text: never cleared, never blanked.
        if (signed && after != Text(SyncPayload.Row(storedPayload), NoteColumn) && string.IsNullOrWhiteSpace(after)) return false;
        return KeepsHashes(Files(storedPayload), Files(merged), signed);
    }

    /// <summary>Each stored file with a fingerprint keeps it; on a signed series such a file also stays.</summary>
    private static bool KeepsHashes(JsonArray? before, JsonArray? after, bool signed)
    {
        if (before is null) return true;
        var now = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var file in after?.OfType<JsonObject>() ?? [])
            if (Key(file) is { } key) now[key] = file;
        foreach (var file in before.OfType<JsonObject>())
        {
            var hashed = HashColumns.Where(c => Text(file, c) is { Length: > 0 }).ToList();
            if (hashed.Count == 0) continue;
            if (Key(file) is not { } key || !now.TryGetValue(key, out var kept))
            {
                if (signed) return false;
                continue;
            }
            if (hashed.Any(c => Text(kept, c) != Text(file, c))) return false;
        }
        return true;
    }

    /// <summary>A file's identity across writes: its own Uid (D200), else its place in the series.</summary>
    private static string? Key(JsonObject file) =>
        Text(file, "Uid") is { Length: > 0 } uid ? "u:" + uid : file["FileIndex"] is JsonValue index ? "i:" + index.ToJsonString() : null;

    private static JsonArray? Files(JsonObject payload) => SyncPayload.Children(payload)?[FilesTable] as JsonArray;

    /// <summary>True when the series' test session, or a test session one of its images belongs to, is signed or Complete.</summary>
    private static bool IsSigned(JsonObject payload, IRowWriter? rows)
    {
        if (rows is null) return true;   // can't tell: held to the stricter rule
        var sessions = new List<string>();
        if (SyncPayload.LinkUid(SyncPayload.Row(payload), "TestSessionID") is { } own) sessions.Add(own);
        if (SyncPayload.Children(payload)?["ImageSeriesTests"] is JsonArray tests)
            sessions.AddRange(tests.OfType<JsonObject>().Select(t => SyncPayload.LinkUid(t, "TestSessionID")).OfType<string>());
        foreach (var uid in sessions.Distinct(StringComparer.Ordinal))
        {
            if (rows.Find(uid) is not { Deleted: false } stored || !string.Equals(stored.Table, "TestSessions", StringComparison.OrdinalIgnoreCase)) continue;
            var session = SyncPayload.Row(JsonNode.Parse(stored.Payload)!.AsObject());
            if (Text(session, "SignedDate") is { Length: > 0 } || Text(session, "Status") == "Complete") return true;
        }
        return false;
    }

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
