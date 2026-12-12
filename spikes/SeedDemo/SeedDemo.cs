#:project ../../Olympus.Sync.Contracts/Olympus.Sync.Contracts.csproj
#:property PublishAot=false
// Seeds a local, empty sync service with demonstration data for the browser spike: an administrator, three sites, their
// units and tests, and a client account that sees two of the sites. Spike only; never point it at a real service.
// Usage: dotnet run --file spikes/SeedDemo/SeedDemo.cs --http://127.0.0.1:5090 <setup secret>
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

var baseUrl = args.Length > 0 ? args[0] : "http://127.0.0.1:5090";
var secret = args.Length > 1 ? args[1] : throw new ArgumentException("Give the service's setup secret as the second argument.");
const string AdminPassword = "demo-admin-pass";
const string ClientPassword = "democlientpass";
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

var bootstrap = new HttpRequestMessage(HttpMethod.Post, "/admin/bootstrap") { Content = JsonContent.Create(new { username = "admin", password = AdminPassword }) };
bootstrap.Headers.Add("X-Setup-Secret", secret);
var bootstrapped = await http.SendAsync(bootstrap);
if (bootstrapped.StatusCode != System.Net.HttpStatusCode.Conflict) Check(bootstrapped, "bootstrap");   // a second run finds it done
var (token, device) = await SignInAsync("admin", AdminPassword);
http.DefaultRequestHeaders.Authorization = new("Bearer", token);

var today = DateTime.UtcNow.Date;
string Day(int daysAgo) => today.AddDays(-daysAgo).ToString("yyyy-MM-dd");
var (north, south, east) = (SyncUid.New(), SyncUid.New(), SyncUid.New());
var changes = new List<PushChange>
{
    User(SyncUid.New(), "admin", "Administrator"),
    Up("Sites", north, Row(("SiteName", "Northside Imaging"), ("State", "AK"))),
    Up("Sites", south, Row(("SiteName", "Southgate Hospital"), ("State", "AK"))),
    Up("Sites", east, Row(("SiteName", "Eastfield Clinic (other client)"), ("State", "AK")))
};
var units = new (string Site, string Modality, string Make, string Model, string Room, int? DaysSinceTest)[]
{
    (north, "CT", "Siemens", "Somatom Go", "CT 1", 200), (north, "DX", "Carestream", "DRX-1", "X-ray 2", 380),
    (north, "MG", "Hologic", "3Dimensions", "Breast 1", 350), (north, "MR", "GE", "Signa 1.5T", "MRI", null),
    (south, "CT", "Canon", "Aquilion", "ED CT", 90), (south, "RF", "Philips", "CombiDiagnost", "Fluoro", 400),
    (east, "CT", "Siemens", "Edge", "CT A", 10)
};
var serial = 1000;
foreach (var (site, modality, make, model, room, days) in units)
{
    var unit = SyncUid.New();
    changes.Add(Up("Units", unit, Row(("SiteID", Link(site)), ("SerialNumber", $"DEMO-{serial++}"), ("Modality", modality), ("Make", make),
        ("Model", model), ("Room", room))));
    if (days is { } d)
        changes.Add(Up("TestSessions", SyncUid.New(), Row(("UnitID", Link(unit)), ("Status", "Complete"), ("TestDate", Day(d)), ("Version", 1L)),
            new JsonObject { ["TestResults"] = new JsonArray(), ["TestSessionInstruments"] = new JsonArray() }));
}
var clientUser = SyncUid.New();
changes.Add(User(clientUser, "client", "Client", north, south));

var push = await http.PostAsJsonAsync("/sync/push", new PushRequest($"{device}:1", SyncSchema.Version, changes), json);
Check(push, "push");
var results = (await push.Content.ReadFromJsonAsync<PushResponse>(json))!.Results;
if (results.FirstOrDefault(r => r.Status != ChangeStatus.Accepted) is { } refused) throw new InvalidOperationException($"Refused: {refused.Uid} {refused.Status} {refused.Reason}");

Check(await http.PostAsJsonAsync($"/admin/accounts/{clientUser}/password", new { newPassword = "temporary-pass" }), "temporary password");
http.DefaultRequestHeaders.Authorization = null;
Check(await http.PostAsJsonAsync("/auth/password", new { username = "client", currentPassword = "temporary-pass", newPassword = ClientPassword }), "client password");
Console.WriteLine($"Seeded {changes.Count} records. Sign in as client / {ClientPassword} (sees two of the three sites).");
return 0;

async Task<(string Token, string Device)> SignInAsync(string username, string password)
{
    var response = await http.PostAsJsonAsync("/auth/login", new { username, password, deviceName = "Seed script", databaseEncrypted = true });
    Check(response, "sign-in");
    var answer = (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    return (answer["accessToken"]!.GetValue<string>(), answer["deviceUid"]!.GetValue<string>());
}

static void Check(HttpResponseMessage response, string step)
{
    if (!response.IsSuccessStatusCode)
        throw new InvalidOperationException($"{step}: {(int)response.StatusCode} {response.Content.ReadAsStringAsync().Result}");
}

static JsonObject Link(string uid) => new() { ["uid"] = uid };

static JsonObject Row(params (string Column, JsonNode? Value)[] columns)
{
    var row = new JsonObject();
    foreach (var (column, value) in columns) row[column] = value;
    return row;
}

static PushChange Up(string table, string uid, JsonObject row, JsonObject? children = null) =>
    new(table, uid, SyncOp.Upsert, null, DateTimeOffset.UtcNow, row, children);

static PushChange User(string uid, string username, string accessLevel, params string[] sites) =>
    Up("Users", uid, Row(("Username", username), ("AccessLevel", accessLevel), ("FirstName", username)), new JsonObject
    {
        ["ClientSites"] = new JsonArray(sites.Select(s => (JsonNode)new JsonObject { ["SiteID"] = Link(s) }).ToArray()),
        ["UserReleasePins"] = new JsonArray(),
        ["UserReleaseNotices"] = new JsonArray()
    });
