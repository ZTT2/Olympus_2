using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Webhooks;

/// <summary>
/// The webhook events (B3.30) and their bodies. A body names records by their sync Uids and carries only dates, types, results
/// and severities: never notes, descriptions, names of people or anything about a patient. A record of an archived site (Q75)
/// sends nothing.
/// </summary>
public static class WebhookEvents
{
    /// <summary>A test was signed: its <c>SignedDate</c> was set.</summary>
    public const string TestSigned = "test.signed";

    /// <summary>A follow-up (<c>TestIssues</c>) was opened: a live one with no resolved date.</summary>
    public const string FollowUpOpened = "follow_up.opened";

    public static IReadOnlyList<string> All { get; } = [TestSigned, FollowUpOpened];

    public static IReadOnlyList<string> Parse(string? text) =>
        Normalise((text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) ?? [];

    /// <summary>The events in <see cref="All"/>'s order, each once; null when one is not known or none is given.</summary>
    public static IReadOnlyList<string>? Normalise(IEnumerable<string?>? events)
    {
        var given = (events ?? []).Select(s => s?.Trim().ToLowerInvariant()).ToList();
        if (given.Count == 0 || given.Any(s => s is null || !All.Contains(s))) return null;
        return All.Where(given.Contains).ToList();
    }

    /// <summary>The event a changed row makes, with its data; null for none.</summary>
    public static (string Event, JsonObject Data)? Of(StoredRow row, Func<string, StoredRow?> find)
    {
        if (row.Deleted || (row.Table != "TestSessions" && row.Table != "TestIssues")) return null;
        JsonObject fields;
        try
        {
            if (JsonNode.Parse(row.Payload) is not JsonObject stored) return null;
            fields = SyncPayload.Row(stored);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        if (row.Table == "TestSessions")
        {
            if (Text(fields, "SignedDate") is not { } signed) return null;
            var unit = SyncPayload.LinkUid(fields, "UnitID");
            var site = SiteOf(unit, find);
            if (ArchivedSites.Is(find, site)) return null;
            return (TestSigned, new JsonObject
            {
                ["testUid"] = row.Uid, ["unitUid"] = unit, ["siteUid"] = site, ["testType"] = Text(fields, "TestType"), ["testDate"] = Day(Text(fields, "TestDate")),
                ["signedDate"] = Day(signed), ["overallResult"] = Text(fields, "OverallResult")
            });
        }

        if (Text(fields, "ResolvedDate") is not null) return null;
        var test = SyncPayload.LinkUid(fields, "SessionID");
        var issueUnit = SyncPayload.LinkUid(fields, "UnitID") ?? (test is not null && find(test) is { Deleted: false } session
            ? LinkOf(session, "UnitID") : null);
        var issueSite = SiteOf(issueUnit, find);
        if (ArchivedSites.Is(find, issueSite)) return null;
        return (FollowUpOpened, new JsonObject
        {
            ["followUpUid"] = row.Uid, ["testUid"] = test, ["unitUid"] = issueUnit, ["siteUid"] = issueSite, ["testName"] = Text(fields, "TestName"),
            ["severity"] = Text(fields, "Severity"), ["openedDate"] = Day(Text(fields, "OpenedDate")), ["dueDate"] = Day(Text(fields, "DueDate"))
        });
    }

    /// <summary>The whole body: <c>{"id", "event", "createdAt", "data"}</c>.</summary>
    public static string Body(string deliveryId, string eventName, DateTimeOffset at, JsonObject data) =>
        new JsonObject { ["id"] = deliveryId, ["event"] = eventName, ["createdAt"] = SqliteDatabase.ToText(at), ["data"] = data.DeepClone() }.ToJsonString();

    private static string? SiteOf(string? unitUid, Func<string, StoredRow?> find) =>
        unitUid is not null && find(MergedRecords.Resolve(find, unitUid)) is { Deleted: false } unit ? unit.SiteUid : null;

    private static string? LinkOf(StoredRow row, string column)
    {
        try
        {
            return JsonNode.Parse(row.Payload) is JsonObject stored ? SyncPayload.LinkUid(SyncPayload.Row(stored), column) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonObject row, string column) => ClientReadService.Text(row, column);

    /// <summary>The day only (yyyy-MM-dd): no clock time leaves the service.</summary>
    private static string? Day(string? text) => text is { Length: >= 10 } ? text[..10] : text;
}
