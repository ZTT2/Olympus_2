using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Commons;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The benchmark commons (B3.34): off without the operator key; practices are enrolled by the operator and known only by their own key; a
/// practice reads only the other practices' values, each weighing the same, and a cell shows only with 5 other practices, 10 units, no practice
/// over half and 10 units from everyone but the largest; once a day; its own database, so a failure there fails only it.
/// </summary>
public sealed class CommonsEndpointTests
{
    private const string Operator = "Commons-Operator-0123456789-ABCDEFGHIJKL";
    private const int LastYear = 2025;   // the fixture's clock reads November 2026
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static ServiceFixture On() => new(s => s["Sync:CommonsOperatorKey"] = Operator);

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

    private static Task<HttpResponseMessage> Contribute(ServiceFixture s, string key, params double[] values) =>
        Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, Values(values), key);

    private static async Task<List<CommonsEnrolment>> EnrolMany(ServiceFixture s, int count)
    {
        var enrolled = new List<CommonsEnrolment>();
        for (var p = 0; p < count; p++) enrolled.Add(await EnrolFull(s, "P" + p));
        return enrolled;
    }

    [Fact]
    public async Task Only_the_operator_enrols_and_only_an_enrolled_key_contributes()
    {
        using var s = On();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest("x"), admin: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Contribute(s, Operator, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Contribute(s, "made-up", 1)).StatusCode);
        var key = await Enrol(s, "Practice A");
        Assert.Equal(HttpStatusCode.OK, (await Contribute(s, key, 1)).StatusCode);
    }

    [Fact]
    public async Task A_second_contribution_the_same_day_is_refused()
    {
        using var s = On();
        var key = await Enrol(s, "Practice A");
        Assert.Equal(HttpStatusCode.OK, (await Contribute(s, key, 1)).StatusCode);
        var again = await Contribute(s, key, 2);
        Assert.Equal(HttpStatusCode.TooManyRequests, again.StatusCode);
        Assert.Contains("once_a_day", await again.Content.ReadAsStringAsync(Cancel));
        s.Time.Advance(TimeSpan.FromDays(1));
        Assert.Equal(HttpStatusCode.OK, (await Contribute(s, key, 2)).StatusCode);
    }

    [Fact]
    public async Task A_group_for_the_current_year_or_an_absurd_value_is_refused()
    {
        using var s = On();
        var key = await Enrol(s, "Practice A");
        var thisYear = new CommonsContribution([new CommonsGroup("ct", "ge", "x", "t", "", 2026, [1])]);   // the fixture's clock reads 2026
        var refused = await Send(s, HttpMethod.Post, BenchmarkCommons.ContributePath, thisYear, key);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("invalid_year", await refused.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(HttpStatusCode.BadRequest, (await Contribute(s, key, 1, 2e6)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Contribute(s, key, 1)).StatusCode);   // nothing was stored, so today's send is still open
    }

    [Fact]
    public async Task A_cell_shows_only_with_five_other_practices_ten_units_and_no_dominant_practice()
    {
        using var s = On();
        var enrolled = await EnrolMany(s, 7);
        var keys = enrolled.Select(e => e.Key).ToList();
        var reader = keys[6];   // sends nothing itself
        // Four practices, three units each: not enough practices.
        for (var p = 0; p < 4; p++) await Contribute(s, keys[p], p * 10, p * 10 + 1, p * 10 + 2);
        var four = await Read(s, reader);
        Assert.False(four.Enough);
        Assert.Null(four.Units);       // no counts below the threshold
        Assert.Null(four.Practices);
        Assert.Null(four.Cuts);

        // A fifth: 15 units, 12 without the largest. Under 20 units: quartiles only.
        await Contribute(s, keys[4], 40, 41, 42);
        var five = await Read(s, reader);
        Assert.True(five.Enough);
        Assert.Equal((15, 5, LastYear), (five.Units, five.Practices, five.Year));
        Assert.Null(five.Deciles);
        Assert.Equal(3, five.Quartiles!.Length);

        // The same cell read by one of the five: only the other four, so nothing.
        Assert.False((await Read(s, keys[0])).Enough);

        // A sixth practice with more units than all the others together dominates the cell.
        await Contribute(s, keys[5], Enumerable.Range(0, 16).Select(i => 100.0 + i).ToArray());
        Assert.False((await Read(s, reader)).Enough);

        // 20 units or more from the others: deciles.
        s.Time.Advance(TimeSpan.FromDays(1));
        await Contribute(s, keys[5], 100, 101, 102, 103, 104);
        var six = await Read(s, reader);
        Assert.Equal((20, 6), (six.Units, six.Practices));
        Assert.Equal(9, six.Deciles!.Length);   // deciles only: no minimum or maximum
        Assert.Null(six.Quartiles);
    }

    [Fact]
    public async Task Revoking_a_practice_deletes_its_key_and_its_values()
    {
        using var s = On();
        var enrolled = await EnrolMany(s, 7);
        var keys = enrolled.Select(e => e.Key).ToList();
        for (var p = 0; p < 6; p++) await Contribute(s, keys[p], p, p + 0.5, p + 0.7);
        Assert.Equal(6, (await Read(s, keys[6])).Practices);

        var gone = enrolled[5].PracticeId;
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Delete, BenchmarkCommons.PracticesPath + "/" + gone, null, admin: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(s, HttpMethod.Delete, BenchmarkCommons.PracticesPath + "/" + gone, null, admin: Operator)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(s, HttpMethod.Delete, BenchmarkCommons.PracticesPath + "/" + gone, null, admin: Operator)).StatusCode);
        Assert.Equal(5, (await Read(s, keys[6])).Practices);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(s, HttpMethod.Get, BenchmarkCommons.BenchmarksPath + "?modality=a&manufacturer=b&model=c", null, keys[5])).StatusCode);

        await using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(s.Folder, "commons.db"), Pooling = false }.ToString());
        await db.OpenAsync(Cancel);
        await using var count = db.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM CommonsValues WHERE PracticeId = $p";
        count.Parameters.AddWithValue("$p", gone);
        Assert.Equal(0L, (long)(await count.ExecuteScalarAsync(Cancel))!);
    }

    [Fact]
    public async Task Enrolling_past_the_cap_is_refused()
    {
        using var s = On();
        s.Get<CommonsStore>().PracticeLimit = 2;
        await Enrol(s, "A");
        await Enrol(s, "B");
        var full = await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest("C"), admin: Operator);
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        Assert.Contains("commons_full", await full.Content.ReadAsStringAsync(Cancel));
    }

    [Fact]
    public async Task A_practice_cannot_pad_a_cell_to_read_other_values()
    {
        using var s = On();
        var keys = (await EnrolMany(s, 6)).Select(e => e.Key).ToList();
        var padder = keys[5];
        // Four honest practices: with the padder's own values the cell used to reach five practices, and the deciles minus its known values gave
        // the others away. Now the padder reads only the others: four practices, nothing.
        for (var p = 0; p < 4; p++) await Contribute(s, keys[p], 10 + p, 20 + p, 30 + p);
        Assert.Equal(HttpStatusCode.OK, (await Contribute(s, padder, Enumerable.Repeat(1.0, 300).ToArray())).StatusCode);
        Assert.False((await Read(s, padder)).Enough);

        // A fifth honest practice: the padder sees the five others, and what it sends changes nothing it reads.
        await Contribute(s, keys[4], 14, 24, 34);
        var first = await Read(s, padder);
        Assert.True(first.Enough);
        Assert.Equal((15, 5), (first.Units, first.Practices));
        s.Time.Advance(TimeSpan.FromDays(1));
        await Contribute(s, padder, Enumerable.Repeat(1000.0, 300).ToArray());
        var second = await Read(s, padder);
        Assert.Equal(first.Quartiles, second.Quartiles);
        Assert.Equal((first.Units, first.Practices), (second.Units, second.Practices));
    }

    [Fact]
    public async Task One_practice_cannot_move_the_median()
    {
        using var s = On();
        var keys = (await EnrolMany(s, 7)).Select(e => e.Key).ToList();
        for (var p = 0; p < 5; p++) await Contribute(s, keys[p], 9, 10, 11, 12);
        var poisoner = keys[5];
        // Far beyond the other practices' median (10.5): dropped, not stored.
        var dropped = await Contribute(s, poisoner, Enumerable.Repeat(5000.0, 20).ToArray());
        Assert.Equal(HttpStatusCode.OK, dropped.StatusCode);
        Assert.Contains("\"dropped\":20", (await dropped.Content.ReadAsStringAsync(Cancel)).Replace(" ", ""));
        Assert.Equal(5, (await Read(s, keys[6])).Practices);

        // Just under the limit and as many units as all the others together: still one practice's weight, a sixth of the cell.
        s.Time.Advance(TimeSpan.FromDays(1));
        await Contribute(s, poisoner, Enumerable.Repeat(1000.0, 20).ToArray());
        var cell = await Read(s, keys[6]);
        Assert.Equal((40, 6), (cell.Units, cell.Practices));
        var median = cell.Deciles![4];
        Assert.InRange(median, 9, 12);   // weighted by unit it would sit halfway to 1000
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
    public async Task An_oversized_enrol_body_is_refused()
    {
        using var s = On();
        var response = await Send(s, HttpMethod.Post, BenchmarkCommons.PracticesPath, new CommonsEnrolRequest(new string('x', 5000)), admin: Operator);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public void A_full_throttle_forgets_the_least_recently_used_window_not_every_window()
    {
        var time = new ManualTime();
        var window = new RequestWindow(time, limit: 1, TimeSpan.FromMinutes(10), capacity: 2);
        Assert.True(window.Admit("busy"));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(window.Admit("quiet"));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(window.Admit("busy"));
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(window.Admit("new"));     // full: "quiet" is forgotten, not "busy"
        Assert.False(window.Admit("busy"));   // a flood of new addresses cannot reset a throttled one
        time.Advance(TimeSpan.FromMinutes(11));
        Assert.True(window.Admit("another"));  // expired windows go first
        Assert.True(window.Admit("busy"));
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
        Assert.Equal(88, BenchmarkCommons.Percentile([10, 20, 30], 99));                    // quartiles
        Assert.Equal(25, BenchmarkCommons.Percentile([10, 20, 30], 10));
        Assert.StartsWith("Higher than more than 75 % of 12 units", BenchmarkCommons.PlaceText(88, 12, 5, 2025, cuts: 3));
        Assert.True(BenchmarkCommons.MayShow([3, 3, 3, 3, 3]));
        Assert.False(BenchmarkCommons.MayShow([3, 3, 3, 3]));           // four practices
        Assert.False(BenchmarkCommons.MayShow([1, 1, 1, 1, 1]));        // five units
        Assert.False(BenchmarkCommons.MayShow([13, 3, 3, 3, 3]));       // one practice over half
        Assert.False(BenchmarkCommons.MayShow([6, 2, 2, 2, 2]));        // only 8 units without the largest
        // Equal weight per practice: one practice's 20 copies of 1 do not make the median 1, as they would counted by unit.
        Assert.InRange(BenchmarkCommons.Cuts([Enumerable.Repeat(1.0, 20).ToArray(), [10.0], [11.0]], 1)[0], 5, 11);
        Assert.Equal(1, BenchmarkCommons.Cuts([[.. Enumerable.Repeat(1.0, 20), 10.0, 11.0]], 1, equalPractices: false)[0]);
    }
}
