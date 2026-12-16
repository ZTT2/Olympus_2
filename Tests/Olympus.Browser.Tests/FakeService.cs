using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Tests;

/// <summary>A sync service made of canned answers, for the pages' states: each path answers what <see cref="Answers"/> holds.</summary>
internal sealed class FakeService : HttpMessageHandler
{
    public static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>By "METHOD /path" without the query.</summary>
    public Dictionary<string, Func<HttpResponseMessage>> Answers { get; } = new();

    public List<string> Requests { get; } = [];

    /// <summary>The last body sent to each "METHOD /path".</summary>
    public Dictionary<string, string> Bodies { get; } = new();

    public HttpClient Client => new(this, disposeHandler: false) { BaseAddress = new Uri("https://sync.test") };

    public static HttpResponseMessage Ok<T>(T body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body, options: Json) };

    public static HttpResponseMessage Error(int status, string error = "error") =>
        new((HttpStatusCode)status) { Content = JsonContent.Create(new { error }, options: Json) };

    public static HttpResponseMessage Unreachable() => throw new HttpRequestException("no network");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = $"{request.Method} {request.RequestUri!.AbsolutePath}";
        Requests.Add(key);
        if (request.Content is not null) Bodies[key] = await request.Content.ReadAsStringAsync(cancellationToken);
        return Answers.TryGetValue(key, out var answer) ? answer() : Error(404, "not_found");
    }

    /// <summary>A signed-in client of two sites, with units in every due state, tests and two conversations.</summary>
    public static FakeService WithData()
    {
        const string longName = "Southgate Hospital and Outpatient Radiology Center";
        var fake = new FakeService();
        fake.Answers["POST /auth/login"] = () => Ok(new { accessToken = "a1", refreshToken = "r1", deviceUid = "d1" });
        fake.Answers["POST /auth/refresh"] = () => Error(401, "invalid_token");
        fake.Answers["POST /auth/logout"] = () => new HttpResponseMessage(HttpStatusCode.NoContent);
        var units = new[]
        {
            Unit("u1", "s1", "Northside Imaging", "GE Signa 1.5T", "MR", "MRI", UnitDueState.NeverTested, null, null),
            Unit("u2", "s1", "Northside Imaging", "Carestream DRX-1", "DX", "X-ray 2", UnitDueState.Overdue, -380, -15),
            Unit("u3", "s1", "Northside Imaging", "Hologic 3Dimensions", "MG", "Breast 1", UnitDueState.DueSoon, -350, 15),
            Unit("u4", "s1", "Northside Imaging", "Siemens Somatom Go", "CT", "CT 1", UnitDueState.UpToDate, -200, 165),
            Unit("u5", "s2", longName, "Canon Aquilion", "CT", "Emergency department CT", UnitDueState.UpToDate, -90, 275)
        };
        fake.Answers["GET /client/dashboard"] = () => Ok(new ClientDashboardResponse(Today,
        [
            new("s1", "Northside Imaging", 4, 2, 1, units.Take(4).Select(DashboardUnit).ToList()),
            new("s2", longName, 1, 0, 0, units.Skip(4).Select(DashboardUnit).ToList())
        ]));
        fake.Answers["GET /client/units"] = () => Ok(new ClientUnitsResponse(Today, units));
        fake.Answers["GET /client/units/u2"] = () => Ok(new ClientUnitDetail(Today, units[1], "Carestream", "DRX-1", "Radiology", null, null, 12,
        [
            new("t1", Today.AddDays(-380), "Annual", "Radiographic annual survey", "Pass"),
            new("t2", Today.AddDays(-745), "Annual", "Radiographic annual survey", "Fail"),
            new("t3", Today.AddDays(-1110), null, null, null)
        ]));
        var read = false;
        ClientConversation First() => new("c1", "s1", "Northside Imaging", "CT 1 annual test visit", "Message", "Admin", Stamp(-2), Stamp(-1),
            "Does Tuesday morning suit you?", 2, read ? 0 : 1);
        ClientConversation second = new("c2", "s2", longName, "Fluoro report", "Message", "Admin", Stamp(-9), Stamp(-9),
            "The fluoroscopy report is ready. One item needs a service call.", 1, 0);
        fake.Answers["GET /client/conversations"] = () => Ok(new ClientConversationsResponse(read ? 0 : 1, [First(), second]));
        fake.Answers["GET /client/conversations/c1"] = () => Ok(new ClientConversationDetail(First(),
        [
            new("m1", ClientWrites.SiteSide, "When do you come for the CT?", "client", Stamp(-2), true, true, ["Admin"]),
            new("m2", ClientWrites.PracticeSide, "We plan the CT 1 annual test next week.\nDoes Tuesday morning suit you?", "Admin", Stamp(-1), false, read, [])
        ]));
        fake.Answers["GET /client/conversations/c2"] = () => Ok(new ClientConversationDetail(second,
            [new("m3", ClientWrites.PracticeSide, "The fluoroscopy report is ready.", "Admin", Stamp(-9), false, true, [])]));
        fake.Answers["POST /client/conversations/c1/read"] = () =>
        {
            read = true;
            return Ok(new ClientWriteAnswer(null, 1));
        };
        fake.Answers["POST /client/conversations/c1/messages"] = () => Ok(new ClientWriteAnswer("m9"));
        return fake;
    }

    private static string Stamp(int days) => DateTime.Now.AddDays(days).ToString(ClientTime.Format);

    private static ClientUnitSummary Unit(string uid, string site, string siteName, string label, string modality, string room, string state, int? last, int? next) =>
        new(uid, site, siteName, label, modality, room, "SN-" + uid, state, last is { } l ? Today.AddDays(l) : null, next is { } n ? Today.AddDays(n) : null);

    private static ClientDashboardUnit DashboardUnit(ClientUnitSummary u) => new(u.UnitUid, u.Label, u.Modality, u.Room, u.State, u.LastTested, u.NextDue);
}
