using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Tests;

/// <summary>The benchmark commons (B3.34): off without a key, refuses a wrong key, keeps per-model values and hides cut points below 5 practices.</summary>
public sealed class CommonsEndpointTests
{
    private const string Key = "Commons-Key-0123456789-ABCDEFGHIJKLMNOP";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string Practice(int n) => n.ToString("x64");

    private static HttpRequestMessage Contribute(string? key, CommonsContribution body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, BenchmarkCommons.ContributePath) { Content = JsonContent.Create(body, options: Json) };
        if (key is not null) request.Headers.Add(BenchmarkCommons.KeyHeader, key);
        return request;
    }

    private static CommonsContribution One(int practice, params double[] values) =>
        new(Practice(practice), [new CommonsGroup("ct", "ge healthcare", "revolution", "ctdi", 2026, values)]);

    private static async Task<CommonsBenchmarks> Read(HttpClient client)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, BenchmarkCommons.BenchmarksPath + "?modality=CT&manufacturer=GE%20HealthCare&model=Revolution");
        request.Headers.Add(BenchmarkCommons.KeyHeader, Key);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CommonsBenchmarks>(Json, TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task The_commons_is_off_without_a_key()
    {
        using var service = new ServiceFixture();
        var response = await service.Client.SendAsync(Contribute(Key, One(1, 10)), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_wrong_key_is_refused()
    {
        using var service = new ServiceFixture(s => s["Sync:CommonsKey"] = Key);
        Assert.Equal(HttpStatusCode.Unauthorized, (await service.Client.SendAsync(Contribute("wrong", One(1, 10)), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await service.Client.SendAsync(Contribute(null, One(1, 10)), TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task A_bad_contribution_is_refused()
    {
        using var service = new ServiceFixture(s => s["Sync:CommonsKey"] = Key);
        var response = await service.Client.SendAsync(Contribute(Key, new CommonsContribution("not-a-hash", [])), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        response = await service.Client.SendAsync(Contribute(Key, new CommonsContribution(Practice(1),
            [new CommonsGroup("ct", "ge", "x", "t", 2099, [1])])), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Cut_points_show_only_from_five_practices_and_a_practice_counts_once()
    {
        using var service = new ServiceFixture(s => s["Sync:CommonsKey"] = Key);
        for (var p = 1; p <= 4; p++) Assert.Equal(HttpStatusCode.OK, (await service.Client.SendAsync(Contribute(Key, One(p, p * 10)), TestContext.Current.CancellationToken)).StatusCode);
        // Practice 4 sends again: it replaces its own values and is still one practice.
        Assert.Equal(HttpStatusCode.OK, (await service.Client.SendAsync(Contribute(Key, One(4, 40, 41)), TestContext.Current.CancellationToken)).StatusCode);
        var four = Assert.Single((await Read(service.Client)).Tests);
        Assert.Equal(4, four.Practices);
        Assert.Equal(5, four.Units);
        Assert.Null(four.Cuts);

        Assert.Equal(HttpStatusCode.OK, (await service.Client.SendAsync(Contribute(Key, One(5, 50)), TestContext.Current.CancellationToken)).StatusCode);
        var five = Assert.Single((await Read(service.Client)).Tests);
        Assert.Equal(5, five.Practices);
        Assert.NotNull(five.Cuts);
        Assert.Equal(10, five.Cuts![0]);
        Assert.Equal(50, five.Cuts[^1]);
    }
}
