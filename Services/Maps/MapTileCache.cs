using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;

namespace Olympus_2.Services.Maps;

/// <summary>Where the Site Map gets its tile pictures (PNG bytes); null when a tile can't be had.</summary>
public interface IMapTileSource
{
    /// <summary>True after a download failed, until one succeeds again: the map says "Map tiles unavailable offline".</summary>
    bool IsOffline { get; }

    Task<byte[]?> GetAsync(TileId tile, CancellationToken ct);
}

/// <summary>A tile source with no tiles (tests and the offline grid).</summary>
public sealed class NoMapTiles : IMapTileSource
{
    public static readonly NoMapTiles Instance = new();
    public bool IsOffline => true;
    public Task<byte[]?> GetAsync(TileId tile, CancellationToken ct) => Task.FromResult<byte[]?>(null);
}

/// <summary>
/// OpenStreetMap raster tiles (glossary: Map tile cache) as the OSM tile usage policy asks: only the tiles a view shows
/// (no bulk prefetch), at most two downloads at a time, the <see cref="OsmHttp.UserAgent"/>, and every tile kept on disk in
/// the data folder's <c>Cache/MapTiles/{z}/{x}/{y}.png</c> for <see cref="MaxAge"/> before it is fetched again. After a
/// failed download no request is made for <see cref="RetryAfter"/>; a stale tile on disk is shown meanwhile.
/// </summary>
public sealed class MapTileCache : IMapTileSource
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private static readonly Lazy<MapTileCache> App = new(() => new MapTileCache(Path.Combine(GlobalConfig.appFolder, "Cache", "MapTiles")));

    private readonly string _folder;
    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _downloads = new(2, 2);
    private DateTimeOffset _offlineSince = DateTimeOffset.MinValue;
    private volatile bool _offline;

    public MapTileCache(string folder, HttpMessageHandler? handler = null, TimeProvider? clock = null)
    {
        _folder = folder;
        _http = OsmHttp.Create(handler);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The app's cache, in the data folder.</summary>
    public static MapTileCache ForApp() => App.Value;

    public bool IsOffline => _offline;

    /// <summary>The tile's address on the OpenStreetMap tile server.</summary>
    public static string UrlOf(TileId tile) => string.Create(CultureInfo.InvariantCulture,
        $"https://tile.openstreetmap.org/{tile.Zoom}/{tile.X}/{tile.Y}.png");

    /// <summary>The tile's file in the cache folder.</summary>
    public string PathOf(TileId tile) => Path.Combine(_folder, tile.Zoom.ToString(CultureInfo.InvariantCulture),
        tile.X.ToString(CultureInfo.InvariantCulture), tile.Y.ToString(CultureInfo.InvariantCulture) + ".png");

    public async Task<byte[]?> GetAsync(TileId tile, CancellationToken ct)
    {
        var path = PathOf(tile);
        var now = _clock.GetUtcNow();
        var cached = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : (DateTime?)null;
        if (cached is { } written && now.UtcDateTime - written < MaxAge) return await ReadAsync(path, ct).ConfigureAwait(false);
        if (_offline && now - _offlineSince < RetryAfter) return cached is null ? null : await ReadAsync(path, ct).ConfigureAwait(false);

        await _downloads.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var bytes = await _http.GetByteArrayAsync(UrlOf(tile), ct).ConfigureAwait(false);
            _offline = false;
            await StoreAsync(path, bytes).ConfigureAwait(false);
            return bytes;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            if (!_offline) LogService.Warn("Map tiles could not be downloaded; the Site Map shows a plain grid", e);
            _offline = true;
            _offlineSince = _clock.GetUtcNow();
            return cached is null ? null : await ReadAsync(path, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _downloads.Release();
        }
    }

    /// <summary>Keeps a downloaded tile; a cache that can't be written only means the tile is fetched again next time.</summary>
    private static async Task StoreAsync(string path, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("A map tile could not be cached", e);
        }
    }

    private static async Task<byte[]?> ReadAsync(string path, CancellationToken ct)
    {
        try
        {
            return await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
