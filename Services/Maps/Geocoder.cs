using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Maps;

/// <summary>What the geocoder found for an address: the coordinates and the place it matched, to show before accepting.</summary>
public sealed record GeocodeResult(double Latitude, double Longitude, string? DisplayName);

/// <summary>
/// Finds a site's coordinates from its address through OpenStreetMap Nominatim (glossary: Find from address), only when
/// the user asks: the address is the only thing sent, with the generic <see cref="OsmHttp.UserAgent"/>, and requests are
/// spaced at least <see cref="MinInterval"/> apart (Nominatim's usage policy: at most one a second), also across a
/// "Find All Missing" batch. <see cref="FindAsync"/> throws when the service can't be reached.
/// </summary>
public sealed class Geocoder
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);

    private static readonly Lazy<Geocoder> App = new(() => new Geocoder());

    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset? _last;

    /// <param name="handler">For tests: answers instead of the network.</param>
    /// <param name="clock">For tests: the time that spaces requests.</param>
    /// <param name="delay">For tests: the wait between requests (default <see cref="Task.Delay(TimeSpan, CancellationToken)"/>).</param>
    public Geocoder(HttpMessageHandler? handler = null, TimeProvider? clock = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = OsmHttp.Create(handler);
        _clock = clock ?? TimeProvider.System;
        _delay = delay ?? Task.Delay;
    }

    /// <summary>The app's geocoder (one, so every request is spaced).</summary>
    public static Geocoder ForApp() => App.Value;

    /// <summary>The Nominatim search address for <paramref name="address"/> (one result, JSON).</summary>
    public static string UrlFor(string address) =>
        "https://nominatim.openstreetmap.org/search?format=json&limit=1&q=" + Uri.EscapeDataString(address.Trim());

    /// <summary>The first place of a Nominatim JSON answer; null when it found nothing or the answer can't be read.</summary>
    public static GeocodeResult? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0) return null;
            var first = document.RootElement[0];
            if (Number(first, "lat") is not { } lat || Number(first, "lon") is not { } lon) return null;
            if (lat < -90 || lat > 90 || lon < -180 || lon > 180) return null;
            var name = first.TryGetProperty("display_name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            return new GeocodeResult(lat, lon, name);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Nominatim gives coordinates as strings ("40.7128"); a number is read too.
    private static double? Number(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            JsonValueKind.Number => value.GetDouble(),
            _ => null
        };
    }

    /// <summary>
    /// Looks the address up; null when nothing matched. Waits until <see cref="MinInterval"/> has passed since the previous
    /// request. Throws <see cref="HttpRequestException"/> (or a timeout) when Nominatim can't be reached.
    /// </summary>
    public async Task<GeocodeResult?> FindAsync(string address, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_last is { } last && _clock.GetUtcNow() - last is var since && since < MinInterval)
                await _delay(MinInterval - since, ct).ConfigureAwait(false);
            _last = _clock.GetUtcNow();
            var json = await _http.GetStringAsync(UrlFor(address), ct).ConfigureAwait(false);
            return Parse(json);
        }
        finally
        {
            _last = _clock.GetUtcNow();
            _gate.Release();
        }
    }
}
