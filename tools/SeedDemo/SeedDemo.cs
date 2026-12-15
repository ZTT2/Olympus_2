#:project ../../Olympus.Sync.Contracts/Olympus.Sync.Contracts.csproj
#:property PublishAot=false
// Seeds a local, empty sync service with demonstration data for a local look at the browser client: an administrator, three sites, their
// units and tests, and a client account that sees two of the sites. Never point it at a real service.
// Usage: dotnet run --file tools/SeedDemo/SeedDemo.cs -- http://127.0.0.1:5090 <setup secret>
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;

var baseUrl = args.Length > 0 ? args[0] : "http://127.0.0.1:5090";
if (!new Uri(baseUrl).IsLoopback) throw new ArgumentException("SeedDemo fills a service on this computer only: its passwords are in this file.");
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
var adminUser = SyncUid.New();
var changes = new List<PushChange>
{
    User(adminUser, "admin", "Administrator"),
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
// Messages: one practice conversation per site (Eastfield's is another client's and must stay hidden).
string Stamp(int daysAgo, int hour) => today.AddDays(-daysAgo).AddHours(hour).ToString("yyyy-MM-dd HH:mm:ss");
foreach (var (site, subject, body) in new[]
         {
             (north, "CT 1 annual test visit", "We plan the CT 1 annual test next week. Does Tuesday morning suit you?"),
             (south, "Fluoro report", "The fluoroscopy report is ready. One item needs a service call."),
             (east, "Eastfield only", "This conversation belongs to another client.")
         })
{
    var conversation = SyncUid.New();
    changes.Add(Up("Conversations", conversation, Row(("SiteID", Link(site)), ("Subject", subject), ("Kind", "Message"), ("RequestID", null),
        ("TestIssueID", null), ("StartedByUserID", Link(adminUser)), ("StartedByName", "Admin"), ("StartedDate", Stamp(2, 9)), ("AssignedUserID", null))));
    changes.Add(Up("Messages", SyncUid.New(), Row(("ConversationID", Link(conversation)), ("Side", "Practice"), ("Body", body),
        ("SentByUserID", Link(adminUser)), ("SentByName", "Admin"), ("SentDate", Stamp(2, 9)), ("UnitID", null), ("TestSessionID", null),
        ("ReportDeliveryID", null), ("TestIssueID", null))));
}

var clientUser = SyncUid.New();
changes.Add(User(clientUser, "client", "Client", north, south));
var newClientUser = SyncUid.New();   // keeps its temporary password: the page asks for a new one
changes.Add(User(newClientUser, "newclient", "Client", north));

// The admin's own Users record goes first, alone: staff messages must name the pushing account's user, which it links to.
await PushAsync(1, changes.Take(1).ToList());
await PushAsync(2, changes.Skip(1).ToList());

async Task PushAsync(int batch, List<PushChange> batchChanges)
{
    var push = await http.PostAsJsonAsync("/sync/push", new PushRequest($"{device}:{batch}", SyncSchema.Version, batchChanges), json);
    Check(push, "push");
    var results = (await push.Content.ReadFromJsonAsync<PushResponse>(json))!.Results;
    if (results.FirstOrDefault(r => r.Status != ChangeStatus.Accepted) is { } refused)
        throw new InvalidOperationException($"Refused: {refused.Uid} {refused.Status} {refused.Reason}");
}

Check(await http.PostAsJsonAsync($"/admin/accounts/{clientUser}/password", new { newPassword = "temporary-pass" }), "temporary password");
Check(await http.PostAsJsonAsync($"/admin/accounts/{newClientUser}/password", new { newPassword = "temporarypass" }), "newclient temporary password");
http.DefaultRequestHeaders.Authorization = null;
Check(await http.PostAsJsonAsync("/auth/password", new { username = "client", currentPassword = "temporary-pass", newPassword = ClientPassword }), "client password");
Console.Out.WriteLine($"Seeded {changes.Count} records. Sign in as client / {ClientPassword} (sees two of the three sites); newclient / temporarypass must choose a new password first.");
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
