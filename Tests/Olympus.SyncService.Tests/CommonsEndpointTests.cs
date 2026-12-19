using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The benchmark commons (B3.34): off without the operator key; practices are enrolled by the operator and known only by their own key; a cell
/// shows deciles only with 5 practices, 10 units and no practice over half; once a day; its own database, so a failure there fails only it.
/// </summary>
public sealed class CommonsEndpointTests
{
    private const string Operator = "Commons-Operator-0123456789-ABCDEFGHIJKL";
    private const int LastYear = 2025;   // the fixture's clock reads November 2026
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static ServiceFixture On() => new(s => s["Sync:CommonsKey"] = Operator);

    private static async Task<HttpResponseMessage> Send(ServiceFixture s, HttpMethod method, string path, object? body, string? key = null, string? admin = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: Json) };
        if (key is not null) request.Headers.Add(BenchmarkCommons.KeyHeader, key);
        if (admin is not null) request.Headers.Add(BenchmarkCommons.AdminKeyHeader, admin);
        return await s.Client.SendAsync(request, Cancel);
    }

    private static async Task<string> Enrol(ServiceFixture s, string name) => (await EnrolFull(s, name)).Key;

    private static async Task<CommonsEnrolment> EnrolFull(ServiceFixture s, string name)
    {
        var response = await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest(name), admin: Operator);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CommonsEnrolment>(Json, Cancel))!;
    }

    private static CommonsContribution Values(params double[] values) =>
        new([new CommonsGroup("ct", "ge healthcare", "revolution", "ctdi", "mgy", LastYear, values)]);

    private static async Task<CommonsBenchmark> Read(ServiceFixture s, string key)
    {
        var response = await Send(s, HttpMethod.Get, BenchmarkCommons.BenchmarksPath + "?modality=CT&manufacturer=GE%20HealthCare&model=Revolution", null, key);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.Single((await response.Content.ReadFromJsonAsync<CommonsBenchmarks>(Json, Cancel))!.Tests!);
    }

    [Fact]
    public async Task The_commons_is_off_without_an_operator_key()
    {
        using var s = new ServiceFixture();
        Assert.Equal(HttpStatusCode.NotFound, (await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest("x"), admin: Operator)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(1), "k")).StatusCode);
    }

    [Fact]
    public async Task Only_the_operator_enrols_and_only_an_enrolled_key_contributes()
    {
        using var s = On();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest("x"), admin: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(1), Operator)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(1), "made-up")).StatusCode);
        var key = await Enrol(s, "Practice A");
        Assert.Equal(HttpStatusCode.OK, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(1), key)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(2), key)).StatusCode);   // once a day
        s.Time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(HttpStatusCode.OK, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(2), key)).StatusCode);
        // This year is not a full year yet.
        var thisYear = new CommonsContribution([new CommonsGroup("ct", "ge", "x", "t", "", 2026, [1])]);
        s.Time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, thisYear, key)).StatusCode);
    }

    [Fact]
    public async Task A_cell_shows_only_with_five_practices_ten_units_and_no_dominant_practice()
    {
        using var s = On();
        var enrolled = new List<CommonsEnrolment>();
        for (var p = 0; p < 6; p++) enrolled.Add(await EnrolFull(s, "P" + p));
        var keys = enrolled.Select(e => e.Key).ToList();
        // Five practices, two units each: ten units, no practice over half.
        for (var p = 0; p < 4; p++) await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(p * 10, p * 10 + 1), keys[p]);
        var four = await Read(s, keys[0]);
        Assert.False(four.Enough);
        Assert.Null(four.Units);       // no counts below the threshold
        Assert.Null(four.Practices);
        Assert.Null(four.Deciles);

        await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(40, 41), keys[4]);
        var five = await Read(s, keys[0]);
        Assert.True(five.Enough);
        Assert.Equal((10, 5, LastYear), (five.Units, five.Practices, five.Year));
        Assert.Equal(9, five.Deciles!.Length);   // deciles only: no minimum or maximum

        // A sixth practice with more units than all the others together dominates the cell.
        await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(Enumerable.Range(0, 11).Select(i => 100.0 + i).ToArray()), keys[5]);
        Assert.False((await Read(s, keys[0])).Enough);

        // Revoking the dominant practice takes its values away.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Delete, BenchmarkCommons.PracticesPath + "/" + enrolled[5].PracticeId, null, admin: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(s, HttpMethod.Delete, BenchmarkCommons.PracticesPath + "/" + enrolled[5].PracticeId, null, admin: Operator)).StatusCode);
        Assert.True((await Read(s, keys[0])).Enough);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Get, BenchmarkCommons.BenchmarksPath + "?modality=a&manufacturer=b&model=c", null, keys[5])).StatusCode);
    }

    [Fact]
    public async Task A_large_body_is_refused_and_requests_are_throttled_per_address()
    {
        using var s = On();
        var key = await Enrol(s, "P");
        var huge = new CommonsContribution(Enumerable.Range(0, 2000).Select(i => new CommonsGroup("ct", "ge", "model " + i, "test " + i, "mgy", LastYear,
            Enumerable.Range(0, 60).Select(v => v * 1.234567).ToArray())).ToList());
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, huge, key)).StatusCode);
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 30; i++) codes.Add((await Send(s, HttpMethod.Get, BenchmarkCommons.BenchmarksPath + "?modality=a&manufacturer=b&model=c", null, key)).StatusCode);
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
    }

    [Fact]
    public async Task A_broken_commons_database_fails_only_the_commons()
    {
        using var s = On();
        Directory.CreateDirectory(Path.Combine(s.Folder, "commons.db"));   // a folder where the file should be
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest("x"), admin: Operator)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/health", Cancel)).StatusCode);
        Assert.True((await s.BootstrapAsync("admin", ServiceFixture.Password)).IsSuccessStatusCode);   // sync goes on
    }

    [Fact]
    public void Percentiles_use_mid_ranks_and_values_three_significant_figures()
    {
        Assert.Equal(1230, BenchmarkCommons.Round3(1234.5));
        Assert.Equal(0.0123, BenchmarkCommons.Round3(0.012345));
        var deciles = BenchmarkCommons.Deciles(Enumerable.Range(0, 101).Select(i => (double)i));
        Assert.Equal([10, 20, 30, 40, 50, 60, 70, 80, 90], deciles);
        Assert.Equal(25, BenchmarkCommons.Percentile(deciles, 25));
        Assert.Equal(5, BenchmarkCommons.Percentile(deciles, 1));
        Assert.Equal(95, BenchmarkCommons.Percentile(deciles, 99));
        Assert.Equal(50, BenchmarkCommons.Percentile([3, 3, 3, 3, 3, 3, 3, 3, 3], 7));       // every decile equal
        Assert.Equal(40, BenchmarkCommons.Percentile([1, 2, 3, 3, 3, 6, 7, 8, 9], 3));        // ties: the middle of the 30th to 50th (mid-rank)
        Assert.True(BenchmarkCommons.MayShow([2, 2, 2, 2, 2]));
        Assert.False(BenchmarkCommons.MayShow([2, 2, 2, 2]));           // four practices
        Assert.False(BenchmarkCommons.MayShow([1, 1, 1, 1, 1]));        // five units
        Assert.False(BenchmarkCommons.MayShow([11, 2, 2, 2, 2]));       // one practice over half
    }
}
