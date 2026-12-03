using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>The bedside remote (D156): HTTP reading, pairing, the local-network rule, the server and the console's side.</summary>
public class SimMedRemoteTests
{
    private static HttpClient Client(int port) =>
        new(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Posts JSON with a Content-Length, as the page's fetch does (the server refuses chunked bodies).</summary>
    private static Task<HttpResponseMessage> Post(HttpClient http, string path, object body, CancellationToken ct) =>
        http.PostAsync(path, new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"), ct);

    private static RemoteHttpRequest? Parse(string text) => RemoteHttp.TryParse(Encoding.ASCII.GetBytes(text));

    [Fact]
    public void Requests_are_read_once_complete()
    {
        Assert.Null(Parse("GET / HTTP/1.1\r\nHost: x\r\n"));
        Assert.Null(Parse("POST /api/pair HTTP/1.1\r\nContent-Length: 10\r\n\r\n{\"code\""));
        var r = Parse("POST /api/action?x=1 HTTP/1.1\r\nAuthorization: Bearer ABC\r\nContent-Length: 2\r\n\r\n{}")!;
        Assert.Equal("POST", r.Method);
        Assert.Equal("/api/action", r.Path);
        Assert.Equal("ABC", r.Token);
        Assert.Equal("{}", r.Body);
    }

    [Theory]
    [InlineData("HELLO\r\n\r\n")]
    [InlineData("GET http://evil/ HTTP/1.1\r\n\r\n")]
    [InlineData("GET / HTTP/1.1\r\nno colon\r\n\r\n")]
    [InlineData("POST / HTTP/1.1\r\nContent-Length: 999999\r\n\r\n")]
    [InlineData("POST / HTTP/1.1\r\nTransfer-Encoding: chunked\r\n\r\n")]
    public void Bad_requests_are_refused(string text) => Assert.Throws<FormatException>(() => Parse(text));

    [Fact]
    public void Requests_over_the_limit_are_refused() =>
        Assert.Throws<FormatException>(() => RemoteHttp.TryParse(new byte[RemoteHttp.MaxRequestBytes + 1]));

    [Fact]
    public void The_right_code_pairs_and_five_wrong_ones_change_it()
    {
        var pairing = new RemotePairing();
        Assert.Matches("^[0-9]{6}$", pairing.Code);
        var token = pairing.Pair(pairing.Code);
        Assert.True(pairing.IsPaired(token));
        Assert.False(pairing.IsPaired("nope"));
        Assert.False(pairing.IsPaired(null));

        var code = pairing.Code;
        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < RemotePairing.MaxWrongCodes - 1; i++) Assert.Null(pairing.Pair(wrong));
        Assert.Equal(code, pairing.Code);
        Assert.Null(pairing.Pair(wrong));
        if (pairing.Code != code) Assert.Null(pairing.Pair(code)); // a new code (equal to the old one only by a 1-in-a-million chance)

        pairing.Reset();
        Assert.False(pairing.IsPaired(token));
        Assert.Equal(0, pairing.PairedCount);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("192.168.1.40", true)]
    [InlineData("169.254.3.4", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd12::1", true)]
    [InlineData("::ffff:192.168.0.5", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:4860::8888", false)]
    [InlineData("::ffff:8.8.8.8", false)]
    public void Only_local_network_addresses_are_served(string address, bool local) =>
        Assert.Equal(local, RemotePairing.IsLocalNetwork(IPAddress.Parse(address)));

    [Fact]
    public async Task The_server_serves_the_page_pairs_and_takes_actions()
    {
        var ct = TestContext.Current.CancellationToken;
        using var server = new SimMedRemoteServer(new RemotePairing(), 0);
        server.Snapshot = RemoteSnapshot.Empty with { HeartRate = 88, Actions = [new RemoteAction("drug:txa", "Drugs", "Tranexamic acid 1000 mg")] };
        using var http = Client(server.Port);

        var page = await http.GetAsync("/", ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Sim Med bedside", await page.Content.ReadAsStringAsync(ct));
        Assert.Contains("frame-ancestors 'none'", page.Headers.GetValues("Content-Security-Policy").Single());

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/state", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(http, "/api/pair", new { code = "x" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/admin", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.GetAsync("/api/pair", ct)).StatusCode);

        var paired = await Post(http, "/api/pair", new { code = server.Pairing.Code }, ct);
        var token = (await paired.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var state = await http.GetFromJsonAsync<JsonElement>("/api/state", ct);
        Assert.Equal(88, state.GetProperty("heartRate").GetInt32());
        Assert.Equal("drug:txa", state.GetProperty("actions")[0].GetProperty("id").GetString());

        Assert.Equal(HttpStatusCode.Accepted, (await Post(http, "/api/action", new { id = "drug:txa" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(http, "/api/action", new { id = "a", order = "b" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/api/action", new StringContent("not json"), ct)).StatusCode);
        Assert.True(server.TryTake(out var request));
        Assert.Equal(new RemoteRequest("drug:txa", null), request);
        Assert.False(server.TryTake(out _));
    }

    [Fact]
    public async Task The_console_runs_bedside_buttons_and_orders_on_its_clock()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25)) { RemotePort = 0 };
        vm.StartRemoteCommand.Execute(null);
        Assert.True(vm.IsRemoteOn);
        Assert.Matches("^[0-9]{6}$", vm.RemoteCode);
        var server = vm.RemoteServer!;
        using var http = Client(server.Port);

        var paired = await Post(http, "/api/pair", new { code = vm.RemoteCode }, ct);
        var token = (await paired.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await Post(http, "/api/action", new { id = "drug:txa" }, ct);
        await Post(http, "/api/action", new { id = "do:intubate" }, ct);
        await Post(http, "/api/action", new { order = "hr 140" }, ct);

        vm.Tick();
        Assert.Contains(vm.Physiology.Boluses, b => b.Drug.Key == "txa");
        Assert.Equal("On. 1 device paired.", vm.RemoteStatus);
        Assert.StartsWith("Done: ", server.Snapshot.LastMessage);
        Assert.Contains(vm.RemoteActions, a => a.Id == "decide:0" && a.Group == "Team decisions");
        Assert.Contains(vm.RemoteActions, a => a.Group == "Airway");

        Assert.Equal("That button isn't available.", vm.RunRemote(new RemoteRequest("drug:propofol", null)));
        Assert.StartsWith("Not understood", vm.RunRemote(new RemoteRequest(null, "make me a sandwich")));
        Assert.Equal("Decision: Call for help.", vm.RunRemote(new RemoteRequest("decide:0", null)));

        vm.StopRemoteCommand.Execute(null);
        Assert.False(vm.IsRemoteOn);
        Assert.Null(vm.RemoteServer);
    }
}
