using System.Net;
using System.Net.Http;
using Olympus_2.Services.Maps;

namespace Olympus_2.Tests.Maps;

/// <summary>Find from Address (Nominatim) and the map tile cache, against a fake server: no network.</summary>
public class GeocoderAndTileCacheTests
{
    private const string NewYork =
        """[{"place_id":1,"lat":"40.7127281","lon":"-74.0060152","display_name":"City Hall, New York, United States"}]""";

    [Fact]
    public void Parse_reads_the_first_place_of_a_Nominatim_answer()
    {
        var result = Geocoder.Parse(NewYork);
        Assert.NotNull(result);
        Assert.Equal(40.7127281, result.Latitude, 9);
        Assert.Equal(-74.0060152, result.Longitude, 9);
        Assert.Equal("City Hall, New York, United States", result.DisplayName);

        // Numbers instead of strings are read too; the name may be missing.
        var numbers = Geocoder.Parse("""[{"lat":1.5,"lon":2.5}]""");
        Assert.Equal(new GeocodeResult(1.5, 2.5, null), numbers);
    }

    [Theory]
    [InlineData("[]")]                                           // nothing found
    [InlineData("{}")]                                           // not a list
    [InlineData("""[{"lat":"x","lon":"2"}]""")]                  // not a number
    [InlineData("""[{"lat":"95","lon":"2"}]""")]                 // out of range
    [InlineData("""[{"lon":"2"}]""")]                            // no latitude
    [InlineData("<html>Too many requests</html>")]               // not JSON
    public void Parse_gives_nothing_for_an_answer_without_a_usable_place(string json)
    {
        Assert.Null(Geocoder.Parse(json));
    }

    [Fact]
    public async Task Find_sends_only_the_address_with_the_generic_user_agent()
    {
        var server = FakeOsmServer.Ok(NewYork);
        var geocoder = new Geocoder(server);

        var result = await geocoder.FindAsync("  1 Main St, New York, NY 10007, USA ", TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        var (uri, agent, personal) = Assert.Single(server.Requests);
        Assert.Equal("https://nominatim.openstreetmap.org/search?format=json&limit=1&q=1%20Main%20St%2C%20New%20York%2C%20NY%2010007%2C%20USA",
            uri.AbsoluteUri);
        Assert.Equal(OsmHttp.UserAgent, agent);
        Assert.StartsWith("Olympus/", agent);
        Assert.False(personal);
    }

    [Fact]
    public async Task A_blank_address_is_never_sent()
    {
        var server = FakeOsmServer.Ok(NewYork);
        Assert.Null(await new Geocoder(server).FindAsync("   ", TestContext.Current.CancellationToken));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Requests_are_spaced_at_least_a_second_apart()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
        var waits = new List<TimeSpan>();
        var geocoder = new Geocoder(FakeOsmServer.Ok("[]"), clock, (wait, _) =>
        {
            waits.Add(wait);
            clock.Now += wait;
            return Task.CompletedTask;
        });

        await geocoder.FindAsync("A", TestContext.Current.CancellationToken);
        clock.Now += TimeSpan.FromMilliseconds(300);
        await geocoder.FindAsync("B", TestContext.Current.CancellationToken);
        clock.Now += TimeSpan.FromSeconds(5);
        await geocoder.FindAsync("C", TestContext.Current.CancellationToken);

        var wait = Assert.Single(waits);   // the first request and the one after 5 s did not wait
        Assert.Equal(TimeSpan.FromMilliseconds(700), wait);
    }

    [Fact]
    public async Task Find_throws_when_Nominatim_cannot_be_reached()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new Geocoder(FakeOsmServer.Offline()).FindAsync("1 Main St", TestContext.Current.CancellationToken));
    }

    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "olympus-tiles-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task A_tile_is_downloaded_once_and_kept_on_disk_for_seven_days()
    {
        var folder = TempFolder();
        try
        {
            var clock = new ManualClock(DateTimeOffset.UtcNow);
            var server = FakeOsmServer.Ok(new byte[] { 1, 2, 3 });
            var cache = new MapTileCache(folder, server, clock);
            var tile = new TileId(10, 301, 385);

            Assert.Equal(new byte[] { 1, 2, 3 }, await cache.GetAsync(tile, TestContext.Current.CancellationToken));
            Assert.True(File.Exists(cache.PathOf(tile)));
            Assert.Equal(Path.Combine(folder, "10", "301", "385.png"), cache.PathOf(tile));
            var (uri, agent, _) = Assert.Single(server.Requests);
            Assert.Equal("https://tile.openstreetmap.org/10/301/385.png", uri.AbsoluteUri);
            Assert.Equal(OsmHttp.UserAgent, agent);

            // Within seven days: from disk, no request.
            clock.Now += TimeSpan.FromDays(6);
            Assert.Equal(new byte[] { 1, 2, 3 }, await cache.GetAsync(tile, TestContext.Current.CancellationToken));
            Assert.Single(server.Requests);

            // After seven days: fetched again.
            clock.Now += TimeSpan.FromDays(2);
            await cache.GetAsync(tile, TestContext.Current.CancellationToken);
            Assert.Equal(2, server.Requests.Count);
            Assert.False(cache.IsOffline);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Offline_a_missing_tile_is_null_a_stale_one_is_shown_and_no_request_is_repeated_at_once()
    {
        var folder = TempFolder();
        try
        {
            var clock = new ManualClock(DateTimeOffset.UtcNow);
            var online = true;
            var server = new FakeOsmServer(_ => online
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 9 }) }
                : throw new HttpRequestException("offline"));
            var cache = new MapTileCache(folder, server, clock);
            var stale = new TileId(5, 1, 1);
            await cache.GetAsync(stale, TestContext.Current.CancellationToken);

            online = false;
            clock.Now += TimeSpan.FromDays(8);
            Assert.Null(await cache.GetAsync(new TileId(5, 2, 2), TestContext.Current.CancellationToken));
            Assert.True(cache.IsOffline);
            var asked = server.Requests.Count;

            // Within the retry wait: the stale tile from disk, and no request.
            Assert.Equal(new byte[] { 9 }, await cache.GetAsync(stale, TestContext.Current.CancellationToken));
            Assert.Equal(asked, server.Requests.Count);

            // Back online after the wait: downloaded again and no longer offline.
            online = true;
            clock.Now += MapTileCache.RetryAfter;
            Assert.NotNull(await cache.GetAsync(new TileId(5, 2, 2), TestContext.Current.CancellationToken));
            Assert.False(cache.IsOffline);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
