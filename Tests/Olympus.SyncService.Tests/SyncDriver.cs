using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Drives <c>/sync/push</c> and <c>/sync/pull</c> for one signed-in device, the way the sync engine (Stage 3a) will: batch ids
/// <c>&lt;device&gt;:&lt;n&gt;</c>, the app's catalogue version, links as <c>{"uid": …}</c>.
/// </summary>
public sealed class SyncDriver(ServiceFixture service, Session session)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private int _batch;

    public Session Session => session;

    public int CatalogueVersion { get; set; } = SyncSchema.Version;

    /// <summary>False: a pull names no catalogue version, as every app before catalogue 68.</summary>
    public bool PullNamesCatalogue { get; set; } = true;

    /// <summary>True: the pushes are of a founding upload.</summary>
    public bool Founding { get; set; }

    /// <summary>False: a pull does not say that it is the app's scope reset (§6.5).</summary>
    public bool PullIsReset { get; set; } = true;

    public string NextBatchId() => $"{session.DeviceUid}:{++_batch}";

    public Task<HttpResponseMessage> PushRawAsync(string batchId, params PushChange[] changes) =>
        service.SendAsync(HttpMethod.Post, "/sync/push", session, JsonContent.Create(new PushRequest(batchId, CatalogueVersion, changes, Founding), options: Json));

    public async Task<PushResponse> PushAsync(params PushChange[] changes) => await PushBatchAsync(NextBatchId(), changes);

    public async Task<PushResponse> PushBatchAsync(string batchId, params PushChange[] changes)
    {
        var response = await PushRawAsync(batchId, changes);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PushResponse>(Json))!;
    }

    /// <summary>Pushes one change and returns its answer.</summary>
    public async Task<ChangeResult> PushOneAsync(PushChange change) => (await PushAsync(change)).Results.Single();

    public async Task<PullResponse> PullAsync(long after = 0, int? limit = null, string? table = null)
    {
        var response = await service.GetAsync($"/sync/pull?after={after}" + (limit is null ? "" : $"&limit={limit}") + (table is null ? "" : $"&table={table}")
                                              + (PullNamesCatalogue ? $"&catalogue={CatalogueVersion}" : "") + (PullIsReset ? "&reset=1" : ""), session);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PullResponse>(Json))!;
    }

    /// <summary>Every change after <paramref name="after"/>, page by page.</summary>
    public async Task<List<PulledChange>> PullAllAsync(long after = 0, int limit = 500)
    {
        var all = new List<PulledChange>();
        while (true)
        {
            var page = await PullAsync(after, limit);
            all.AddRange(page.Changes);
            after = page.LastSeq;
            if (!page.More) return all;
        }
    }

    // ------------------------------------------------------------------ change builders

    public static string NewUid() => SyncUid.New();

    public static JsonObject Link(string uid) => new() { ["uid"] = uid };

    public static JsonObject Row(params (string Column, JsonNode? Value)[] columns)
    {
        var row = new JsonObject();
        foreach (var (column, value) in columns) row[column] = value;
        return row;
    }

    public static PushChange Up(string table, string uid, JsonObject row, long? baseSeq = null, DateTimeOffset? at = null,
        JsonObject? children = null, bool insertOnly = false) =>
        new(table, uid, SyncOp.Upsert, baseSeq, at ?? Clock.Default, row, children, null, insertOnly);

    public static PushChange Del(string table, string uid, long? baseSeq, string? parentUid = null, DateTimeOffset? at = null) =>
        new(table, uid, SyncOp.Delete, baseSeq, at ?? Clock.Default, null, null, parentUid);

    public static PushChange Site(string uid, string name, long? baseSeq = null, DateTimeOffset? at = null, string? photoSha = null) =>
        Up("Sites", uid, Row(("SiteName", name), ("State", "AK"),
            ("Photopath", photoSha is null ? null : new JsonObject { ["file"] = new JsonObject { ["sha256"] = photoSha } })), baseSeq, at);

    public static PushChange Unit(string uid, string siteUid, string serial, long? baseSeq = null, DateTimeOffset? at = null, string room = "1",
        string? photoSha = null) =>
        Up("Units", uid, Row(("SiteID", Link(siteUid)), ("SerialNumber", serial), ("Modality", "CT"), ("Room", room),
            ("Photopath", photoSha is null ? null : new JsonObject { ["file"] = new JsonObject { ["sha256"] = photoSha } })), baseSeq, at);

    public static PushChange TestSession(string uid, string unitUid, string status = "Draft", string? signedDate = null, long version = 1,
        long? baseSeq = null, DateTimeOffset? at = null, string notes = "", string? createdBy = null) =>
        Up("TestSessions", uid, Row(("UnitID", Link(unitUid)), ("Status", status), ("SignedDate", signedDate), ("Version", version), ("Notes", notes),
                ("CreatedByUserID", createdBy is null ? null : Link(createdBy))),
            baseSeq, at, new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() });

    public static PushChange Design(string uid, string unitUid, string status, long version = 1, long? baseSeq = null, DateTimeOffset? at = null,
        string notes = "", string modified = "m1") =>
        Up("ShieldingDesigns", uid, Row(("UnitID", Link(unitUid)), ("Name", "Room 1"), ("Status", status), ("Version", version), ("Notes", notes),
            ("ModifiedDate", modified)), baseSeq, at);

    public static PushChange User(string uid, string username, string accessLevel, params string[] clientSiteUids) =>
        Up("Users", uid, Row(("Username", username), ("AccessLevel", accessLevel), ("FirstName", username)), null, null,
            new JsonObject
            {
                ["ClientSites"] = new JsonArray(clientSiteUids.Select(s => (JsonNode)new JsonObject { ["SiteID"] = Link(s) }).ToArray()),
                ["UserReleasePins"] = new JsonArray(),
                ["UserReleaseNotices"] = new JsonArray()
            });
}

/// <summary>Change times the tests use: the fixture's clock starts at 8 Nov 2026 12:00 UTC.</summary>
public static class Clock
{
    public static readonly DateTimeOffset Default = new(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);

    public static DateTimeOffset At(int minutes) => Default.AddMinutes(minutes);
}
